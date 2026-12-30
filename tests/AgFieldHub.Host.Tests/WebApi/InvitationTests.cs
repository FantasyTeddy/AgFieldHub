using System.Net;
using AgFieldHub.Core.Operations;
using AgFieldHub.Storage;
using AgFieldHub.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Host.Tests.WebApi;

/// <summary>Invitations: one address, one link, seven days, used once (ACC-02, ACC-05).</summary>
[Requirement("ACC-05")]
public sealed class InvitationTests : IAsyncLifetime
{
    private const string Password = "the password of the invited farmer";

    private readonly AgFieldHubFactory _factory = new();

    private WebClient _admin = null!;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        var admin = await _factory.AddUserAsync();
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AccountAdministration>().SetAdminAsync(admin.Id, true, Cancellation);
        }

        _admin = await _factory.CreateLoggedInClientAsync(admin);
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    [Requirement("ACC-02")]
    public async Task The_invited_person_gets_an_account_with_the_invited_address_and_is_logged_in()
    {
        var invitation = await InviteAsync("Lea@Example.com");
        Assert.StartsWith("http://localhost/invitation#token=", invitation.Link, StringComparison.Ordinal);
        Assert.Equal(TimeSpan.FromDays(7), invitation.Invitation.ExpiresAt - _factory.Clock.GetUtcNow());
        Assert.Single(await _admin.GetJsonAsync<InvitationDto[]>("/app/api/admin/invitations"));

        using var visitor = _factory.CreateWebClient();
        await visitor.OpenAsync();
        using (var lookup = await visitor.PostAsync("/app/api/invitation/lookup", new { token = Token(invitation) }))
        {
            Assert.Equal(HttpStatusCode.OK, lookup.StatusCode);
            Assert.Equal("Lea@Example.com", (await lookup.Content.ReadFromJsonAsync<LookupDto>(WebClient.Json, Cancellation))!.Email);
        }

        using (var accept = await visitor.PostAsync("/app/api/invitation/accept", new { name = "Ann Newcomer", token = Token(invitation), password = Password }))
        {
            Assert.Equal(HttpStatusCode.OK, accept.StatusCode);
        }

        var account = (await visitor.OpenAsync()).Account!;
        Assert.Equal("Lea@Example.com", account.Email);
        Assert.False(account.IsAdmin);
        Assert.Empty(await _admin.GetJsonAsync<InvitationDto[]>("/app/api/admin/invitations"));

        // Used once.
        using var again = _factory.CreateWebClient();
        await again.OpenAsync();
        using var second = await again.PostAsync("/app/api/invitation/accept", new { name = "Ann Newcomer", token = Token(invitation), password = Password });
        await AssertProblemAsync(second, HttpStatusCode.BadRequest, "InvalidLink");
    }

    [Fact]
    public async Task An_invitation_expires_after_7_days_and_a_new_link_makes_it_valid_again()
    {
        var invitation = await InviteAsync("late@example.com");
        _factory.Clock.Advance(TimeSpan.FromDays(7) + TimeSpan.FromMinutes(1));

        using var visitor = _factory.CreateWebClient();
        await visitor.OpenAsync();
        using (var expired = await visitor.PostAsync("/app/api/invitation/lookup", new { token = Token(invitation) }))
        {
            await AssertProblemAsync(expired, HttpStatusCode.BadRequest, "InvalidLink");
        }

        Assert.True(Assert.Single(await _admin.GetJsonAsync<InvitationDto[]>("/app/api/admin/invitations")).Expired);

        using var renewed = await _admin.PostAsync($"/app/api/admin/invitations/{invitation.Invitation.Id}/renew", null);
        var fresh = (await renewed.Content.ReadFromJsonAsync<NewInvitationDto>(WebClient.Json, Cancellation))!;

        // The old link stays dead; the new one works.
        using (var old = await visitor.PostAsync("/app/api/invitation/lookup", new { token = Token(invitation) }))
        {
            await AssertProblemAsync(old, HttpStatusCode.BadRequest, "InvalidLink");
        }

        using var accept = await visitor.PostAsync("/app/api/invitation/accept", new { name = "Ann Newcomer", token = Token(fresh), password = Password });
        Assert.Equal(HttpStatusCode.OK, accept.StatusCode);
    }

    [Fact]
    public async Task Inviting_an_address_again_replaces_the_earlier_link_and_a_cancelled_invitation_no_longer_works()
    {
        var first = await InviteAsync("twice@example.com");
        var second = await InviteAsync("TWICE@example.com");
        Assert.Single(await _admin.GetJsonAsync<InvitationDto[]>("/app/api/admin/invitations"));

        using var visitor = _factory.CreateWebClient();
        await visitor.OpenAsync();
        using (var old = await visitor.PostAsync("/app/api/invitation/lookup", new { token = Token(first) }))
        {
            await AssertProblemAsync(old, HttpStatusCode.BadRequest, "InvalidLink");
        }

        using (var cancel = await _admin.DeleteAsync($"/app/api/admin/invitations/{second.Invitation.Id}"))
        {
            Assert.Equal(HttpStatusCode.NoContent, cancel.StatusCode);
        }

        using var accept = await visitor.PostAsync("/app/api/invitation/accept", new { name = "Ann Newcomer", token = Token(second), password = Password });
        await AssertProblemAsync(accept, HttpStatusCode.BadRequest, "InvalidLink");
    }

    [Theory]
    [InlineData("not an address", HttpStatusCode.BadRequest, "InvalidEmail")]
    [InlineData("existing", HttpStatusCode.Conflict, "EmailTaken")]
    public async Task Invalid_or_existing_addresses_cannot_be_invited(string email, HttpStatusCode status, string code)
    {
        if (email == "existing")
        {
            email = (await _factory.AddUserAsync()).Email;
        }

        using var response = await _admin.PostAsync("/app/api/admin/invitations", new { email });

        await AssertProblemAsync(response, status, code);
    }

    [Fact]
    public async Task Invitations_can_be_searched_by_address()
    {
        await InviteAsync("anna@example.com");
        await InviteAsync("beat@example.com");

        var found = await _admin.GetJsonAsync<InvitationDto[]>("/app/api/admin/invitations?search=BEAT");

        Assert.Equal("beat@example.com", Assert.Single(found).Email);
    }

    [Fact]
    public async Task A_refused_password_keeps_the_invitation_open()
    {
        var invitation = await InviteAsync("careful@example.com");
        using var visitor = _factory.CreateWebClient();
        await visitor.OpenAsync();

        using (var refused = await visitor.PostAsync("/app/api/invitation/accept", new { name = "Ann Newcomer", token = Token(invitation), password = "too short" }))
        {
            await AssertProblemAsync(refused, HttpStatusCode.BadRequest, "PasswordTooShort");
        }

        using var accept = await visitor.PostAsync("/app/api/invitation/accept", new { name = "Ann Newcomer", token = Token(invitation), password = Password });
        Assert.Equal(HttpStatusCode.OK, accept.StatusCode);
    }

    [Fact]
    [Requirement("NFR-08")]
    public async Task Only_a_hash_of_the_link_is_stored()
    {
        var invitation = await InviteAsync("secret@example.com");

        await using var scope = _factory.Services.CreateAsyncScope();
        var stored = await scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>().Invitations.SingleAsync(Cancellation);
        Assert.NotEqual(Token(invitation), stored.TokenHash);
        Assert.DoesNotContain(Token(invitation), stored.TokenHash, StringComparison.Ordinal);
    }

    [Fact]
    [Requirement("ACC-03")]
    public async Task Users_cannot_invite()
    {
        var user = await _factory.AddUserAsync();
        using var browser = await _factory.CreateLoggedInClientAsync(user);

        using var response = await browser.PostAsync("/app/api/admin/invitations", new { email = "friend@example.com" });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private async Task<NewInvitationDto> InviteAsync(string email)
    {
        using var response = await _admin.PostAsync("/app/api/admin/invitations", new { email });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<NewInvitationDto>(WebClient.Json, Cancellation))!;
    }

    /// <summary>The token after "#token=" in the link, as the invitation page reads it.</summary>
    private static string Token(NewInvitationDto invitation) => invitation.Link[(invitation.Link.IndexOf("#token=", StringComparison.Ordinal) + 7)..];

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(code, (await response.Content.ReadFromJsonAsync<ApiErrorDto>(WebClient.Json, Cancellation))!.Code);
    }

    private sealed record InvitationDto(Guid Id, string Email, DateTimeOffset ExpiresAt, bool Expired);

    private sealed record NewInvitationDto(InvitationDto Invitation, string Link);

    private sealed record LookupDto(string Email, DateTimeOffset ExpiresAt);
}
