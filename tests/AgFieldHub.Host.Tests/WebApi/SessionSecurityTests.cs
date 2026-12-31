using System.Net;
using AgFieldHub.Storage;
using AgFieldHub.Testing;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Host.Tests.WebApi;

/// <summary>Sessions, cookies and antiforgery protection beyond the basic login.</summary>
public sealed class SessionSecurityTests(AgFieldHubFactory factory) : IClassFixture<AgFieldHubFactory>
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    [Requirement("ACC-04")]
    public async Task Unknown_and_existing_accounts_cost_the_same_password_check()
    {
        var hasher = new CountingPasswordHasher();
        await using var ownFactory = new AgFieldHubFactory
        {
            TestServices = services => services.AddSingleton<IPasswordHasher<AgFieldHubUser>>(hasher),
        };
        var user = await ownFactory.AddUserAsync();
        using var client = ownFactory.CreateWebClient();
        await client.OpenAsync();

        hasher.Verifications = 0;
        (await client.PostAsync("/app/api/session", new { email = user.Email, password = "wrong password, long enough" })).Dispose();
        var existing = hasher.Verifications;

        hasher.Verifications = 0;
        (await client.PostAsync("/app/api/session", new { email = "nobody@example.com", password = "wrong password, long enough" })).Dispose();

        Assert.Equal(1, existing);
        Assert.Equal(existing, hasher.Verifications);
    }

    [Fact]
    [Requirement("ACC-04")]
    public async Task Expired_sessions_are_deleted()
    {
        await using var ownFactory = new AgFieldHubFactory();
        var user = await ownFactory.AddUserAsync();
        using var client = await ownFactory.CreateLoggedInClientAsync(user);
        using (await ownFactory.CreateLoggedInClientAsync(user))
        {
            Assert.Equal(2, await SessionCountAsync(ownFactory, user.Id));
        }

        ownFactory.Clock.Advance(TimeSpan.FromDays(31));

        // Using an expired session deletes it; the next login deletes all other expired ones.
        Assert.Null((await client.OpenAsync()).Account);
        Assert.Equal(1, await SessionCountAsync(ownFactory, user.Id));
        using (await ownFactory.CreateLoggedInClientAsync(user))
        {
            Assert.Equal(1, await SessionCountAsync(ownFactory, user.Id));
        }
    }

    [Fact]
    public async Task Cookies_are_secure_on_HTTPS()
    {
        using var client = factory.CreateDefaultClient(new Uri("https://localhost/"));

        using var response = await client.GetAsync("/app/api/session", Cancellation);

        var cookies = response.Headers.GetValues("Set-Cookie").ToList();
        Assert.Equal(2, cookies.Count);
        Assert.All(cookies, cookie => Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// A browser neither sends a secure cookie over HTTP nor lets an HTTP page replace it. With the same names, nobody could
    /// log in any more after going back from HTTPS to HTTP at the same address.
    /// </summary>
    [Fact]
    public async Task HTTP_and_HTTPS_use_cookies_of_different_names()
    {
        var user = await factory.AddUserAsync();
        using var https = new WebClient(factory, https: true);
        using var http = new WebClient(factory);

        (await https.LoginAsync(user.Email, AgFieldHubFactory.Password)).Dispose();
        (await http.LoginAsync(user.Email, AgFieldHubFactory.Password)).Dispose();

        var secure = https.Cookies.GetAllCookies().ToList();
        var plain = http.Cookies.GetAllCookies().ToList();
        Assert.Equal(3, secure.Count);
        Assert.Equal(3, plain.Count);
        Assert.All(secure, cookie => Assert.True(cookie.Secure && cookie.Name.StartsWith("__Host-", StringComparison.Ordinal)));
        Assert.Empty(secure.Select(cookie => cookie.Name).Intersect(plain.Select(cookie => cookie.Name)));
    }

    [Fact]
    [Requirement("ACC-04")]
    public async Task Login_and_logout_work_over_HTTPS()
    {
        var user = await factory.AddUserAsync();
        using var client = new WebClient(factory, https: true);

        using var login = await client.LoginAsync(user.Email, AgFieldHubFactory.Password);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.Equal(user.Email, (await client.OpenAsync()).Account?.Email);

        using var logout = await client.DeleteAsync("/app/api/session");
        Assert.True(logout.IsSuccessStatusCode);
        Assert.Null((await client.OpenAsync()).Account);
        Assert.DoesNotContain(client.Cookies.GetAllCookies(), cookie => cookie.Name.Contains("Session", StringComparison.Ordinal));
    }

    /// <summary>Anyone in the network can set a plain cookie through an HTTP page, so it does not count over HTTPS.</summary>
    [Fact]
    public async Task A_session_cookie_of_HTTP_does_not_count_over_HTTPS()
    {
        var user = await factory.AddUserAsync();
        using var http = await factory.CreateLoggedInClientAsync(user);
        var session = http.Cookies.GetAllCookies().Single(cookie => cookie.Name == "AgFieldHub.Session");
        using var https = new WebClient(factory, https: true);
        https.Cookies.Add(new Uri("https://localhost/"), new Cookie(session.Name, session.Value));

        Assert.NotNull((await http.OpenAsync()).Account);
        Assert.Null((await https.OpenAsync()).Account);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/fields")]
    [InlineData("/app/api/session")]
    public async Task Responses_carry_the_security_headers(string path)
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(path, Cancellation);

        var policy = response.Headers.GetValues("Content-Security-Policy").Single();
        Assert.Contains("script-src 'self'", policy, StringComparison.Ordinal);
        Assert.Contains("frame-ancestors 'none'", policy, StringComparison.Ordinal);
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("strict-origin-when-cross-origin", response.Headers.GetValues("Referrer-Policy").Single());
    }

    /// <summary>Every web API request that changes data, found from the server's endpoints, refuses a missing token.</summary>
    [Fact]
    public async Task Every_request_that_changes_data_needs_the_antiforgery_token()
    {
        // An admin, so that the endpoints of the admin area are reached too: authorisation comes before the token check.
        var user = await factory.AddUserAsync();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AgFieldHub.Core.Operations.AccountAdministration>()
                .SetAdminAsync(user.Id, true, Cancellation);
        }

        using var client = await factory.CreateLoggedInClientAsync(user);
        client.SendAntiforgeryToken = false;
        var unsafeEndpoints = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText?.StartsWith("/app/api/", StringComparison.Ordinal) == true)
            .SelectMany(endpoint => (endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [])
                .Where(method => method is not ("GET" or "HEAD" or "OPTIONS"))
                .Select(method => (Method: method, Path: Path(endpoint), Endpoint: endpoint)))
            .ToList();

        Assert.True(unsafeEndpoints.Count >= 7, $"Only {unsafeEndpoints.Count} endpoints found.");
        foreach (var (method, path, endpoint) in unsafeEndpoints)
        {
            using var response = await client.SendAsync(new HttpMethod(method), path, WebClient.BodyFor(endpoint, new { }));
            Assert.True(response.StatusCode == HttpStatusCode.BadRequest, $"{method} {path}: {response.StatusCode}");
            var error = await response.Content.ReadFromJsonAsync<ApiErrorDto>(WebClient.Json, Cancellation);
            Assert.True(error?.Code == "Antiforgery", $"{method} {path}: {error?.Code}");
        }
    }

    /// <summary>
    /// A path for the endpoint, with a valid value for each parameter, so that the request reaches the antiforgery check:
    /// a new id for ids, and a known value for other parameters. A new kind of parameter fails the test until it is added here.
    /// </summary>
    private static string Path(RouteEndpoint endpoint) =>
        "/" + string.Join("/", endpoint.RoutePattern.PathSegments.Select(segment => string.Concat(segment.Parts.Select(part => part switch
        {
            Microsoft.AspNetCore.Routing.Patterns.RoutePatternLiteralPart literal => literal.Content,
            Microsoft.AspNetCore.Routing.Patterns.RoutePatternParameterPart { Name: "kind" } => "Notice",
            Microsoft.AspNetCore.Routing.Patterns.RoutePatternParameterPart { Name: "textKind" } => "Welcome",
            Microsoft.AspNetCore.Routing.Patterns.RoutePatternParameterPart parameter
                when parameter.ParameterPolicies.Any(policy => policy.Content == "guid") => Guid.NewGuid().ToString(),
            var other => throw new InvalidOperationException($"No sample value for {other} in {endpoint.RoutePattern.RawText}."),
        }))));

    private static async Task<int> SessionCountAsync(AgFieldHubFactory factory, Guid userId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>().Sessions.CountAsync(s => s.UserId == userId, Cancellation);
    }

    private sealed class CountingPasswordHasher : IPasswordHasher<AgFieldHubUser>
    {
        private readonly PasswordHasher<AgFieldHubUser> _inner = new();

        public int Verifications { get; set; }

        public string HashPassword(AgFieldHubUser user, string password) => _inner.HashPassword(user, password);

        public PasswordVerificationResult VerifyHashedPassword(AgFieldHubUser user, string hashedPassword, string providedPassword)
        {
            Verifications++;
            return _inner.VerifyHashedPassword(user, hashedPassword, providedPassword);
        }
    }
}
