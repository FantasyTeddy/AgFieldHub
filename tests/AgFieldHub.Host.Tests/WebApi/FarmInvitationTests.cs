using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using AgFieldHub.Storage;
using AgFieldHub.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Host.Tests.WebApi;

/// <summary>Owners invite people to their farm, who join with an account or create one (FRM-03).</summary>
[Requirement("FRM-03")]
public sealed partial class FarmInvitationTests : IAsyncLifetime
{
    private const string Password = "the password of the invited farmer";

    private readonly AgFieldHubFactory _factory = new();
    private readonly FakeSmtpServer _smtp = new();
    private WebClient _admin = null!;
    private WebClient _owner = null!;
    private TestUser _ownerUser = null!;
    private Guid _farm;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private string Path => $"/app/api/farms/{_farm}/invitations";

    public async ValueTask InitializeAsync()
    {
        var admin = await _factory.AddUserAsync("Ada Admin");
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AccountAdministration>().SetAdminAsync(admin.Id, true, Cancellation);
        }

        _admin = await _factory.CreateLoggedInClientAsync(admin);
        // The admin's browser gives the server its address.
        await _admin.GetJsonAsync<JsonElement>("/app/api/admin/settings");
        _ownerUser = await _factory.AddUserAsync("Thomas Miller");
        _owner = await _factory.CreateLoggedInClientAsync(_ownerUser);
        _farm = await _factory.FarmOfAsync(_ownerUser.Id);
        await ExpectAsync(HttpStatusCode.OK, _owner.PutAsync($"/app/api/farms/{_farm}/name", new { name = "Miller Farm" }));
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        _owner.Dispose();
        await _smtp.DisposeAsync();
        await _factory.DisposeAsync();
    }

    [Theory]
    [InlineData("Member")]
    [InlineData("Owner")]
    [Requirement("ACC-02")]
    public async Task Someone_without_an_account_creates_one_that_is_only_in_the_farm(string role)
    {
        var invitation = await InviteAsync("Jan@Example.com", role);
        Assert.Equal("Link", invitation.Delivery);
        Assert.StartsWith("http://localhost/invitation#token=", invitation.Link, StringComparison.Ordinal);
        Assert.Equal(TimeSpan.FromDays(7), invitation.Invitation.ExpiresAt - _factory.Clock.GetUtcNow());

        using var visitor = await VisitorAsync();
        var lookup = await LookupAsync(visitor, invitation);
        Assert.Equal("Jan@Example.com", lookup.Email);
        Assert.Equal(new InvitedDto("Miller Farm", role, "Thomas Miller", NewAccounts: true, AlreadyMember: false), lookup.Farm);

        // A refused password does not use it up.
        await ExpectAsync(HttpStatusCode.BadRequest, AcceptAsync(visitor, invitation, "short"), "PasswordTooShort");
        await ExpectAsync(HttpStatusCode.OK, AcceptAsync(visitor, invitation));

        Assert.Equal("Jan@Example.com", (await visitor.OpenAsync()).Account!.Email);
        var farm = Assert.Single(await visitor.GetJsonAsync<FarmDto[]>("/app/api/farms"));
        Assert.Equal(new FarmDto(_farm, "Miller Farm", role), farm);
        Assert.Empty((await ListAsync()).Invitations);

        // Used once.
        using var again = await VisitorAsync();
        await ExpectAsync(HttpStatusCode.BadRequest, AcceptAsync(again, invitation), "InvalidLink");
        await ExpectAsync(HttpStatusCode.BadRequest, JoinAsync(visitor, invitation), "InvalidLink");
    }

    [Fact]
    public async Task Someone_with_an_account_of_another_address_joins_with_it_and_keeps_the_own_farm()
    {
        var invitation = await InviteAsync("jan@example.com", "Owner");
        var jan = await _factory.AddUserAsync("Jan Novak");
        using var browser = await _factory.CreateLoggedInClientAsync(jan);

        Assert.False((await LookupAsync(browser, invitation)).Farm!.AlreadyMember);
        using (var joined = await JoinAsync(browser, invitation))
        {
            Assert.Equal(HttpStatusCode.OK, joined.StatusCode);
            Assert.Equal(new FarmDto(_farm, "Miller Farm", "Owner"), await joined.Content.ReadFromJsonAsync<FarmDto>(WebClient.Json, Cancellation));
        }

        Assert.Equal(2, (await browser.GetJsonAsync<FarmDto[]>("/app/api/farms")).Length);
        Assert.Empty((await ListAsync()).Invitations);
        using var other = await _factory.CreateLoggedInClientAsync(await _factory.AddUserAsync());
        await ExpectAsync(HttpStatusCode.BadRequest, JoinAsync(other, invitation), "InvalidLink");
    }

    [Fact]
    public async Task Only_someone_who_is_logged_in_joins_and_a_member_does_not_use_the_link_up()
    {
        var invitation = await InviteAsync("jan@example.com");
        using var visitor = await VisitorAsync();
        await ExpectAsync(HttpStatusCode.Unauthorized, JoinAsync(visitor, invitation));

        // The owner tries out the link.
        Assert.True((await LookupAsync(_owner, invitation)).Farm!.AlreadyMember);
        await ExpectAsync(HttpStatusCode.Conflict, JoinAsync(_owner, invitation), "AlreadyMember");

        Assert.Equal("Owner", Assert.Single(await _owner.GetJsonAsync<FarmDto[]>("/app/api/farms")).Role);
        await ExpectAsync(HttpStatusCode.OK, AcceptAsync(visitor, invitation));
    }

    /// <summary>Without email, the owner has the link and could otherwise find out.</summary>
    [Fact]
    public async Task Nothing_tells_the_owner_whether_an_address_has_an_account()
    {
        var known = (await _factory.AddUserAsync()).Email;
        foreach (var newAccounts in new[] { true, false })
        {
            await AllowNewAccountsAsync(newAccounts);
            async Task<string> SeenAsync(string email)
            {
                using var response = await _owner.PostAsync(Path, new { email, role = "Member" });
                var body = await response.Content.ReadAsStringAsync(Cancellation);
                var invitation = JsonSerializer.Deserialize<NewInvitationDto>(body, WebClient.Json)!;
                using var visitor = await VisitorAsync();
                using var lookup = await visitor.PostAsync("/app/api/invitation/lookup", new { token = Token(invitation) });
                var seen = $"{response.StatusCode} {body} {lookup.StatusCode} {await lookup.Content.ReadAsStringAsync(Cancellation)}";
                return seen.Replace(email, "ADDRESS", StringComparison.Ordinal)
                    .Replace(Token(invitation), "TOKEN", StringComparison.Ordinal)
                    .Replace($"{invitation.Invitation.Id}", "ID", StringComparison.Ordinal);
            }

            Assert.Equal(await SeenAsync($"{Guid.NewGuid():N}@example.com"), await SeenAsync(known));
        }
    }

    [Fact]
    public async Task The_same_email_goes_to_an_address_with_and_without_an_account()
    {
        await SetUpEmailAsync();
        (await _admin.PutAsync("/app/api/admin/settings/server-language", new { language = "de" })).Dispose();
        var known = await _factory.AddUserAsync();
        using (var browser = await _factory.CreateLoggedInClientAsync(known))
        {
            (await browser.PutAsync("/app/api/account/preferences", new { language = "en", unitSystem = "Metric", colorScheme = "Auto" })).Dispose();
        }

        foreach (var email in new[] { "new@example.com", known.Email })
        {
            var invitation = await InviteAsync(email);
            Assert.Equal("Sent", invitation.Delivery);
            Assert.Null(invitation.Link);
        }

        var mails = _smtp.Mails.ToArray();
        Assert.Equal([["new@example.com"], [known.Email]], mails.Select(mail => mail.To));
        Assert.All(mails, mail => Assert.Equal("Thomas Miller lädt Sie zu Miller Farm ein", mail.Subject));
        var texts = mails.Select(mail => TokenInLink().Replace(mail.Text, "TOKEN")).ToArray();
        Assert.Contains("Thomas Miller lädt Sie zum Betrieb „Miller Farm“", texts[0], StringComparison.Ordinal);
        Assert.Equal(texts[0], texts[1]);

        // The mailed link works.
        using var visitor = await VisitorAsync();
        var token = TokenInLink().Match(mails[0].Text).Value;
        await ExpectAsync(HttpStatusCode.OK, visitor.PostAsync("/app/api/invitation/accept", new { token, name = "Jan Novak", password = Password }));
    }

    [Fact]
    [Requirement("ACC-02")]
    public async Task The_admin_decides_whether_owners_bring_in_new_people()
    {
        var invitation = await InviteAsync("jan@example.com");
        using var visitor = await VisitorAsync();
        Assert.True((await ListAsync()).NewAccounts);

        await AllowNewAccountsAsync(false);
        Assert.False((await _admin.GetJsonAsync<JsonElement>("/app/api/admin/settings")).GetProperty("ownersInviteNewAccounts").GetBoolean());
        Assert.False((await ListAsync()).NewAccounts);
        Assert.False((await LookupAsync(visitor, invitation)).Farm!.NewAccounts);
        await ExpectAsync(HttpStatusCode.Forbidden, AcceptAsync(visitor, invitation), "AccountNeeded");

        // Where anyone can sign up, the invited person can too.
        await ExpectAsync(HttpStatusCode.NoContent, _admin.PutAsync("/app/api/admin/settings/registration", new { open = true }));
        Assert.True((await LookupAsync(visitor, invitation)).Farm!.NewAccounts);
        await ExpectAsync(HttpStatusCode.NoContent, _admin.PutAsync("/app/api/admin/settings/registration", new { open = false }));

        // Someone with an account joins either way.
        using var browser = await _factory.CreateLoggedInClientAsync(await _factory.AddUserAsync());
        await ExpectAsync(HttpStatusCode.OK, JoinAsync(browser, invitation));
    }

    [Fact]
    public async Task The_first_invitation_gives_the_farm_its_name()
    {
        var user = await _factory.AddUserAsync();
        using var owner = await _factory.CreateLoggedInClientAsync(user);
        var path = $"/app/api/farms/{await _factory.FarmOfAsync(user.Id)}/invitations";

        await ExpectAsync(HttpStatusCode.BadRequest, owner.PostAsync(path, new { email = "jan@example.com", role = "Member" }), "InvalidName");
        await ExpectAsync(HttpStatusCode.BadRequest, owner.PostAsync(path, new { email = "jan@example.com", role = "Member", farmName = "  " }), "InvalidName");
        // Nothing is named with an invitation that is refused.
        await ExpectAsync(HttpStatusCode.BadRequest, owner.PostAsync(path, new { email = "jan", role = "Member", farmName = "Hill" }), "InvalidEmail");
        Assert.Null(Assert.Single(await owner.GetJsonAsync<FarmDto[]>("/app/api/farms")).Name);

        await ExpectAsync(HttpStatusCode.OK, owner.PostAsync(path, new { email = "jan@example.com", role = "Member", farmName = " Hill  Farm " }));
        Assert.Equal("Hill Farm", Assert.Single(await owner.GetJsonAsync<FarmDto[]>("/app/api/farms")).Name);

        // The form of another owner may not know the name yet.
        await ExpectAsync(HttpStatusCode.OK, owner.PostAsync(path, new { email = "eva@example.com", role = "Member", farmName = "Other" }));
        Assert.Equal("Hill Farm", Assert.Single(await owner.GetJsonAsync<FarmDto[]>("/app/api/farms")).Name);
    }

    [Fact]
    public async Task An_invitation_expires_is_renewed_replaced_and_cancelled()
    {
        using var visitor = await VisitorAsync();
        async Task AssertDeadAsync(NewInvitationDto invitation) => await ExpectAsync(
            HttpStatusCode.BadRequest, visitor.PostAsync("/app/api/invitation/lookup", new { token = Token(invitation) }), "InvalidLink");

        var first = await InviteAsync("jan@example.com");
        _factory.Clock.Advance(TimeSpan.FromDays(7));
        await AssertDeadAsync(first);
        await ExpectAsync(HttpStatusCode.BadRequest, AcceptAsync(visitor, first), "InvalidLink");
        await ExpectAsync(HttpStatusCode.BadRequest, JoinAsync(_owner, first), "InvalidLink");
        Assert.False(Assert.Single((await ListAsync()).Invitations).LinkWorks);

        var renewed = await ReadAsync(await _owner.PostAsync($"{Path}/{first.Invitation.Id}/renew", null));
        await AssertDeadAsync(first);
        Assert.True(Assert.Single((await ListAsync()).Invitations).LinkWorks);

        // Inviting the address again replaces the link and the role.
        var second = await InviteAsync("JAN@example.com", "Owner");
        await AssertDeadAsync(renewed);
        Assert.Equal("Owner", Assert.Single((await ListAsync()).Invitations).Role);

        await ExpectAsync(HttpStatusCode.NoContent, _owner.DeleteAsync($"{Path}/{second.Invitation.Id}"));
        await AssertDeadAsync(second);
        await ExpectAsync(HttpStatusCode.NotFound, _owner.DeleteAsync($"{Path}/{second.Invitation.Id}"), "InvitationGone");
        await ExpectAsync(HttpStatusCode.NotFound, _owner.PostAsync($"{Path}/{second.Invitation.Id}/renew", null), "InvitationGone");
    }

    /// <summary>The other owners would otherwise wait for someone whose link does not work.</summary>
    [Fact]
    [Requirement("FRM-03")]
    public async Task The_list_shows_that_the_links_of_a_disabled_owner_do_not_work()
    {
        var other = await _factory.AddUserAsync();
        await _factory.AddMemberAsync(_farm, other.Id);
        await ExpectAsync(HttpStatusCode.NoContent, _owner.PutAsync($"/app/api/farms/{_farm}/members/{other.Id}/role", new { role = "Owner" }));
        using var browser = await _factory.CreateLoggedInClientAsync(other);
        var invitations = new List<NewInvitationDto>();
        for (var i = 0; i < 20; i++)
        {
            using var response = await browser.PostAsync(Path, new { email = $"person{i}@example.com", role = "Member" });
            invitations.Add(await ReadAsync(response));
        }

        await ExpectAsync(HttpStatusCode.Conflict, _owner.PostAsync(Path, new { email = "more@example.com", role = "Member" }), "TooManyInvitations");
        await ExpectAsync(HttpStatusCode.NoContent, _admin.PutAsync($"/app/api/admin/users/{other.Id}/disabled", new { disabled = true }));

        Assert.All((await ListAsync()).Invitations, invitation => Assert.False(invitation.LinkWorks));
        // They do not count as open either.
        await InviteAsync("more@example.com");
        using var visitor = await VisitorAsync();
        await ExpectAsync(
            HttpStatusCode.BadRequest, visitor.PostAsync("/app/api/invitation/lookup", new { token = Token(invitations[0]) }), "InvalidLink");
        Assert.True((await RenewAsync(invitations[0])).Invitation.LinkWorks);
    }

    [Fact]
    public async Task Wrong_requests_and_the_address_of_a_member_are_refused()
    {
        await ExpectAsync(HttpStatusCode.BadRequest, _owner.PostAsync(Path, new { email = "not an address", role = "Member" }), "InvalidEmail");
        await ExpectAsync(
            HttpStatusCode.BadRequest, _owner.PostAsync(Path, new { email = $"{new string('a', 250)}@example.com", role = "Member" }), "InvalidEmail");
        await ExpectAsync(HttpStatusCode.BadRequest, _owner.PostAsync(Path, new { email = "jan@example.com" }), "InvalidRequest");
        await ExpectAsync(HttpStatusCode.BadRequest, _owner.PostAsync(Path, new { email = "jan@example.com", role = 7 }));
        await ExpectAsync(
            HttpStatusCode.Conflict, _owner.PostAsync(Path, new { email = _ownerUser.Email.ToUpperInvariant(), role = "Member" }), "AlreadyMember");
        Assert.Empty((await ListAsync()).Invitations);
    }

    [Fact]
    public async Task One_address_is_invited_by_several_farms_and_by_an_admin()
    {
        var otherUser = await _factory.AddUserAsync();
        using var otherOwner = await _factory.CreateLoggedInClientAsync(otherUser);
        var other = $"/app/api/farms/{await _factory.FarmOfAsync(otherUser.Id)}/invitations";
        var here = await InviteAsync("jan@example.com");
        var there = await ReadAsync(await otherOwner.PostAsync(other, new { email = "jan@example.com", role = "Member", farmName = "Hill Farm" }));
        var byAdmin = await ReadAdminAsync(await _admin.PostAsync("/app/api/admin/invitations", new { email = "jan@example.com" }));

        // Owners only reach their own invitations, and admins do not see them.
        await ExpectAsync(HttpStatusCode.NotFound, otherOwner.DeleteAsync($"{other}/{here.Invitation.Id}"), "InvitationGone");
        await ExpectAsync(HttpStatusCode.NotFound, otherOwner.PostAsync($"{other}/{here.Invitation.Id}/renew", null), "InvitationGone");
        await ExpectAsync(HttpStatusCode.NotFound, _admin.GetAsync(Path));
        Assert.Equal(1, (await _admin.GetJsonAsync<JsonElement>("/app/api/admin/invitations")).GetArrayLength());

        using var jan = await VisitorAsync();
        await ExpectAsync(HttpStatusCode.OK, AcceptAsync(jan, here));
        // The farms are listed in the order of joining.
        _factory.Clock.Advance(TimeSpan.FromSeconds(1));
        await ExpectAsync(HttpStatusCode.OK, JoinAsync(jan, there));
        Assert.Equal(["Miller Farm", "Hill Farm"], (await jan.GetJsonAsync<FarmDto[]>("/app/api/farms")).Select(farm => farm.Name));

        // With the account, the invitation of the admin has served its purpose.
        Assert.Equal(0, (await _admin.GetJsonAsync<JsonElement>("/app/api/admin/invitations")).GetArrayLength());
        using var visitor = await VisitorAsync();
        await ExpectAsync(HttpStatusCode.BadRequest, visitor.PostAsync("/app/api/invitation/lookup", new { token = byAdmin }), "InvalidLink");
    }

    [Fact]
    public async Task A_farm_has_at_most_20_open_invitations()
    {
        var invitations = new List<NewInvitationDto>();
        for (var i = 0; i < 20; i++)
        {
            invitations.Add(await InviteAsync($"person{i}@example.com"));
        }

        await ExpectAsync(HttpStatusCode.Conflict, _owner.PostAsync(Path, new { email = "more@example.com", role = "Member" }), "TooManyInvitations");
        // Those who are invited already can be invited again.
        await InviteAsync("person3@example.com");
        await ExpectAsync(HttpStatusCode.OK, _owner.PostAsync($"{Path}/{invitations[4].Invitation.Id}/renew", null));
        await ExpectAsync(HttpStatusCode.NoContent, _owner.DeleteAsync($"{Path}/{invitations[5].Invitation.Id}"));
        await InviteAsync("more@example.com");

        // Expired ones do not count, but cannot all be renewed on top.
        _factory.Clock.Advance(TimeSpan.FromDays(7));
        for (var i = 0; i < 20; i++)
        {
            await InviteAsync($"later{i}@example.com");
        }

        await ExpectAsync(HttpStatusCode.Conflict, _owner.PostAsync($"{Path}/{invitations[4].Invitation.Id}/renew", null), "TooManyInvitations");
    }

    [Fact]
    public async Task After_50_emails_in_a_day_the_owner_gets_the_link_instead()
    {
        await SetUpEmailAsync();
        var invitation = await InviteAsync("jan@example.com");
        for (var i = 1; i < 50; i++)
        {
            Assert.Equal("Sent", (await RenewAsync(invitation)).Delivery);
        }

        var tooMany = await RenewAsync(invitation);
        Assert.Equal("TooManyMails", tooMany.Delivery);
        Assert.Equal(50, _smtp.Mails.Count);
        using var visitor = await VisitorAsync();
        Assert.Equal("jan@example.com", (await LookupAsync(visitor, tooMany)).Email);

        _factory.Clock.Advance(TimeSpan.FromDays(1));
        Assert.Equal("Sent", (await RenewAsync(tooMany)).Delivery);
    }

    [Fact]
    public async Task Without_a_sent_email_the_owner_gets_the_link_but_not_the_reason_of_the_mail_server()
    {
        await SetUpEmailAsync();
        Assert.True((await ListAsync()).ByEmail);
        using var failed = await _owner.PostAsync(Path, new { email = "lea miller@example.com", role = "Member" });
        var body = await failed.Content.ReadAsStringAsync(Cancellation);
        Assert.Equal("Failed", JsonSerializer.Deserialize<NewInvitationDto>(body, WebClient.Json)!.Delivery);
        Assert.Equal(["invitation", "link", "delivery"], JsonElement.Parse(body).EnumerateObject().Select(property => property.Name));

        var sent = await InviteAsync("jan@example.com");
        using var shown = await _owner.PostAsync($"{Path}/{sent.Invitation.Id}/renew?send=false", null);
        Assert.Equal("Link", (await ReadAsync(shown)).Delivery);
        Assert.Single(_smtp.Mails);
    }

    /// <summary>The check in front of the address read the role before; the person has lost it since.</summary>
    [Fact]
    [Requirement("FRM-02")]
    public async Task Someone_who_is_no_longer_an_owner_cannot_invite()
    {
        var invitation = await InviteAsync("jan@example.com");
        var former = await _factory.AddUserAsync();
        await _factory.AddMemberAsync(_farm, former.Id);
        var access = new FarmAccess(_farm, former.Id, FarmRole.Owner);
        await using var scope = _factory.Services.CreateAsyncScope();
        var operations = scope.ServiceProvider.GetRequiredService<FarmInvitations>();

        await Assert.ThrowsAsync<FarmAccessLostException>(
            () => operations.InviteAsync(access, "eva@example.com", FarmRole.Owner, null, Cancellation));
        await Assert.ThrowsAsync<FarmAccessLostException>(() => operations.RenewAsync(access, invitation.Invitation.Id, Cancellation));
        await Assert.ThrowsAsync<FarmAccessLostException>(() => operations.CancelAsync(access, invitation.Invitation.Id, Cancellation));
        Assert.Equal("jan@example.com", Assert.Single((await ListAsync()).Invitations).Email);
    }

    [Fact]
    public async Task Of_two_people_who_use_a_link_at_the_same_time_one_joins()
    {
        var token = Token(await InviteAsync("jan@example.com"));
        var (first, second) = (await _factory.AddUserAsync(), await _factory.AddUserAsync());
        async Task<FarmJoiningResult> JoinAsync(Guid user)
        {
            await using var scope = _factory.Services.CreateAsyncScope();
            return (await scope.ServiceProvider.GetRequiredService<FarmInvitations>().JoinAsync(token, user, Cancellation)).Result;
        }

        Task<FarmJoiningResult[]> both;
        using (await _factory.Services.GetRequiredService<WriteLock>().AcquireAsync(Cancellation))
        {
            both = Task.WhenAll(JoinAsync(first.Id), JoinAsync(second.Id));
            // Without waiting for the lock, both would be done by now.
            await Task.Delay(TimeSpan.FromMilliseconds(300), Cancellation);
            Assert.False(both.IsCompleted);
        }

        Assert.Equal([FarmJoiningResult.Joined, FarmJoiningResult.InvalidLink], (await both).Order());
        Assert.Equal(2, (await _owner.GetJsonAsync<FarmMemberDto[]>($"/app/api/farms/{_farm}/members")).Length);
    }

    /// <summary>Someone who was removed could otherwise come back with a link they kept, even as an owner.</summary>
    [Theory]
    [InlineData("removed")]
    [InlineData("leaves")]
    [InlineData("demoted")]
    [InlineData("deleted")]
    [Requirement("FRM-04")]
    public async Task The_invitations_of_someone_who_is_no_longer_an_owner_end(string how)
    {
        var former = await _factory.AddUserAsync();
        await _factory.AddMemberAsync(_farm, former.Id, FarmRole.Owner);
        using var formerBrowser = await _factory.CreateLoggedInClientAsync(former);
        var theirs = await ReadAsync(await formerBrowser.PostAsync(Path, new { email = "back@example.com", role = "Owner" }));
        var renewed = await ReadAsync(await formerBrowser.PostAsync(Path, new { email = "eva@example.com", role = "Member" }));
        // The owner who made the newest link is the one who invites.
        renewed = await RenewAsync(renewed);

        var member = $"/app/api/farms/{_farm}/members/{former.Id}";
        if (how == "deleted")
        {
            await DeleteAccountAsync(former.Id);
        }
        else
        {
            using var response = how == "demoted"
                ? await _owner.PutAsync($"{member}/role", new { role = "Member" })
                : await (how == "leaves" ? formerBrowser : _owner).DeleteAsync(member);
            Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode}");
        }

        using var visitor = await VisitorAsync();
        await ExpectAsync(HttpStatusCode.BadRequest, visitor.PostAsync("/app/api/invitation/lookup", new { token = Token(theirs) }), "InvalidLink");
        await ExpectAsync(HttpStatusCode.BadRequest, AcceptAsync(visitor, theirs), "InvalidLink");
        Assert.Equal("eva@example.com", Assert.Single((await ListAsync()).Invitations).Email);
        Assert.Equal("Thomas Miller", (await LookupAsync(visitor, renewed)).Farm!.InviterName);
    }

    [Fact]
    [Requirement("ACC-09")]
    public async Task Invitations_are_deleted_with_the_farm()
    {
        await InviteAsync("jan@example.com");
        await DeleteAccountAsync(_ownerUser.Id);
        await using var scope = _factory.Services.CreateAsyncScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>().FarmInvitations.AnyAsync(Cancellation));
    }

    [Fact]
    public async Task Links_of_someone_whose_account_is_disabled_do_not_work_until_it_is_enabled()
    {
        var invitation = await InviteAsync("jan@example.com");
        using var visitor = await VisitorAsync();
        var address = $"/app/api/admin/users/{_ownerUser.Id}/disabled";
        await ExpectAsync(HttpStatusCode.NoContent, _admin.PutAsync(address, new { disabled = true }));
        await ExpectAsync(HttpStatusCode.BadRequest, AcceptAsync(visitor, invitation), "InvalidLink");
        await ExpectAsync(HttpStatusCode.NoContent, _admin.PutAsync(address, new { disabled = false }));
        await ExpectAsync(HttpStatusCode.OK, AcceptAsync(visitor, invitation));
    }

    [Fact]
    public async Task An_invitation_is_not_renewed_once_someone_with_its_address_is_a_member()
    {
        var jan = await _factory.AddUserAsync();
        var invitation = await InviteAsync(jan.Email);
        await _factory.AddMemberAsync(_farm, jan.Id);
        await ExpectAsync(HttpStatusCode.Conflict, _owner.PostAsync($"{Path}/{invitation.Invitation.Id}/renew", null), "AlreadyMember");
    }

    /// <summary>The answer tells whether an address has an account, and an owner can have the links of any addresses.</summary>
    [Fact]
    [Requirement("NFR-10")]
    public async Task Many_attempts_to_accept_from_one_address_are_slowed_down()
    {
        var jan = await _factory.AddUserAsync();
        var invitation = await InviteAsync(jan.Email);
        using var visitor = await VisitorAsync();
        for (var i = 0; i <= FailureThrottle.FreeFailures; i++)
        {
            await ExpectAsync(HttpStatusCode.Conflict, AcceptAsync(visitor, invitation), "EmailTaken");
        }

        await ExpectAsync(HttpStatusCode.TooManyRequests, AcceptAsync(visitor, invitation), "TooManyAttempts");
        _factory.Clock.Advance(FailureThrottle.MaximumDelay);
        await ExpectAsync(HttpStatusCode.Conflict, AcceptAsync(visitor, invitation), "EmailTaken");
    }

    /// <summary>Otherwise, a user could create accounts with their own invitations and send 50 emails with each.</summary>
    [Fact]
    public void All_users_together_send_at_most_200_emails_in_a_day()
    {
        var limit = new InvitationMailLimit(_factory.Clock);
        for (var i = 0; i < 200; i++)
        {
            Assert.True(limit.TryAdd(new Guid(i / 40, 0, 0, new byte[8])));
        }

        Assert.False(limit.TryAdd(Guid.NewGuid()));
        _factory.Clock.Advance(TimeSpan.FromDays(1));
        Assert.True(limit.TryAdd(Guid.NewGuid()));
    }

    [Fact]
    [Requirement("NFR-08")]
    public async Task Only_a_hash_of_the_link_is_stored()
    {
        var token = Token(await InviteAsync("jan@example.com"));
        await using var scope = _factory.Services.CreateAsyncScope();
        var stored = await scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>().FarmInvitations.SingleAsync(Cancellation);
        Assert.Equal(Invitation.Hash(token), stored.TokenHash);
        Assert.DoesNotContain(token, stored.TokenHash, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Names_do_not_become_links_or_placeholders_in_the_email()
    {
        await SetUpEmailAsync();
        await ExpectAsync(HttpStatusCode.OK, _owner.PutAsync($"/app/api/farms/{_farm}/name", new { name = "Win at https://evil.example/{link} www.evil.example" }));
        await ExpectAsync(HttpStatusCode.OK, _owner.PutAsync("/app/api/account/name", new { name = "evil.example {expires}" }));

        await InviteAsync("jan@example.com");

        var mail = Assert.Single(_smtp.Mails);
        var names = $"{mail.Subject}\n{mail.Text}";
        Assert.DoesNotContain("evil.example", names, StringComparison.Ordinal);
        Assert.DoesNotContain("https://e", names, StringComparison.Ordinal);
        Assert.Contains("{link}", names, StringComparison.Ordinal);
        Assert.Contains("{expires}", names, StringComparison.Ordinal);
        Assert.Single(TokenInLink().Matches(mail.Text));
    }

    private async Task DeleteAccountAsync(Guid id)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<Core.Ports.IAccountStore>().DeleteAccountAsync(id, Cancellation);
    }

    private async Task SetUpEmailAsync() => await ExpectAsync(HttpStatusCode.NoContent, _admin.PutAsync("/app/api/admin/settings/email", new
    {
        host = "127.0.0.1",
        port = _smtp.Port,
        security = "None",
        senderAddress = "hub@example.com",
    }));

    private async Task AllowNewAccountsAsync(bool newAccounts) => await ExpectAsync(
        HttpStatusCode.NoContent, _admin.PutAsync("/app/api/admin/settings/owners-invite", new { newAccounts }));

    private async Task<WebClient> VisitorAsync()
    {
        var visitor = _factory.CreateWebClient();
        await visitor.OpenAsync();
        return visitor;
    }

    private async Task<ListDto> ListAsync() => await _owner.GetJsonAsync<ListDto>(Path);

    private async Task<NewInvitationDto> InviteAsync(string email, string role = "Member") =>
        await ReadAsync(await _owner.PostAsync(Path, new { email, role }));

    private async Task<NewInvitationDto> RenewAsync(NewInvitationDto invitation) =>
        await ReadAsync(await _owner.PostAsync($"{Path}/{invitation.Invitation.Id}/renew", null));

    private static async Task<NewInvitationDto> ReadAsync(HttpResponseMessage response)
    {
        using (response)
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<NewInvitationDto>(WebClient.Json, Cancellation))!;
        }
    }

    /// <summary>The token of an admin's invitation.</summary>
    private static async Task<string> ReadAdminAsync(HttpResponseMessage response)
    {
        using (response)
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return TokenInLink().Match(await response.Content.ReadAsStringAsync(Cancellation)).Value;
        }
    }

    private static async Task<LookupDto> LookupAsync(WebClient browser, NewInvitationDto invitation)
    {
        using var response = await browser.PostAsync("/app/api/invitation/lookup", new { token = Token(invitation) });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<LookupDto>(WebClient.Json, Cancellation))!;
    }

    private static Task<HttpResponseMessage> AcceptAsync(WebClient browser, NewInvitationDto invitation, string password = Password) =>
        browser.PostAsync("/app/api/invitation/accept", new { token = Token(invitation), name = "Jan Novak", password });

    private static Task<HttpResponseMessage> JoinAsync(WebClient browser, NewInvitationDto invitation) =>
        browser.PostAsync("/app/api/invitation/join", new { token = Token(invitation) });

    private static string Token(NewInvitationDto invitation) => TokenInLink().Match(invitation.Link!).Value;

    [GeneratedRegex("(?<=#token=)[A-Za-z0-9_-]+")]
    private static partial Regex TokenInLink();

    private static async Task ExpectAsync(HttpStatusCode status, Task<HttpResponseMessage> request, string? code = null)
    {
        using var response = await request;
        Assert.Equal(status, response.StatusCode);
        if (code is not null)
        {
            Assert.Equal(code, (await response.Content.ReadFromJsonAsync<ApiErrorDto>(WebClient.Json, Cancellation))!.Code);
        }
    }

    private sealed record InvitationDto(Guid Id, string Email, string Role, DateTimeOffset ExpiresAt, bool LinkWorks);

    private sealed record ListDto(InvitationDto[] Invitations, bool ByEmail, bool NewAccounts);

    private sealed record NewInvitationDto(InvitationDto Invitation, string? Link, string Delivery);

    private sealed record LookupDto(string Email, DateTimeOffset ExpiresAt, InvitedDto? Farm);

    private sealed record InvitedDto(string? Name, string Role, string? InviterName, bool NewAccounts, bool AlreadyMember);
}
