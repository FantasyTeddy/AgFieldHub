using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;
using AgFieldHub.Storage;
using AgFieldHub.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgFieldHub.Host.Tests.WebApi;

/// <summary>Deleting a farm (FRM-08), and what happens to the farms of an account that is deleted (FRM-05).</summary>
public sealed partial class FarmDeletionTests : IAsyncLifetime
{
    private readonly AgFieldHubFactory _factory = new();
    private readonly FakeSmtpServer _smtp = new();
    private WebClient _admin = null!;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        var admin = await _factory.AddUserAsync("Server Admin");
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AccountAdministration>().SetAdminAsync(admin.Id, true, Cancellation);
        }

        _admin = await _factory.CreateLoggedInClientAsync(admin);
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        await _smtp.DisposeAsync();
        await _factory.DisposeAsync();
    }

    /// <summary>Goes through every address of a farm, so that a new one is locked too.</summary>
    [Fact]
    [Requirement("FRM-08")]
    public async Task A_deleted_farm_is_locked_at_once_for_everyone_and_cancelling_brings_it_back()
    {
        var farm = await CreateFarmAsync("Miller Farm");
        var before = (await farm.MemberBrowser.GetJsonAsync<JsonElement>($"{farm.Path}/fields")).GetRawText();

        var due = await DeleteFarmAsync(farm);

        Assert.Equal(_factory.Clock.GetUtcNow() + TimeSpan.FromDays(7), due);
        const string start = "/app/api/farms/{farmId:guid}/";
        var asked = 0;
        foreach (var endpoint in _factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>())
        {
            var path = "/" + endpoint.RoutePattern.RawText!.TrimStart('/');
            if (!path.StartsWith(start, StringComparison.Ordinal) || path.TrimEnd('/') == start + "deletion")
            {
                continue;
            }

            var method = new HttpMethod(endpoint.Metadata.GetRequiredMetadata<HttpMethodMetadata>().HttpMethods[0]);
            var address = Parameter().Replace(
                path.Replace("{farmId:guid}", $"{farm.Id}", StringComparison.Ordinal), match => match.Value == "{kind}" ? "Notice" : $"{Guid.NewGuid()}");
            foreach (var browser in new[] { farm.OwnerBrowser, farm.MemberBrowser })
            {
                await ExpectAsync(
                    HttpStatusCode.Conflict, browser.SendAsync(method, address, method == HttpMethod.Get ? null : WebClient.BodyFor(endpoint, new { name = "" })), "FarmLocked");
            }

            asked++;
        }

        Assert.True(asked > 20, $"Only {asked} addresses were tried.");
        Assert.Equal(HttpStatusCode.Unauthorized, await SyncAsync(farm));

        // Both see it in their list, with who can cancel it. Nothing in it needs attention.
        foreach (var (browser, isYou) in new[] { (farm.OwnerBrowser, true), (farm.MemberBrowser, false) })
        {
            var shown = Assert.Single(await browser.GetJsonAsync<DeletedFarmDto[]>("/app/api/farms"), row => row.Id == farm.Id).Deletion!;
            Assert.Equal((due, _factory.Clock.GetUtcNow()), (shown.DueAt, shown.DeletedAt));
            Assert.Equal(("Thomas Miller", isYou), (shown.DeletedBy.Name, shown.DeletedBy.IsYou));
            Assert.Equal(["Thomas Miller"], shown.Owners);
            Assert.True((await browser.GetJsonAsync<JsonElement>("/app/api/attention")).GetProperty("farms").EnumerateArray()
                .Single(row => row.GetProperty("farmId").GetGuid() == farm.Id).GetProperty("locked").GetBoolean());
        }

        // Deleting it again changes nothing, also not the time.
        _factory.Clock.Advance(TimeSpan.FromDays(1));
        Assert.Equal(due, await DeleteFarmAsync(farm));

        await ExpectAsync(HttpStatusCode.Forbidden, farm.MemberBrowser.DeleteAsync($"{farm.Path}/deletion"), "OwnerRequired");
        await ExpectAsync(HttpStatusCode.NoContent, farm.OwnerBrowser.DeleteAsync($"{farm.Path}/deletion"));

        Assert.Null(Assert.Single(await farm.OwnerBrowser.GetJsonAsync<DeletedFarmDto[]>("/app/api/farms"), row => row.Id == farm.Id).Deletion);
        Assert.Equal(before, (await farm.MemberBrowser.GetJsonAsync<JsonElement>($"{farm.Path}/fields")).GetRawText());
        Assert.Equal(HttpStatusCode.OK, await SyncAsync(farm));
        _factory.Clock.Advance(TimeSpan.FromDays(8));
        await DailyRunAsync();
        Assert.Equal(before, (await farm.MemberBrowser.GetJsonAsync<JsonElement>($"{farm.Path}/fields")).GetRawText());
    }

    [Fact]
    [Requirement("FRM-08")]
    public async Task After_seven_days_the_farm_is_gone_and_its_members_and_other_farms_stay()
    {
        var farm = await CreateFarmAsync("Miller Farm");
        var other = await CreateFarmAsync("Baker & Sons");
        var members = await farm.OwnerBrowser.GetJsonAsync<FarmMemberDto[]>($"{farm.Path}/members");
        await InviteAsync(farm, "lea@example.com");
        await DeleteFarmAsync(farm);

        _factory.Clock.Advance(TimeSpan.FromDays(7) - TimeSpan.FromMinutes(1));
        await DailyRunAsync();
        Assert.Contains(await farm.OwnerBrowser.GetJsonAsync<DeletedFarmDto[]>("/app/api/farms"), row => row.Id == farm.Id);

        _factory.Clock.Advance(TimeSpan.FromMinutes(2));
        await DailyRunAsync();

        using (var browser = await _factory.CreateLoggedInClientAsync(farm.Owner))
        {
            Assert.DoesNotContain(await browser.GetJsonAsync<FarmDto[]>("/app/api/farms"), row => row.Id == farm.Id);
            await ExpectAsync(HttpStatusCode.NotFound, browser.DeleteAsync($"{farm.Path}/deletion"));
        }

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
        Assert.Equal([other.Id], await db.Fields.Select(field => field.FarmId).ToListAsync(Cancellation));
        Assert.Equal([other.Id], await db.Devices.Select(device => device.FarmId).ToListAsync(Cancellation));
        Assert.False(await db.Activities.AnyAsync(row => row.FarmId == farm.Id, Cancellation));
        Assert.False(await db.FarmMembers.AnyAsync(row => row.FarmId == farm.Id, Cancellation));
        Assert.Empty(await db.FarmInvitations.ToListAsync(Cancellation));
        Assert.All(members, member => Assert.True(db.Users.Any(user => user.Id == member.UserId)));
        var files = Directory.GetFiles(Path.Combine(_factory.DataFolderPath, "originals"), "*", SearchOption.AllDirectories);
        Assert.Equal(
            (await db.Originals.Select(original => original.Hash).ToListAsync(Cancellation)).Order(StringComparer.Ordinal),
            files.Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Equal(HttpStatusCode.OK, await SyncAsync(other));
    }

    [Fact]
    [Requirement("FRM-08")]
    public async Task One_farm_that_cannot_be_deleted_does_not_keep_the_others()
    {
        var stuck = await CreateFarmAsync("Stuck");
        var farm = await CreateFarmAsync("Miller Farm");
        await DeleteFarmAsync(stuck);
        await DeleteFarmAsync(farm);
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var sql = $"CREATE TRIGGER refuse BEFORE DELETE ON Farms WHEN old.Name = 'Stuck' BEGIN SELECT RAISE(ABORT, 'refused'); END";
            await scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>().Database.ExecuteSqlRawAsync(sql, Cancellation);
        }

        _factory.Clock.Advance(TimeSpan.FromDays(8));
        await DailyRunAsync();

        await using var check = _factory.Services.CreateAsyncScope();
        var db = check.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
        Assert.False(await db.Farms.AnyAsync(row => row.Id == farm.Id, Cancellation));
        Assert.True(await db.Farms.AnyAsync(row => row.Id == stuck.Id, Cancellation));
        // Nothing of it is deleted halfway.
        Assert.True(await db.Fields.AnyAsync(field => field.FarmId == stuck.Id, Cancellation));
    }

    [Fact]
    [Requirement("FRM-03")]
    [Requirement("FRM-08")]
    public async Task Invitations_do_not_work_while_the_farm_is_to_be_deleted()
    {
        var farm = await CreateFarmAsync("Miller Farm");
        var token = await InviteAsync(farm, "lea@example.com");
        await DeleteFarmAsync(farm);
        using var visitor = await _factory.CreateLoggedInClientAsync(await _factory.AddUserAsync());

        await ExpectAsync(HttpStatusCode.BadRequest, visitor.PostAsync("/app/api/invitation/join", new { token }), "InvalidLink");
        await ExpectAsync(
            HttpStatusCode.BadRequest,
            visitor.PostAsync("/app/api/invitation/accept", new { token, name = "Lea", password = AgFieldHubFactory.Password }), "InvalidLink");

        await ExpectAsync(HttpStatusCode.NoContent, farm.OwnerBrowser.DeleteAsync($"{farm.Path}/deletion"));
        await ExpectAsync(HttpStatusCode.OK, visitor.PostAsync("/app/api/invitation/join", new { token }));
    }

    [Fact]
    [Requirement("FRM-08")]
    public async Task Another_owner_can_cancel_and_someone_who_lost_the_role_cannot()
    {
        var farm = await CreateFarmAsync("Miller Farm");
        await SetRoleAsync(farm, farm.Member, "Owner");
        await DeleteFarmAsync(farm);
        await ExpectAsync(HttpStatusCode.NoContent, farm.MemberBrowser.DeleteAsync($"{farm.Path}/deletion"));
        Assert.Equal(HttpStatusCode.OK, await SyncAsync(farm));

        // The check in front of the address read the role before it was taken away.
        await SetRoleAsync(farm, farm.Member, "Member");
        await using var scope = _factory.Services.CreateAsyncScope();
        var deletion = scope.ServiceProvider.GetRequiredService<FarmDeletion>();
        var outdated = new FarmAccess(farm.Id, farm.Member.Id, FarmRole.Owner);
        await Assert.ThrowsAsync<FarmAccessLostException>(() => deletion.ScheduleAsync(outdated, Cancellation));
        await Assert.ThrowsAsync<FarmAccessLostException>(() => deletion.CancelAsync(outdated, Cancellation));
        Assert.Equal(HttpStatusCode.OK, await SyncAsync(farm));
    }

    [Fact]
    [Requirement("FRM-08")]
    public async Task All_other_members_get_an_email_in_their_language_once()
    {
        await SetUpEmailAsync();
        var farm = await CreateFarmAsync("Miller Farm");
        var second = await _factory.AddUserAsync("Jan Novak");
        await _factory.AddMemberAsync(farm.Id, second.Id);
        (await farm.MemberBrowser.PutAsync(
            "/app/api/account/preferences", new { language = "de", unitSystem = "Metric", colorScheme = "Auto" })).Dispose();

        await DeleteFarmAsync(farm);
        await DeleteFarmAsync(farm);

        var german = await MailToAsync(farm.Member.Email);
        Assert.Equal("Miller Farm wird gelöscht", german.Subject);
        Assert.Contains("Thomas Miller hat den Betrieb „Miller Farm“", german.Text, StringComparison.Ordinal);
        var english = await MailToAsync(second.Email);
        Assert.Equal("Miller Farm will be deleted", english.Subject);
        Assert.Contains($"http://localhost/farms/{farm.Id}", english.Text, StringComparison.Ordinal);
        Assert.Contains(
            TimeZoneInfo.ConvertTime(_factory.Clock.GetUtcNow().AddDays(7), _factory.Clock.LocalTimeZone)
                .ToString("d MMMM yyyy", System.Globalization.CultureInfo.GetCultureInfo("en-GB")),
            english.Text, StringComparison.Ordinal);

        // Mails go out in order: after this one, no other can be on its way.
        await _admin.PostAsync($"/app/api/admin/users/{farm.Owner.Id}/deletion", null);
        await MailToAsync(farm.Owner.Email);
        Assert.Equal(3, _smtp.Mails.Count);
    }

    [Fact]
    [Requirement("FRM-05")]
    [Requirement("ACC-09")]
    public async Task Deleting_the_account_needs_a_choice_for_each_farm_that_would_be_without_an_owner()
    {
        var farm = await CreateFarmAsync("Miller Farm");
        var disabled = await _factory.AddUserAsync("Disabled Owner");
        await _factory.AddMemberAsync(farm.Id, disabled.Id, FarmRole.Owner);
        await DisableAsync(disabled);
        // Besides the farm of the new account, which has no other member: one with another owner, and one that is deleted already.
        var stays = await CreateFarmAsync("Baker & Sons");
        await _factory.AddMemberAsync(stays.Id, farm.Owner.Id, FarmRole.Owner);
        var scheduled = await CreateFarmAsync("Old Farm");
        await _factory.AddMemberAsync(scheduled.Id, farm.Owner.Id);
        await DeleteFarmAsync(scheduled);

        var shown = await farm.OwnerBrowser.GetJsonAsync<FarmAtDeletionDto[]>("/app/api/account/deletion");
        Assert.Equal(
            new[] { ("Miller Farm", "NeedsChoice"), ("Baker & Sons", "Stays"), ("Old Farm", "DeletionScheduled") }.Order(),
            shown.Select(row => (row.Name!, row.Outcome)).Order());
        Assert.Equal([farm.Member.Id], shown.Single(row => row.Outcome == "NeedsChoice").Candidates.Select(person => person.UserId));

        var stranger = await _factory.AddUserAsync();
        foreach (var refused in new object[]
        {
            new { },
            new { farms = Array.Empty<object>() },
            new { farms = new[] { new { farmId = farm.Id, newOwner = stranger.Id } } },
            new { farms = new[] { new { farmId = farm.Id, newOwner = disabled.Id } } },
            new { farms = new[] { new { farmId = farm.Id, newOwner = farm.Owner.Id } } },
            new { farms = new[] { new { farmId = stays.Id, delete = true } } },
            new { farms = new[] { new { farmId = farm.Id, delete = true }, new { farmId = stays.Id, delete = true } } },
            new { farms = new[] { new { farmId = farm.Id, delete = true }, new { farmId = farm.Id, delete = true } } },
        })
        {
            await ExpectAsync(HttpStatusCode.Conflict, DeleteAccountAsync(farm.OwnerBrowser, refused), "FarmsNeedChoice");
        }

        foreach (var invalid in new object[]
        {
            new { farms = new[] { new { farmId = farm.Id } } },
            new { farms = new[] { new { farmId = farm.Id, newOwner = farm.Member.Id, delete = true } } },
            new { farms = new object?[] { null } },
        })
        {
            await ExpectAsync(HttpStatusCode.BadRequest, DeleteAccountAsync(farm.OwnerBrowser, invalid), "InvalidRequest");
        }

        // Nothing has changed.
        Assert.NotNull((await farm.OwnerBrowser.OpenAsync()).Account);
        Assert.Equal("Member", await RoleAsync(farm.Id, farm.Member.Id));
        Assert.Equal(HttpStatusCode.OK, await SyncAsync(farm));
    }

    [Fact]
    [Requirement("FRM-05")]
    [Requirement("ACC-09")]
    public async Task The_new_owner_has_the_role_at_once_and_keeps_it()
    {
        var farm = await CreateFarmAsync("Miller Farm");
        await ExpectAsync(
            HttpStatusCode.OK, DeleteAccountAsync(farm.OwnerBrowser, new { farms = new[] { new { farmId = farm.Id, newOwner = farm.Member.Id } } }));

        await ExpectAsync(HttpStatusCode.Created, farm.MemberBrowser.PostAsync($"{farm.Path}/devices", new { name = "Second" }));
        Assert.Equal(HttpStatusCode.OK, await SyncAsync(farm));
        // The farm is not named at login: it stays.
        Assert.Empty(await FarmsAtLoginAsync(farm.Owner));

        await CancelAtLoginAsync(farm.Owner);
        Assert.Equal("Owner", await RoleAsync(farm.Id, farm.Member.Id));
        Assert.Equal("Owner", await RoleAsync(farm.Id, farm.Owner.Id));
    }

    [Fact]
    [Requirement("FRM-05")]
    [Requirement("ACC-09")]
    public async Task A_farm_deleted_with_the_account_is_kept_with_it()
    {
        await SetUpEmailAsync();
        var farm = await CreateFarmAsync("Miller Farm");
        // The person deleted this one on its own before: cancelling the deletion of the account does not keep it.
        var earlier = await CreateFarmAsync("Old Farm", farm.Owner);
        await DeleteFarmAsync(earlier);
        _factory.Clock.Advance(TimeSpan.FromHours(1));

        await ExpectAsync(
            HttpStatusCode.OK, DeleteAccountAsync(farm.OwnerBrowser, new { farms = new[] { new { farmId = farm.Id, delete = true } } }));

        Assert.Equal(HttpStatusCode.Unauthorized, await SyncAsync(farm));
        Assert.Equal("Miller Farm will be deleted", (await MailToAsync(farm.Member.Email)).Subject);
        Assert.Contains("together with the farm “Miller Farm”.", (await MailToAsync(farm.Owner.Email)).Text, StringComparison.Ordinal);
        Assert.Equal(["Miller Farm"], await FarmsAtLoginAsync(farm.Owner));

        await CancelAtLoginAsync(farm.Owner);
        Assert.Equal(HttpStatusCode.OK, await SyncAsync(farm));
        Assert.Equal(HttpStatusCode.Unauthorized, await SyncAsync(earlier));
        _factory.Clock.Advance(TimeSpan.FromDays(8));
        await DailyRunAsync();
        Assert.True(await FarmExistsAsync(farm.Id));
        Assert.False(await FarmExistsAsync(earlier.Id));
    }

    [Fact]
    [Requirement("FRM-05")]
    [Requirement("FRM-07")]
    [Requirement("ACC-09")]
    public async Task After_seven_days_the_chosen_farms_are_gone_and_the_others_keep_what_the_person_did()
    {
        var farm = await CreateFarmAsync("Miller Farm");
        var handed = await CreateFarmAsync("Home Farm", farm.Owner);
        var field = (await farm.OwnerBrowser.GetJsonAsync<JsonElement>($"{handed.Path}/fields"))[0].GetProperty("id").GetGuid();
        await ExpectAsync(HttpStatusCode.NoContent, farm.OwnerBrowser.PostAsync($"{handed.Path}/fields/{field}/trash", null));
        var kept = await CreateFarmAsync("Baker & Sons", farm.Owner);
        await SetRoleAsync(kept, kept.Member, "Owner");

        await ExpectAsync(HttpStatusCode.OK, DeleteAccountAsync(farm.OwnerBrowser, new
        {
            farms = new object[] { new { farmId = farm.Id, delete = true }, new { farmId = handed.Id, newOwner = handed.Member.Id } },
        }));
        // One that the person deleted on its own shortly before, so that it is still there after the account.
        var later = await CreateFarmAsync("Old Farm");
        await _factory.AddMemberAsync(later.Id, farm.Owner.Id, FarmRole.Owner);
        _factory.Clock.Advance(TimeSpan.FromHours(1));
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            Assert.Equal(FarmDeletionResult.Changed, (await scope.ServiceProvider.GetRequiredService<FarmDeletion>()
                .ScheduleAsync(new FarmAccess(later.Id, farm.Owner.Id, FarmRole.Owner), Cancellation)).Result);
        }

        _factory.Clock.Advance(TimeSpan.FromDays(7) - TimeSpan.FromMinutes(30));
        await DailyRunAsync();

        // Nobody can say any more who deleted it.
        using (var laterBrowser = await _factory.CreateLoggedInClientAsync(later.Owner))
        {
            var deletion = (await laterBrowser.GetJsonAsync<DeletedFarmDto[]>("/app/api/farms")).Single(row => row.Id == later.Id).Deletion!;
            Assert.Null(deletion.DeletedBy.Name);
            await using var scope = _factory.Services.CreateAsyncScope();
            Assert.Null((await scope.ServiceProvider.GetRequiredService<IFarmStore>().FindAsync(later.Id, Cancellation))!.DeletedBy);
        }

        Assert.False(await FarmExistsAsync(farm.Id));
        using var browser = await _factory.CreateLoggedInClientAsync(handed.Member);
        var trashedBy = (await browser.GetJsonAsync<JsonElement>($"{handed.Path}/trash"))[0].GetProperty("trashedBy");
        Assert.Equal(JsonValueKind.Null, trashedBy.GetProperty("name").ValueKind);
        Assert.Equal(HttpStatusCode.OK, await SyncAsync(kept));
    }

    [Fact]
    [Requirement("FRM-05")]
    public async Task Another_owner_can_keep_a_farm_whose_owner_deleted_it_with_the_account()
    {
        var farm = await CreateFarmAsync("Miller Farm");
        var other = await _factory.AddUserAsync("Anna Miller");
        await _factory.AddMemberAsync(farm.Id, other.Id, FarmRole.Owner);
        await DisableAsync(other);
        await ExpectAsync(
            HttpStatusCode.OK, DeleteAccountAsync(farm.OwnerBrowser, new { farms = new[] { new { farmId = farm.Id, delete = true } } }));
        await EnableAsync(other);

        using (var browser = await _factory.CreateLoggedInClientAsync(other))
        {
            await ExpectAsync(HttpStatusCode.NoContent, browser.DeleteAsync($"{farm.Path}/deletion"));
        }

        Assert.Empty(await FarmsAtLoginAsync(farm.Owner));
        _factory.Clock.Advance(TimeSpan.FromDays(8));
        await DailyRunAsync();
        Assert.Equal("Owner", await RoleAsync(farm.Id, other.Id));
        Assert.Equal(HttpStatusCode.OK, await SyncAsync(farm));
    }

    [Theory]
    [InlineData("nobody else", "Anna")]
    [InlineData("the first is disabled", "Jan")]
    [InlineData("all are disabled", "Anna")]
    [InlineData("another owner by then", "Lea")]
    [InlineData("another owner is disabled", "Anna,Lea")]
    [Requirement("FRM-05")]
    public async Task After_a_deletion_by_an_admin_the_person_who_joined_first_becomes_an_owner(string what, string owners)
    {
        var owner = await _factory.AddUserAsync("Thomas Miller");
        var farmId = await _factory.FarmOfAsync(owner.Id);
        var people = new Dictionary<string, TestUser>();
        foreach (var name in new[] { "Anna", "Jan", "Lea" })
        {
            _factory.Clock.Advance(TimeSpan.FromMinutes(1));
            people[name] = await _factory.AddUserAsync(name);
            await _factory.AddMemberAsync(farmId, people[name].Id);
        }

        await ExpectAsync(HttpStatusCode.OK, _admin.PostAsync($"/app/api/admin/users/{owner.Id}/deletion", null));
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var store = scope.ServiceProvider.GetRequiredService<IFarmStore>();
            if (what.StartsWith("another owner", StringComparison.Ordinal))
            {
                await store.SetRoleAsync(farmId, people["Lea"].Id, FarmRole.Owner, Cancellation);
            }
        }

        foreach (var name in what switch
        {
            "the first is disabled" => ["Anna"],
            "all are disabled" => ["Anna", "Jan", "Lea"],
            "another owner is disabled" => ["Lea"],
            _ => Array.Empty<string>(),
        })
        {
            await DisableAsync(people[name]);
        }

        _factory.Clock.Advance(TimeSpan.FromDays(8));
        await DailyRunAsync();

        await using var check = _factory.Services.CreateAsyncScope();
        var members = await check.ServiceProvider.GetRequiredService<IFarmStore>().ListMembersAsync(farmId, Cancellation);
        Assert.Equal(3, members.Count);
        Assert.Equal(owners, string.Join(',', members.Where(member => member.Role == FarmRole.Owner).Select(member => member.Name)));
    }

    /// <summary>The dialog said that the farm stays, or did not show it. It is not deleted before the user has seen that.</summary>
    [Theory]
    [InlineData("left")]
    [InlineData("joined")]
    [InlineData("created")]
    [Requirement("FRM-05")]
    public async Task The_deletion_is_refused_when_other_farms_would_be_deleted_than_the_user_saw(string what)
    {
        var farm = await CreateFarmAsync("Miller Farm");
        var seen = Array.Empty<object>();
        switch (what)
        {
            case "left":
                await SetRoleAsync(farm, farm.Member, "Owner");
                await ExpectAsync(HttpStatusCode.NoContent, farm.MemberBrowser.DeleteAsync($"{farm.Path}/members/{farm.Member.Id}"));
                break;
            case "joined":
                // Deleted without other members, as shown; now someone is there.
                seen = [new { farmId = farm.Id, delete = true }];
                await SetRoleAsync(farm, farm.Member, "Owner");
                break;
            default:
                await SetRoleAsync(farm, farm.Member, "Owner");
                await ExpectAsync(HttpStatusCode.Created, farm.OwnerBrowser.PostAsync("/app/api/farms", new { name = "New" }));
                break;
        }

        await ExpectAsync(HttpStatusCode.Conflict, DeleteAccountAsync(farm.OwnerBrowser, new { farms = seen }), "FarmsNeedChoice");

        Assert.NotNull((await farm.OwnerBrowser.OpenAsync()).Account);
        Assert.Equal(HttpStatusCode.OK, await SyncAsync(farm));
        var now = (await farm.OwnerBrowser.GetJsonAsync<FarmAtDeletionDto[]>("/app/api/account/deletion"))
            .Where(row => row.Outcome == "Deleted").Select(row => new { farmId = row.Id, delete = true });
        await ExpectAsync(HttpStatusCode.OK, DeleteAccountAsync(farm.OwnerBrowser, new { farms = now }));
    }

    [Fact]
    [Requirement("FRM-05")]
    [Requirement("ACC-09")]
    public async Task An_admin_who_cancels_the_deletion_also_keeps_the_chosen_farm()
    {
        var farm = await CreateFarmAsync("Miller Farm");
        await ExpectAsync(
            HttpStatusCode.OK, DeleteAccountAsync(farm.OwnerBrowser, new { farms = new[] { new { farmId = farm.Id, delete = true } } }));

        await ExpectAsync(HttpStatusCode.NoContent, _admin.DeleteAsync($"/app/api/admin/users/{farm.Owner.Id}/deletion"));

        Assert.Equal(HttpStatusCode.OK, await SyncAsync(farm));
    }

    [Fact]
    [Requirement("FRM-08")]
    public async Task Members_are_told_at_most_three_times_a_day()
    {
        await SetUpEmailAsync();
        var farm = await CreateFarmAsync("Miller Farm");
        for (var round = 0; round < 5; round++)
        {
            await DeleteFarmAsync(farm);
            await ExpectAsync(HttpStatusCode.NoContent, farm.OwnerBrowser.DeleteAsync($"{farm.Path}/deletion"));
        }

        // Mails go out in order: after this one, no other can be on its way.
        await _admin.PostAsync($"/app/api/admin/users/{farm.Owner.Id}/deletion", null);
        await MailToAsync(farm.Owner.Email);
        Assert.Equal(3, _smtp.Mails.Count(mail => mail.To.Contains(farm.Member.Email)));
    }

    /// <summary>With an invitation, someone can have an account with the address of a person who never asked for it.</summary>
    [Fact]
    [Requirement("ACC-09")]
    [Requirement("FRM-03")]
    public async Task The_user_of_an_account_is_told_at_most_three_times_a_day()
    {
        await SetUpEmailAsync();
        var farm = await CreateFarmAsync("Miller Farm");
        await SetRoleAsync(farm, farm.Member, "Owner");
        var browser = farm.OwnerBrowser;
        for (var round = 0; round < 5; round++)
        {
            await ExpectAsync(HttpStatusCode.OK, DeleteAccountAsync(browser, new { farms = Array.Empty<object>() }));
            await CancelAtLoginAsync(farm.Owner);
            browser = await _factory.CreateLoggedInClientAsync(farm.Owner);
        }

        // Mails go out in order: after this one, no other can be on its way.
        await _admin.PostAsync($"/app/api/admin/users/{farm.Member.Id}/deletion", null);
        await MailToAsync(farm.Member.Email);
        Assert.Equal(3, _smtp.Mails.Count(mail => mail.To.Contains(farm.Owner.Email)));
    }

    /// <summary>Otherwise, someone could create many farms, or many accounts, and send emails with each.</summary>
    [Fact]
    public void One_user_causes_at_most_50_emails_about_deletions_in_a_day_and_all_together_200()
    {
        var limit = new DeletionMailLimit(_factory.Clock);
        for (var user = 0; user < 4; user++)
        {
            var id = Guid.NewGuid();
            Assert.All(Enumerable.Range(0, 50), _ => Assert.True(limit.TryAdd(id)));
            Assert.False(limit.TryAdd(id));
        }

        Assert.False(limit.TryAdd(Guid.NewGuid()));
        _factory.Clock.Advance(TimeSpan.FromDays(1));
        Assert.True(limit.TryAdd(Guid.NewGuid()));
    }

    /// <summary>The request passed the first check, and then waits for another change to finish.</summary>
    [Theory]
    [Requirement("FRM-02")]
    [Requirement("FRM-04")]
    [Requirement("FRM-08")]
    [InlineData("removed", HttpStatusCode.NotFound, null)]
    [InlineData("demoted", HttpStatusCode.Forbidden, "OwnerRequired")]
    [InlineData("locked", HttpStatusCode.Conflict, "FarmLocked")]
    public async Task Someone_who_loses_a_right_while_the_request_waits_cannot_use_it_any_more(string how, HttpStatusCode status, string? code)
    {
        var farm = await CreateFarmAsync("Miller Farm");
        await SetRoleAsync(farm, farm.Member, "Owner");
        var tractor = (await farm.OwnerBrowser.GetJsonAsync<JsonElement>($"{farm.Path}/devices"))[0].GetProperty("id").GetGuid();
        var third = await _factory.AddUserAsync("Jan Novak");
        await _factory.AddMemberAsync(farm.Id, third.Id);
        using var invited = await farm.OwnerBrowser.PostAsync($"{farm.Path}/invitations", new { email = "lea@example.com", role = "Member" });
        var invitation = (await invited.Content.ReadFromJsonAsync<JsonElement>(Cancellation)).GetProperty("invitation").GetProperty("id").GetGuid();

        Task<HttpResponseMessage>[] requests;
        using (await _factory.Services.GetRequiredService<WriteLock>().AcquireAsync(Cancellation))
        {
            requests =
            [
                farm.MemberBrowser.PostAsync($"{farm.Path}/devices", new { name = "Own key" }),
                farm.MemberBrowser.PostAsync($"{farm.Path}/devices/{tractor}/key", null),
                farm.MemberBrowser.PutAsync($"{farm.Path}/name", new { name = "Other name" }),
                farm.MemberBrowser.PutAsync($"{farm.Path}/members/{third.Id}/role", new { role = "Owner" }),
                farm.MemberBrowser.DeleteAsync($"{farm.Path}/members/{third.Id}"),
                farm.MemberBrowser.PostAsync($"{farm.Path}/invitations", new { email = "eva@example.com", role = "Member" }),
                farm.MemberBrowser.PostAsync($"{farm.Path}/invitations/{invitation}/renew", null),
                farm.MemberBrowser.DeleteAsync($"{farm.Path}/invitations/{invitation}"),
            ];
            await Task.Delay(TimeSpan.FromMilliseconds(1000), Cancellation);
            Assert.All(requests, request => Assert.False(request.IsCompleted));

            await TakeRightAsync(farm, how);
        }

        foreach (var request in requests)
        {
            await ExpectAsync(status, request, code);
        }

        await using var after = _factory.Services.CreateAsyncScope();
        var stored = after.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
        Assert.Equal(1, await stored.Devices.CountAsync(device => device.FarmId == farm.Id, Cancellation));
        Assert.Equal(FarmRole.Member, (await stored.FarmMembers.SingleAsync(row => row.FarmId == farm.Id && row.UserId == third.Id, Cancellation)).Role);
        Assert.Equal(invitation, (await stored.FarmInvitations.SingleAsync(row => row.FarmId == farm.Id, Cancellation)).Id);
        Assert.Equal(how == "locked" ? HttpStatusCode.Unauthorized : HttpStatusCode.OK, await SyncAsync(farm));
    }

    /// <summary>What every member may do with fields, and what only owners may, is checked again in the same way.</summary>
    [Theory]
    [Requirement("FRM-02")]
    [Requirement("FRM-04")]
    [Requirement("FRM-08")]
    [InlineData("removed", HttpStatusCode.NotFound, null)]
    [InlineData("demoted", HttpStatusCode.Forbidden, "OwnerRequired")]
    [InlineData("locked", HttpStatusCode.Conflict, "FarmLocked")]
    public async Task A_request_for_a_field_that_waits_is_checked_again(string how, HttpStatusCode status, string? code)
    {
        var farm = await CreateFarmAsync("Miller Farm");
        await SetRoleAsync(farm, farm.Member, "Owner");
        await AgShareUploads.FullUploadAsync(farm.Tractor, _factory.Clock, Guid.NewGuid(), AgShareUploads.Field("South", east: 1000));
        Guid kept, trashed, version;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var fields = await scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>().Fields.AsNoTracking()
                .Where(field => field.FarmId == farm.Id).OrderBy(field => field.Name).ToListAsync(Cancellation);
            (kept, version, trashed) = (fields[0].Id, fields[0].CurrentVersionId, fields[1].Id);
        }

        await ExpectAsync(HttpStatusCode.NoContent, farm.OwnerBrowser.PostAsync($"{farm.Path}/fields/{trashed}/trash", null));
        var trashedAt = (await farm.OwnerBrowser.GetJsonAsync<JsonElement>($"{farm.Path}/trash"))[0].GetProperty("trashedAt").GetString()!;

        Task<HttpResponseMessage>[] ofOwners, ofMembers;
        using (await _factory.Services.GetRequiredService<WriteLock>().AcquireAsync(Cancellation))
        {
            ofOwners =
            [
                farm.MemberBrowser.DeleteAsync($"{farm.Path}/fields/{trashed}?trashedAt={Uri.EscapeDataString(trashedAt)}"),
                farm.MemberBrowser.PostAsync($"{farm.Path}/trash/empty", new { fields = new[] { new { id = trashed, trashedAt } } }),
            ];
            ofMembers = how == "demoted" ? [] :
            [
                farm.MemberBrowser.PostAsync($"{farm.Path}/fields/{kept}/trash", null),
                farm.MemberBrowser.PostAsync($"{farm.Path}/fields/{trashed}/restore-from-trash", null),
                farm.MemberBrowser.PostAsync($"{farm.Path}/fields/{kept}/versions/{version}/restore", null),
            ];
            await Task.Delay(TimeSpan.FromMilliseconds(1000), Cancellation);
            Assert.All([.. ofOwners, .. ofMembers], request => Assert.False(request.IsCompleted));
            await TakeRightAsync(farm, how);
        }

        foreach (var request in ofOwners.Concat(ofMembers))
        {
            await ExpectAsync(status, request, code);
        }

        await using var after = _factory.Services.CreateAsyncScope();
        var stored = await after.ServiceProvider.GetRequiredService<AgFieldHubDbContext>().Fields.AsNoTracking()
            .Where(field => field.FarmId == farm.Id).ToDictionaryAsync(field => field.Id, field => field.TrashedAt is not null, Cancellation);
        Assert.Equal(new Dictionary<Guid, bool> { [kept] = false, [trashed] = true }, stored);
    }

    /// <summary>The key was checked before the farm was deleted, or before its last active member was disabled.</summary>
    [Theory]
    [Requirement("FRM-01")]
    [Requirement("FRM-08")]
    [InlineData("locked")]
    [InlineData("disabled")]
    public async Task An_upload_that_waits_is_refused_if_the_farm_does_not_sync_any_more(string how)
    {
        var farm = await CreateFarmAsync("Miller Farm");
        (await farm.Tractor.GetAsync("/api/fields", Cancellation)).Dispose();
        Task<HttpResponseMessage> upload;
        using var content = new StringContent(AgShareUploads.Field("South", east: 1000), System.Text.Encoding.UTF8, "application/json");
        using (await _factory.Services.GetRequiredService<WriteLock>().AcquireAsync(Cancellation))
        {
            upload = farm.Tractor.PutAsync($"/api/fields/{Guid.NewGuid()}", content, Cancellation);
            await Task.Delay(TimeSpan.FromMilliseconds(500), Cancellation);
            Assert.False(upload.IsCompleted);
            if (how == "locked")
            {
                await TakeRightAsync(farm, how);
            }
            else
            {
                await using var scope = _factory.Services.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>().Users
                    .Where(user => user.Id == farm.Owner.Id || user.Id == farm.Member.Id)
                    .ExecuteUpdateAsync(row => row.SetProperty(user => user.DisabledAt, _factory.Clock.GetUtcNow()), Cancellation);
            }
        }

        await ExpectAsync(HttpStatusCode.Unauthorized, upload);
        await using var after = _factory.Services.CreateAsyncScope();
        Assert.Equal(1, await after.ServiceProvider.GetRequiredService<AgFieldHubDbContext>().Fields.CountAsync(field => field.FarmId == farm.Id, Cancellation));
    }

    /// <summary>It is also the warning if someone else used the account, so it goes before those to the members.</summary>
    [Fact]
    [Requirement("ACC-09")]
    public async Task The_email_to_the_user_goes_first_and_the_members_get_none_above_the_limit()
    {
        await SetUpEmailAsync();
        var farm = await CreateFarmAsync("Miller Farm");
        var limit = _factory.Services.GetRequiredService<DeletionMailLimit>();
        Assert.All(Enumerable.Range(0, DeletionMailLimit.MaximumOfUser - 1), _ => Assert.True(limit.TryAdd(farm.Owner.Id)));

        await ExpectAsync(
            HttpStatusCode.OK, DeleteAccountAsync(farm.OwnerBrowser, new { farms = new[] { new { farmId = farm.Id, delete = true } } }));

        await MailToAsync(farm.Owner.Email);
        // Mails go out in order: after this one, no other can be on its way.
        await _admin.PostAsync($"/app/api/admin/users/{farm.Member.Id}/deletion", null);
        await MailToAsync(farm.Member.Email);
        Assert.Equal(2, _smtp.Mails.Count);
    }

    /// <summary>Until the account is gone, its user can still keep both. So the farm does not go before it.</summary>
    [Fact]
    [Requirement("FRM-05")]
    public async Task A_chosen_farm_goes_with_the_account()
    {
        var farm = await CreateFarmAsync("Miller Farm");
        await ExpectAsync(
            HttpStatusCode.OK, DeleteAccountAsync(farm.OwnerBrowser, new { farms = new[] { new { farmId = farm.Id, delete = true } } }));
        _factory.Clock.Advance(TimeSpan.FromDays(8));
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<FarmDeletion>().DeleteDueAsync(Cancellation);
            Assert.True(await FarmExistsAsync(farm.Id));
            await scope.ServiceProvider.GetRequiredService<IAccountStore>().DeleteAccountAsync(farm.Owner.Id, Cancellation);
        }

        Assert.False(await FarmExistsAsync(farm.Id));
    }

    /// <summary>The first member does not get the role because of someone who was not an owner.</summary>
    [Fact]
    [Requirement("FRM-05")]
    public async Task Deleting_the_account_of_a_member_changes_no_role()
    {
        var farm = await CreateFarmAsync("Miller Farm");
        var leaving = await _factory.AddUserAsync("Jan Novak");
        await _factory.AddMemberAsync(farm.Id, leaving.Id);
        await DisableAsync(farm.Owner);
        await ExpectAsync(HttpStatusCode.OK, _admin.PostAsync($"/app/api/admin/users/{leaving.Id}/deletion", null));
        _factory.Clock.Advance(TimeSpan.FromDays(8));
        await DailyRunAsync();

        Assert.Equal("Member", await RoleAsync(farm.Id, farm.Member.Id));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Requirement("FRM-02")]
    [Requirement("FRM-04")]
    public async Task The_last_owner_who_can_log_in_cannot_leave_or_give_up_the_role(bool disabled)
    {
        var farm = await CreateFarmAsync("Miller Farm");
        var other = await _factory.AddUserAsync("Anna Miller");
        await _factory.AddMemberAsync(farm.Id, other.Id, FarmRole.Owner);
        if (disabled)
        {
            await DisableAsync(other);
        }
        else
        {
            await ExpectAsync(HttpStatusCode.OK, _admin.PostAsync($"/app/api/admin/users/{other.Id}/deletion", null));
        }

        var own = $"{farm.Path}/members/{farm.Owner.Id}";
        await ExpectAsync(HttpStatusCode.Conflict, farm.OwnerBrowser.DeleteAsync(own), "LastOwner");
        await ExpectAsync(HttpStatusCode.Conflict, farm.OwnerBrowser.PutAsync($"{own}/role", new { role = "Member" }), "LastOwner");

        // Owners see why; members do not need to know.
        Assert.Equal(disabled ? "Disabled" : "DeletionScheduled", await StateAsync(farm.OwnerBrowser));
        Assert.Null(await StateAsync(farm.MemberBrowser));
        async Task<string?> StateAsync(WebClient browser) =>
            (await browser.GetJsonAsync<MemberDto[]>($"{farm.Path}/members")).Single(person => person.UserId == other.Id).Account;

        // The other one can still be removed, and the role can be passed on.
        await ExpectAsync(HttpStatusCode.NoContent, farm.OwnerBrowser.DeleteAsync($"{farm.Path}/members/{other.Id}"));
        await SetRoleAsync(farm, farm.Member, "Owner");
        await ExpectAsync(HttpStatusCode.NoContent, farm.OwnerBrowser.DeleteAsync(own));
    }

    /// <summary>Each sees the other as the remaining owner. The one who comes second has to choose.</summary>
    [Fact]
    [Requirement("FRM-05")]
    public async Task Two_owners_who_delete_their_accounts_at_the_same_time_do_not_leave_the_farm_without_one()
    {
        var farm = await CreateFarmAsync("Miller Farm");
        await SetRoleAsync(farm, farm.Member, "Owner");
        var ownFarm = (await farm.MemberBrowser.GetJsonAsync<FarmAtDeletionDto[]>("/app/api/account/deletion"))
            .Single(row => row.Outcome == "Deleted").Id;
        async Task<AccountDeletionResult> DeleteAsync(TestUser user)
        {
            await using var scope = _factory.Services.CreateAsyncScope();
            var deletion = scope.ServiceProvider.GetRequiredService<AccountDeletion>();
            return (await deletion.ScheduleOwnAsync(
                user.Id, user == farm.Member ? [new FarmChoice(ownFarm, null)] : [], Cancellation)).Result;
        }

        Task<AccountDeletionResult[]> both;
        using (await _factory.Services.GetRequiredService<WriteLock>().AcquireAsync(Cancellation))
        {
            both = Task.WhenAll(DeleteAsync(farm.Owner), DeleteAsync(farm.Member));
            await Task.Delay(TimeSpan.FromMilliseconds(300), Cancellation);
            Assert.False(both.IsCompleted);
        }

        Assert.Equal(new[] { AccountDeletionResult.Scheduled, AccountDeletionResult.FarmsNeedChoice }.Order(), (await both).Order());
    }

    /// <summary>Handing over the farm and locking the account happen together or not at all.</summary>
    [Fact]
    [Requirement("FRM-05")]
    [Requirement("ACC-03")]
    public async Task The_last_admin_hands_over_nothing_when_the_deletion_is_refused()
    {
        var admin = await _admin.GetJsonAsync<FarmDto[]>("/app/api/farms");
        var member = await _factory.AddUserAsync("Anna Miller");
        await _factory.AddMemberAsync(admin[0].Id, member.Id);

        await ExpectAsync(
            HttpStatusCode.Conflict,
            DeleteAccountAsync(_admin, new { farms = new[] { new { farmId = admin[0].Id, newOwner = member.Id } } }), "LastAdmin");

        Assert.Equal("Member", await RoleAsync(admin[0].Id, member.Id));
    }

    [Fact]
    [Requirement("FRM-08")]
    public async Task Device_add_refuses_a_farm_that_is_to_be_deleted()
    {
        var farm = await CreateFarmAsync("Miller Farm");
        await DeleteFarmAsync(farm);
        using var output = new StringWriter();
        using var error = new StringWriter();

        Assert.Equal(1, await new ManagementCommands(_factory.Services, output, error).InvokeAsync(["device", "add", farm.Owner.Email, "Second"]));

        Assert.Contains("The farm Miller Farm is to be deleted.", error.ToString(), StringComparison.Ordinal);
    }

    [GeneratedRegex(@"\{[^}]+\}")]
    private static partial Regex Parameter();

    private static async Task ExpectAsync(HttpStatusCode status, Task<HttpResponseMessage> request, string? code = null)
    {
        using var response = await request;
        Assert.Equal(status, response.StatusCode);
        if (code is not null)
        {
            Assert.Equal(code, (await response.Content.ReadFromJsonAsync<ApiErrorDto>(WebClient.Json, Cancellation))!.Code);
        }
    }

    /// <summary>Directly in the database, because the test holds the write lock.</summary>
    private async Task TakeRightAsync(TestFarm farm, string how)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
        var membership = db.FarmMembers.Where(row => row.FarmId == farm.Id && row.UserId == farm.Member.Id);
        await (how switch
        {
            "removed" => membership.ExecuteDeleteAsync(Cancellation),
            "demoted" => membership.ExecuteUpdateAsync(row => row.SetProperty(member => member.Role, FarmRole.Member), Cancellation),
            _ => db.Farms.Where(row => row.Id == farm.Id)
                .ExecuteUpdateAsync(row => row.SetProperty(each => each.DeletionDueAt, _factory.Clock.GetUtcNow().AddDays(7)), Cancellation),
        });
    }

    /// <summary>A farm of <paramref name="owner"/> or of a new person, with a member, a tractor and a field.</summary>
    private async Task<TestFarm> CreateFarmAsync(string name, TestUser? owner = null)
    {
        Guid farmId;
        if (owner is null)
        {
            owner = await _factory.AddUserAsync("Thomas Miller");
            farmId = await _factory.FarmOfAsync(owner.Id);
        }
        else
        {
            await using var scope = _factory.Services.CreateAsyncScope();
            farmId = (await scope.ServiceProvider.GetRequiredService<FarmOperations>().CreateAsync(owner.Id, name, Cancellation))!.Id;
        }

        string key;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IFarmStore>().SetNameAsync(farmId, name, Cancellation);
            key = (await scope.ServiceProvider.GetRequiredService<DeviceOperations>().AddAsOperatorAsync(farmId, "Tractor", Cancellation)).ApiKey;
        }

        var member = await _factory.AddUserAsync("Member of " + name);
        await _factory.AddMemberAsync(farmId, member.Id);
        var tractor = _factory.CreateClient();
        tractor.DefaultRequestHeaders.Authorization = new("ApiKey", key);
        await AgShareUploads.FullUploadAsync(tractor, _factory.Clock, Guid.NewGuid(), AgShareUploads.Field("North of " + name));
        return new TestFarm(
            farmId, owner, member, await _factory.CreateLoggedInClientAsync(owner), await _factory.CreateLoggedInClientAsync(member), tractor);
    }

    private static async Task<DateTimeOffset> DeleteFarmAsync(TestFarm farm)
    {
        using var response = await farm.OwnerBrowser.PostAsync($"{farm.Path}/deletion", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<DueDto>(WebClient.Json, Cancellation))!.DueAt;
    }

    private static Task<HttpResponseMessage> DeleteAccountAsync(WebClient browser, object request)
    {
        var body = JsonSerializer.SerializeToNode(request)!.AsObject();
        body["currentPassword"] = AgFieldHubFactory.Password;
        return browser.PostAsync("/app/api/account/deletion", body);
    }

    private static async Task<HttpStatusCode> SyncAsync(TestFarm farm)
    {
        using var response = await farm.Tractor.GetAsync("/api/fields", Cancellation);
        return response.StatusCode;
    }

    private static Task SetRoleAsync(TestFarm farm, TestUser user, string role) =>
        ExpectAsync(HttpStatusCode.NoContent, farm.OwnerBrowser.PutAsync($"{farm.Path}/members/{user.Id}/role", new { role }));

    private static async Task<string> InviteAsync(TestFarm farm, string email)
    {
        using var response = await farm.OwnerBrowser.PostAsync($"{farm.Path}/invitations?send=false", new { email, role = "Member" });
        var link = (await response.Content.ReadFromJsonAsync<JsonElement>(Cancellation)).GetProperty("link").GetString()!;
        return link[(link.IndexOf("#token=", StringComparison.Ordinal) + "#token=".Length)..];
    }

    private async Task<string?[]> FarmsAtLoginAsync(TestUser user)
    {
        using var browser = _factory.CreateWebClient();
        using var response = await browser.LoginAsync(user.Email, AgFieldHubFactory.Password);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<LoginProblemDto>(WebClient.Json, Cancellation))!.Farms;
    }

    private async Task CancelAtLoginAsync(TestUser user)
    {
        using var browser = _factory.CreateWebClient();
        await browser.OpenAsync();
        await ExpectAsync(HttpStatusCode.OK, browser.PostAsync(
            "/app/api/session", new { email = user.Email, password = AgFieldHubFactory.Password, cancelDeletion = true }));
    }

    private async Task DisableAsync(TestUser user)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AccountAdministration>().DisableAsync(user.Id, Cancellation);
    }

    private async Task EnableAsync(TestUser user)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AccountAdministration>().EnableAsync(user.Id, Cancellation);
    }

    private async Task<string> RoleAsync(Guid farmId, Guid userId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return $"{(await scope.ServiceProvider.GetRequiredService<IFarmStore>().FindAccessAsync(farmId, userId, Cancellation))!.Role}";
    }

    private async Task<bool> FarmExistsAsync(Guid farmId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IFarmStore>().FindAsync(farmId, Cancellation) is not null;
    }

    private async Task DailyRunAsync() =>
        await new MaintenanceService(
            _factory.Services, _factory.Services.GetRequiredService<DataFolder>(), _factory.Clock, NullLogger<MaintenanceService>.Instance)
            .RunAsync(Cancellation);

    private Task SetUpEmailAsync() =>
        ExpectAsync(HttpStatusCode.NoContent, _admin.PutAsync("/app/api/admin/settings/email", new
        {
            host = "127.0.0.1",
            port = _smtp.Port,
            security = "None",
            senderAddress = "hub@example.com",
        }));

    private async Task<ReceivedMail> MailToAsync(string address)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            if (_smtp.Mails.FirstOrDefault(mail => mail.To.Contains(address)) is { } mail)
            {
                return mail;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(50), Cancellation);
        }

        throw new InvalidOperationException($"No mail to {address} arrived.");
    }

    private sealed record TestFarm(Guid Id, TestUser Owner, TestUser Member, WebClient OwnerBrowser, WebClient MemberBrowser, HttpClient Tractor)
    {
        public string Path => $"/app/api/farms/{Id}";
    }

    private sealed record DueDto(DateTimeOffset DueAt);

    private sealed record PersonDto(string? Name, bool IsYou);

    private sealed record FarmDeletionDto(DateTimeOffset DueAt, DateTimeOffset DeletedAt, PersonDto DeletedBy, string[] Owners);

    private sealed record DeletedFarmDto(Guid Id, string? Name, string Role, FarmDeletionDto? Deletion);

    private sealed record CandidateDto(Guid UserId, string Name);

    private sealed record FarmAtDeletionDto(Guid Id, string? Name, string Outcome, CandidateDto[] Candidates);

    private sealed record MemberDto(Guid UserId, string? Account);

    private sealed record LoginProblemDto(string Code, string?[] Farms);
}
