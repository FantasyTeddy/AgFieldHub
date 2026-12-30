using System.Net;
using System.Text;
using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;
using AgFieldHub.Storage;
using AgFieldHub.Testing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Host.Tests.WebApi;

/// <summary>
/// Someone logs in with a browser in which another user is still logged in, for example on a shared farm computer. The new
/// session must belong to the new user: otherwise it would outlive a changed password or a disabled account (ADR-0018).
/// </summary>
[Requirement("ACC-04")]
public sealed class SharedBrowserTests
{
    private const string NewEmail = "next@example.com";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("login")]
    [InlineData("set-up")]
    [InlineData("invitation")]
    [InlineData("sign-up")]
    [InlineData("confirmed sign-up")]
    [InlineData("password reset")]
    [InlineData("new address")]
    public async Task A_login_over_another_users_session_ends_it_and_starts_one_of_its_own(string way)
    {
        await using var factory = new AgFieldHubFactory();
        var before = await factory.AddUserAsync();
        using var browser = await factory.CreateLoggedInClientAsync(before);
        var (path, body, email) = await RequestAsync(factory, way);

        using (var response = await browser.PostAsync(path, body))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        Assert.Equal(email, (await browser.OpenAsync()).Account!.Email);
        await using var scope = factory.Services.CreateAsyncScope();
        var user = (await scope.ServiceProvider.GetRequiredService<IAccountStore>().FindByEmailAsync(email, Cancellation))!.Value.Account;
        var session = Assert.Single(await scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>().Sessions.ToListAsync(Cancellation));
        Assert.Equal(user.Id, session.UserId);

        // As after a new password or when an admin disables the account.
        await scope.ServiceProvider.GetRequiredService<ISessionStore>().RemoveAllOfUserAsync(user.Id, except: null, Cancellation);
        Assert.Null((await browser.OpenAsync()).Account);
    }

    /// <summary>All sessions of the account end, this browser's too; it continues with a new one.</summary>
    [Fact]
    [Requirement("ACC-05")]
    public async Task A_user_who_is_logged_in_stays_so_after_setting_a_new_password_with_a_link()
    {
        await using var factory = new AgFieldHubFactory();
        var user = await factory.AddUserAsync();
        using var browser = await factory.CreateLoggedInClientAsync(user);
        await using var scope = factory.Services.CreateAsyncScope();
        var token = await scope.ServiceProvider.GetRequiredService<IAccountStore>().CreatePasswordResetTokenAsync(user.Id, Cancellation);

        using (var response = await browser.PostAsync(
            "/app/api/password-reset", new { userId = user.Id, token = Encode(token!), password = "a new and uncommon password" }))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        Assert.Equal(user.Email, (await browser.OpenAsync()).Account?.Email);
    }

    /// <summary>Prepares the way to log in, and returns its request and the address of the user it logs in.</summary>
    private static async Task<(string Path, object Body, string Email)> RequestAsync(AgFieldHubFactory factory, string way)
    {
        const string password = AgFieldHubFactory.Password;
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var accounts = services.GetRequiredService<IAccountStore>();
        switch (way)
        {
            case "login":
                var user = await factory.AddUserAsync();
                return ("/app/api/session", new { email = user.Email, password }, user.Email);
            case "set-up":
                var code = (await File.ReadAllTextAsync(Path.Combine(factory.DataFolderPath, "setup-code.txt"), Cancellation)).Trim();
                return ("/app/api/setup", new { name = "Ann Newcomer", email = NewEmail, password, code }, NewEmail);
            case "invitation":
                var admin = await factory.AddUserAsync();
                var invitation = await services.GetRequiredService<Invitations>().InviteAsync(NewEmail, admin.Id, Cancellation);
                return ("/app/api/invitation/accept", new { name = "Ann Newcomer", token = invitation.Token, password }, NewEmail);
            case "sign-up":
                var settings = services.GetRequiredService<ISettingsStore>();
                var current = await settings.GetAsync(Cancellation);
                current.RegistrationOpen = true;
                await settings.SaveAsync(current, Cancellation);
                return ("/app/api/registration", new { name = "Ann Newcomer", email = NewEmail, password }, NewEmail);
            case "confirmed sign-up":
                var signedUp = (await accounts.CreateAsync(NewEmail, password, "Ann Newcomer", isAdmin: false, Cancellation, confirmationPending: true)).Account!;
                var confirmation = await accounts.CreateConfirmationTokenAsync(signedUp.Id, Cancellation);
                return ("/app/api/registration/confirm", new { userId = signedUp.Id, token = Encode(confirmation!), password }, NewEmail);
            case "password reset":
                var forgetful = await factory.AddUserAsync();
                var reset = await accounts.CreatePasswordResetTokenAsync(forgetful.Id, Cancellation);
                return ("/app/api/password-reset", new { userId = forgetful.Id, token = Encode(reset!), password }, forgetful.Email);
            default:
                var moving = await factory.AddUserAsync();
                var (_, change) = await accounts.CreateEmailChangeTokenAsync(moving.Id, password, NewEmail, Cancellation);
                return ("/app/api/email-change/confirm", new { userId = moving.Id, email = NewEmail, token = Encode(change!), password }, NewEmail);
        }
    }

    private static string Encode(string token) => WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
}
