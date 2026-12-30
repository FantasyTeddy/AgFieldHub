using System.Net;
using System.Text.RegularExpressions;
using AgFieldHub.Core.Operations;
using AgFieldHub.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Host.Tests.WebApi;

/// <summary>Invitations and password reset links by email, when email is set up (ACC-05).</summary>
[Requirement("ACC-05")]
public sealed partial class EmailDeliveryTests : IAsyncLifetime
{
    private readonly AgFieldHubFactory _factory = new();
    private readonly FakeSmtpServer _smtp = new();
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
        using var response = await _admin.PutAsync("/app/api/admin/settings/email", new
        {
            host = "127.0.0.1",
            port = _smtp.Port,
            security = "None",
            senderAddress = "hub@example.com",
        });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        await _smtp.DisposeAsync();
        await _factory.DisposeAsync();
    }

    [Fact]
    [Requirement("ACC-02")]
    public async Task An_invitation_is_sent_and_its_mailed_link_creates_the_account()
    {
        var invitation = await InviteAsync("lea@example.com");

        Assert.True(invitation.Sent);
        Assert.Null(invitation.Link);
        var mail = Assert.Single(_smtp.Mails);
        Assert.Equal(["lea@example.com"], mail.To);
        Assert.Equal("Your invitation to AgFieldHub", mail.Subject);
        var token = TokenIn(mail.Text, "invitation#token=");

        using var visitor = _factory.CreateWebClient();
        await visitor.OpenAsync();
        using var accept = await visitor.PostAsync("/app/api/invitation/accept", new { name = "Ann Newcomer", token, password = "the password of the invited farmer" });
        Assert.Equal(HttpStatusCode.OK, accept.StatusCode);
    }

    [Fact]
    public async Task An_address_that_no_mail_can_be_sent_to_is_reported_and_the_link_shown()
    {
        var invitation = await InviteAsync("lea miller@example.com");

        Assert.False(invitation.Sent);
        Assert.NotNull(invitation.SendError);
        Assert.NotNull(invitation.Link);
        Assert.Empty(_smtp.Mails);
    }

    [Fact]
    public async Task Showing_the_link_instead_makes_a_new_link_and_the_mailed_one_stops_working()
    {
        var invitation = await InviteAsync("lea@example.com");
        var mailed = TokenIn(Assert.Single(_smtp.Mails).Text, "invitation#token=");

        using var response = await _admin.PostAsync($"/app/api/admin/invitations/{invitation.Invitation.Id}/renew?send=false", null);
        var shown = (await response.Content.ReadFromJsonAsync<NewInvitationDto>(WebClient.Json, Cancellation))!;

        Assert.False(shown.Sent);
        Assert.NotNull(shown.Link);
        Assert.Single(_smtp.Mails);
        using var visitor = _factory.CreateWebClient();
        await visitor.OpenAsync();
        using var old = await visitor.PostAsync("/app/api/invitation/lookup", new { token = mailed });
        Assert.Equal(HttpStatusCode.BadRequest, old.StatusCode);
    }

    [Fact]
    public async Task An_invitation_is_written_in_the_language_of_the_server()
    {
        // Not in the language of the admin, which says nothing about the invited person.
        (await _admin.PutAsync("/app/api/account/preferences", new { language = "en", unitSystem = "Metric", colorScheme = "Auto" })).Dispose();
        (await _admin.PutAsync("/app/api/admin/settings/server-language", new { language = "de" })).Dispose();

        await InviteAsync("lea@example.com");

        var mail = Assert.Single(_smtp.Mails);
        Assert.Equal("Ihre Einladung zu AgFieldHub", mail.Subject);
        Assert.Contains("Der Link funktioniert einmal", mail.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Mails_to_users_who_chose_no_language_are_in_the_language_of_the_server()
    {
        var user = await _factory.AddUserAsync();
        (await _admin.PutAsync("/app/api/account/preferences", new { language = "en", unitSystem = "Metric", colorScheme = "Auto" })).Dispose();
        (await _admin.PutAsync("/app/api/admin/settings/server-language", new { language = "de" })).Dispose();

        (await _admin.PostAsync($"/app/api/admin/users/{user.Id}/password-reset-link", null)).Dispose();

        Assert.Equal("Neues Passwort für AgFieldHub", Assert.Single(_smtp.Mails).Subject);
    }

    [Fact]
    public async Task A_reset_link_is_sent_in_the_users_language_and_works()
    {
        var user = await _factory.AddUserAsync();
        using (var browser = await _factory.CreateLoggedInClientAsync(user))
        {
            (await browser.PutAsync("/app/api/account/preferences", new { language = "de", unitSystem = "Metric", colorScheme = "Auto" })).Dispose();
        }

        using var response = await _admin.PostAsync($"/app/api/admin/users/{user.Id}/password-reset-link", null);
        var link = (await response.Content.ReadFromJsonAsync<LinkDto>(WebClient.Json, Cancellation))!;

        Assert.True(link.Sent);
        Assert.Null(link.Link);
        var mail = Assert.Single(_smtp.Mails);
        Assert.Equal([user.Email], mail.To);
        Assert.Equal("Neues Passwort für AgFieldHub", mail.Subject);
        var fragment = TokenIn(mail.Text, "reset-password#");
        var query = System.Web.HttpUtility.ParseQueryString(fragment);
        using var visitor = _factory.CreateWebClient();
        await visitor.OpenAsync();
        using var reset = await visitor.PostAsync("/app/api/password-reset", new
        {
            userId = Guid.Parse(query["user"]!),
            token = query["token"],
            password = "a new and uncommon password",
        });
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
    }

    [Fact]
    public async Task A_failed_mail_returns_the_link_with_the_mail_servers_reason()
    {
        _smtp.RefuseRecipients = "550 5.1.1 Mailbox unknown";

        var invitation = await InviteAsync("lea@example.com");

        Assert.False(invitation.Sent);
        Assert.NotNull(invitation.Link);
        Assert.Contains("Mailbox unknown", invitation.SendError, StringComparison.Ordinal);
    }

    private async Task<NewInvitationDto> InviteAsync(string email)
    {
        using var response = await _admin.PostAsync("/app/api/admin/invitations", new { email });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<NewInvitationDto>(WebClient.Json, Cancellation))!;
    }

    /// <summary>The part of the link in the mail that follows the marker, up to the end of its line.</summary>
    private static string TokenIn(string text, string marker)
    {
        var start = text.IndexOf(marker, StringComparison.Ordinal);
        Assert.True(start >= 0, text);
        return LineEnd().Split(text[(start + marker.Length)..])[0].Trim();
    }

    [GeneratedRegex(@"\r?\n")]
    private static partial Regex LineEnd();

    private sealed record InvitationDto(Guid Id, string Email, DateTimeOffset ExpiresAt, bool Expired);

    private sealed record NewInvitationDto(InvitationDto Invitation, string? Link, bool Sent, string? SendError);

    private sealed record LinkDto(string? Link, DateTimeOffset ExpiresAt, bool Sent, string? SendError);
}
