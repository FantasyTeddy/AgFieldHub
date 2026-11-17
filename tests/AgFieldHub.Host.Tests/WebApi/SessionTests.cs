using System.Net;
using AgFieldHub.Core.Operations;
using AgFieldHub.Storage;
using AgFieldHub.Testing;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Host.Tests.WebApi;

/// <summary>Login, logout and sessions of the web interface.</summary>
public sealed class SessionTests(AgFieldHubFactory factory) : IClassFixture<AgFieldHubFactory>
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    [Requirement("ACC-04")]
    public async Task Nobody_is_logged_in_at_first()
    {
        using var client = factory.CreateWebClient();

        var session = await client.OpenAsync();

        Assert.Null(session.Account);
    }

    [Fact]
    [Requirement("ACC-04")]
    public async Task A_user_logs_in_with_email_and_password()
    {
        var user = await factory.AddUserAsync();
        using var client = factory.CreateWebClient();

        using var response = await client.LoginAsync(user.Email, AgFieldHubFactory.Password);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var session = await response.Content.ReadFromJsonAsync<SessionInfoDto>(WebClient.Json, Cancellation);
        Assert.Equal(user.Email, session!.Account!.Email);
        Assert.Null(session.Account.Language);
        Assert.Equal("Metric", session.Account.UnitSystem);
        Assert.Equal(user.Id, (await client.OpenAsync()).Account!.Id);
    }

    [Theory]
    [Requirement("ACC-04")]
    [InlineData(true, "wrong password, long enough")]
    [InlineData(false, AgFieldHubFactory.Password)]
    public async Task A_wrong_email_or_password_is_rejected_with_the_same_answer(bool knownEmail, string password)
    {
        var user = await factory.AddUserAsync();
        using var client = factory.CreateWebClient();

        using var response = await client.LoginAsync(knownEmail ? user.Email : "nobody@example.com", password);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("InvalidLogin", (await response.Content.ReadFromJsonAsync<ApiErrorDto>(WebClient.Json, Cancellation))!.Code);
        Assert.Null((await client.OpenAsync()).Account);
    }

    [Fact]
    [Requirement("ACC-04")]
    public async Task Logging_out_ends_the_session_on_the_server()
    {
        var user = await factory.AddUserAsync();
        using var client = await factory.CreateLoggedInClientAsync(user);
        var sessionCookie = client.Cookies.GetCookies(new Uri("http://localhost/"))["AgFieldHub.Session"]!.Value;

        using var response = await client.DeleteAsync("/app/api/session");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Null((await client.OpenAsync()).Account);

        // A copy of the old cookie no longer works, because the session was removed on the server.
        using var copy = factory.CreateWebClient();
        copy.Cookies.Add(new Uri("http://localhost/"), new Cookie("AgFieldHub.Session", sessionCookie));
        Assert.Null((await copy.OpenAsync()).Account);
    }

    [Fact]
    [Requirement("ACC-04")]
    public async Task A_session_unused_for_30_days_requires_a_new_login()
    {
        await using var ownFactory = new AgFieldHubFactory();
        var user = await ownFactory.AddUserAsync();
        using var client = await ownFactory.CreateLoggedInClientAsync(user);

        ownFactory.Clock.Advance(TimeSpan.FromDays(30) + TimeSpan.FromMinutes(1));

        Assert.Null((await client.OpenAsync()).Account);
    }

    [Fact]
    [Requirement("ACC-04")]
    public async Task Each_use_extends_the_session_by_30_days()
    {
        await using var ownFactory = new AgFieldHubFactory();
        var user = await ownFactory.AddUserAsync();
        using var client = await ownFactory.CreateLoggedInClientAsync(user);

        // Used every 20 days, the session lasts longer than 30 days in total.
        for (var i = 0; i < 4; i++)
        {
            ownFactory.Clock.Advance(TimeSpan.FromDays(20));
            Assert.NotNull((await client.OpenAsync()).Account);
        }

        // The server also ends a session whose cookie a client keeps beyond its expiry.
        ownFactory.Clock.Advance(TimeSpan.FromDays(31));
        Assert.Null((await client.OpenAsync()).Account);
    }

    [Theory]
    [InlineData("POST")]
    [InlineData("DELETE")]
    public async Task Requests_that_change_data_need_the_antiforgery_token(string method)
    {
        var user = await factory.AddUserAsync();
        using var client = await factory.CreateLoggedInClientAsync(user);
        client.SendAntiforgeryToken = false;

        using var response = await client.SendAsync(
            new HttpMethod(method), "/app/api/session", method == "POST" ? new { email = user.Email, password = AgFieldHubFactory.Password } : null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Antiforgery", (await response.Content.ReadFromJsonAsync<ApiErrorDto>(WebClient.Json, Cancellation))!.Code);
        Assert.NotNull((await client.OpenAsync()).Account);
    }

    [Fact]
    public async Task The_token_of_another_user_is_rejected()
    {
        var first = await factory.AddUserAsync();
        var second = await factory.AddUserAsync();
        using var firstClient = await factory.CreateLoggedInClientAsync(first);
        using var secondClient = await factory.CreateLoggedInClientAsync(second);
        var firstToken = firstClient.Cookies.GetCookies(new Uri("http://localhost/"))["XSRF-TOKEN"]!.Value;

        secondClient.AntiforgeryTokenOverride = firstToken;
        using var response = await secondClient.DeleteAsync("/app/api/session");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.NotNull((await secondClient.OpenAsync()).Account);
    }

    [Fact]
    [Requirement("NFR-10")]
    public async Task After_repeated_failed_logins_an_address_must_wait_increasingly_long()
    {
        await using var ownFactory = new AgFieldHubFactory();
        var user = await ownFactory.AddUserAsync();
        using var client = ownFactory.CreateWebClient();
        await client.OpenAsync();

        // Three failures cost nothing; the fourth starts a waiting time of one second.
        for (var i = 0; i < 4; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, await LoginStatusAsync(client, user.Email, WrongPassword));
        }

        // Within the waiting time, even the right password is refused without being checked.
        using (var refused = await client.PostAsync("/app/api/session", new { email = user.Email, password = AgFieldHubFactory.Password }))
        {
            Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
            Assert.Equal("1", refused.Headers.GetValues("Retry-After").Single());
            var error = await refused.Content.ReadFromJsonAsync<ApiErrorDto>(WebClient.Json, Cancellation);
            Assert.Equal("TooManyAttempts", error!.Code);
            Assert.Equal(1, error.RetryAfterSeconds);
        }

        // The next failure doubles the waiting time.
        ownFactory.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(HttpStatusCode.Unauthorized, await LoginStatusAsync(client, user.Email, WrongPassword));
        ownFactory.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(HttpStatusCode.TooManyRequests, await LoginStatusAsync(client, user.Email, AgFieldHubFactory.Password));

        ownFactory.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(HttpStatusCode.OK, await LoginStatusAsync(client, user.Email, AgFieldHubFactory.Password));
    }

    [Fact]
    [Requirement("NFR-10")]
    public async Task Parallel_failed_logins_from_one_address_check_no_more_passwords()
    {
        await using var ownFactory = new AgFieldHubFactory();
        var user = await ownFactory.AddUserAsync();
        using var client = ownFactory.CreateWebClient();
        await client.OpenAsync();

        var statuses = await Task.WhenAll(Enumerable.Range(0, 30)
            .Select(_ => LoginStatusAsync(client, user.Email, WrongPassword)));

        // Only the free failures and the one that starts the waiting time are checked; all others are refused unchecked.
        Assert.InRange(statuses.Count(status => status == HttpStatusCode.Unauthorized), 1, FailureThrottle.FreeFailures + 1);
        Assert.All(
            statuses.Where(status => status != HttpStatusCode.Unauthorized),
            status => Assert.Equal(HttpStatusCode.TooManyRequests, status));
        Assert.InRange(await AccessFailedCountAsync(ownFactory, user.Id), 1, FailureThrottle.FreeFailures + 1);
    }

    [Fact]
    [Requirement("NFR-10")]
    public async Task An_account_is_locked_after_ten_failed_logins()
    {
        await using var ownFactory = new AgFieldHubFactory();
        var user = await ownFactory.AddUserAsync();
        using var client = ownFactory.CreateWebClient();
        await client.OpenAsync();

        // The attacker waits out each waiting time of the address.
        for (var i = 0; i < 10; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, await LoginStatusAsync(client, user.Email, WrongPassword));
            ownFactory.Clock.Advance(FailureThrottle.MaximumDelay);
        }

        Assert.Equal(HttpStatusCode.Unauthorized, await LoginStatusAsync(client, user.Email, AgFieldHubFactory.Password));

        ownFactory.Clock.Advance(TimeSpan.FromMinutes(6));
        Assert.Equal(HttpStatusCode.OK, await LoginStatusAsync(client, user.Email, AgFieldHubFactory.Password));
    }

    [Fact]
    [Requirement("NFR-10")]
    public async Task Invalid_API_keys_from_an_address_must_wait_but_valid_keys_never_do()
    {
        await using var ownFactory = new AgFieldHubFactory();
        var device = await ownFactory.AddUserWithDeviceAsync();
        using var invalid = ownFactory.CreateClient(device with { ApiKey = "AgFieldHub-00000000-0000-4000-8000-000000000000" });
        using var valid = ownFactory.CreateClient(device);

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 6; i++)
        {
            using var response = await invalid.GetAsync("/api/fields", Cancellation);
            statuses.Add(response.StatusCode);
        }

        Assert.Equal(
            [
                HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized,
                HttpStatusCode.TooManyRequests, HttpStatusCode.TooManyRequests,
            ],
            statuses);

        // A valid key from the same address, during the waiting time.
        using var accepted = await valid.GetAsync("/api/fields", Cancellation);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
    }

    private const string WrongPassword = "wrong password, long enough";

    private static async Task<HttpStatusCode> LoginStatusAsync(WebClient client, string email, string password)
    {
        using var response = await client.PostAsync("/app/api/session", new { email, password });
        return response.StatusCode;
    }

    private static async Task<int> AccessFailedCountAsync(AgFieldHubFactory factory, Guid userId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AgFieldHubUser>>();
        return (await users.FindByIdAsync(userId.ToString()))!.AccessFailedCount;
    }

    [Fact]
    public async Task Device_keys_give_no_access_to_the_web_interface()
    {
        var device = await factory.AddUserWithDeviceAsync();
        using var client = factory.CreateClient(device);

        var session = await client.GetFromJsonAsync<SessionInfoDto>("/app/api/session", WebClient.Json, Cancellation);

        Assert.Null(session!.Account);
    }
}
