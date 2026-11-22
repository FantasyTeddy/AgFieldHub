using System.Net;
using AgFieldHub.Core.Operations;
using AgFieldHub.Testing;
using Microsoft.Extensions.Configuration;

namespace AgFieldHub.Host.Tests.WebApi;

/// <summary>The first start: creating the admin account, with the set-up code from another computer (ACC-01).</summary>
[Requirement("ACC-01")]
public sealed class SetupTests
{
    private const string Password = "a long and uncommon admin password";

    private static readonly IPAddress Loopback = IPAddress.Loopback;

    private static readonly IPAddress OtherComputer = IPAddress.Parse("192.0.2.20");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task From_the_server_itself_the_admin_account_is_created_without_a_code()
    {
        await using var server = new AgFieldHubFactory { ConnectionAddress = Loopback };
        using var browser = server.CreateWebClient();

        var before = await browser.OpenAsync();
        Assert.True(before.SetupRequired);
        Assert.False(before.SetupCodeRequired);
        Assert.Null(before.Account);

        using var response = await browser.PostAsync("/app/api/setup", new { email = "admin@example.com", password = Password });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var after = await browser.OpenAsync();
        Assert.False(after.SetupRequired);
        Assert.Equal("admin@example.com", after.Account!.Email);
        Assert.True(after.Account.IsAdmin);
        Assert.False(File.Exists(CodeFile(server)));
    }

    [Theory]
    [InlineData("exact")]
    [InlineData("lower case without dashes")]
    public async Task From_another_computer_the_code_from_the_data_folder_is_needed(string spelling)
    {
        await using var server = new AgFieldHubFactory { ConnectionAddress = OtherComputer };
        using var browser = server.CreateWebClient();
        Assert.True((await browser.OpenAsync()).SetupCodeRequired);
        var code = (await File.ReadAllTextAsync(CodeFile(server), Cancellation)).Trim();
        Assert.Matches("^[A-Z2-9]{4}-[A-Z2-9]{4}-[A-Z2-9]{4}-[A-Z2-9]{4}$", code);

        using (var without = await browser.PostAsync("/app/api/setup", new { email = "admin@example.com", password = Password }))
        {
            await AssertProblemAsync(without, HttpStatusCode.BadRequest, "WrongSetupCode");
        }

        var entered = spelling == "exact" ? code : code.Replace("-", "", StringComparison.Ordinal).ToLowerInvariant();
        browser.Host = "hub.example.ch";
        using var with = await browser.PostAsync("/app/api/setup", new { email = "admin@example.com", password = Password, code = entered });
        Assert.Equal(HttpStatusCode.OK, with.StatusCode);
        Assert.True((await browser.OpenAsync()).Account!.IsAdmin);

        // The address the admin set up with is the server address for links in mails (ACC-05).
        browser.Host = "another.name";
        Assert.Equal("http://hub.example.ch", (await browser.GetJsonAsync<ServerAddressDto>("/app/api/admin/settings")).ServerAddress);
    }

    private sealed record ServerAddressDto(string? ServerAddress);

    [Fact]
    public async Task Behind_a_reverse_proxy_on_the_server_the_code_is_needed()
    {
        // Untrusted proxy: the header stays. Trusted proxy: the client address replaces the proxy's.
        await using var untrusted = new AgFieldHubFactory { ConnectionAddress = Loopback };
        await using var trusted = new AgFieldHubFactory
        {
            ConnectionAddress = Loopback,
            Settings = { ["AgFieldHub:TrustedProxies:0"] = "127.0.0.1" },
        };

        foreach (var server in new[] { untrusted, trusted })
        {
            using var browser = server.CreateWebClient();
            browser.ForwardedFor = "203.0.113.5";
            Assert.True((await browser.OpenAsync()).SetupCodeRequired);
            using var response = await browser.PostAsync("/app/api/setup", new { email = "admin@example.com", password = Password });
            await AssertProblemAsync(response, HttpStatusCode.BadRequest, "WrongSetupCode");
        }
    }

    [Fact]
    public async Task A_client_claiming_to_be_the_server_through_a_trusted_proxy_still_needs_the_code()
    {
        // A proxy that passes the header on as the client sent it: the client address becomes the loopback address.
        await using var server = new AgFieldHubFactory
        {
            ConnectionAddress = Loopback,
            Settings = { ["AgFieldHub:TrustedProxies:0"] = "127.0.0.1" },
        };
        using var browser = server.CreateWebClient();
        browser.ForwardedFor = "127.0.0.1";

        Assert.True((await browser.OpenAsync()).SetupCodeRequired);
        using var response = await browser.PostAsync("/app/api/setup", new { email = "admin@example.com", password = Password });
        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "WrongSetupCode");
    }

    [Fact]
    public async Task Wrong_codes_are_slowed_down()
    {
        await using var server = new AgFieldHubFactory { ConnectionAddress = OtherComputer };
        using var browser = server.CreateWebClient();
        await browser.OpenAsync();

        // The free failures, and one more after which the address has to wait.
        for (var i = 0; i <= FailureThrottle.FreeFailures; i++)
        {
            using var wrong = await browser.PostAsync("/app/api/setup", new { email = "admin@example.com", password = Password, code = "AAAA-AAAA-AAAA-AAAA" });
            await AssertProblemAsync(wrong, HttpStatusCode.BadRequest, "WrongSetupCode");
        }

        using var slowed = await browser.PostAsync("/app/api/setup", new { email = "admin@example.com", password = Password, code = "AAAA-AAAA-AAAA-AAAA" });
        await AssertProblemAsync(slowed, HttpStatusCode.TooManyRequests, "TooManyAttempts");
    }

    [Fact]
    public async Task Once_set_up_no_second_admin_can_be_created_this_way()
    {
        await using var server = new AgFieldHubFactory { ConnectionAddress = Loopback };
        using var first = server.CreateWebClient();
        await first.OpenAsync();
        (await first.PostAsync("/app/api/setup", new { email = "admin@example.com", password = Password })).Dispose();

        using var second = server.CreateWebClient();
        await second.OpenAsync();
        using var response = await second.PostAsync("/app/api/setup", new { email = "other@example.com", password = Password });

        await AssertProblemAsync(response, HttpStatusCode.Conflict, "AlreadySetUp");
        using var login = await second.LoginAsync("other@example.com", Password);
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
    }

    [Theory]
    [InlineData("admin@example.com", "too short", "PasswordTooShort")]
    [InlineData("not an address", Password, "InvalidEmail")]
    public async Task The_password_rules_apply_and_the_server_stays_unset_after_a_refusal(string email, string password, string code)
    {
        await using var server = new AgFieldHubFactory { ConnectionAddress = Loopback };
        using var browser = server.CreateWebClient();
        await browser.OpenAsync();

        using var response = await browser.PostAsync("/app/api/setup", new { email, password });

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, code);
        Assert.True((await browser.OpenAsync()).SetupRequired);
    }

    [Fact]
    public async Task The_code_stays_the_same_when_the_server_restarts()
    {
        var folder = Path.Combine(Path.GetTempPath(), "agfieldhub-tests", Guid.NewGuid().ToString("N"));
        // The first server is stopped without deleting its data folder.
        var server = new AgFieldHubFactory { DataFolderPath = folder };
        _ = server.Services;
        var first = await File.ReadAllTextAsync(CodeFile(server), Cancellation);
        await server.DisposeServerAsync();

        await using (var again = new AgFieldHubFactory { DataFolderPath = folder })
        {
            _ = again.Services;
            Assert.Equal(first, await File.ReadAllTextAsync(CodeFile(again), Cancellation));
        }
    }

    [Fact]
    public async Task The_admin_account_can_come_from_the_configuration()
    {
        await using var server = new AgFieldHubFactory
        {
            Settings = { ["AgFieldHub:Admin:Email"] = "admin@example.com", ["AgFieldHub:Admin:Password"] = Password },
        };
        using var browser = server.CreateWebClient();

        Assert.False((await browser.OpenAsync()).SetupRequired);
        using var login = await browser.LoginAsync("admin@example.com", Password);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.True((await browser.OpenAsync()).Account!.IsAdmin);
        Assert.False(File.Exists(CodeFile(server)));
    }

    [Theory]
    [InlineData("admin@example.com", null, "both the email address")]
    [InlineData("admin@example.com", "short", "at least 12 characters")]
    [InlineData("not an address", Password, "email address is not valid")]
    public async Task A_wrong_admin_in_the_configuration_stops_the_start_with_a_reason(string email, string? password, string reason)
    {
        // The step of the start that reads the configuration, on a server that is not set up. The test host reports a failed
        // start in its own way; the message is checked with the program itself.
        await using var server = new AgFieldHubFactory();
        var settings = new Dictionary<string, string?> { [FirstStart.AdminEmailKey] = email, [FirstStart.AdminPasswordKey] = password };
        var firstStart = new FirstStart(
            server.Services,
            new ConfigurationBuilder().AddInMemoryCollection(settings).Build(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<FirstStart>.Instance);

        var exception = await Assert.ThrowsAsync<AgFieldHub.Storage.StorageStartException>(() => firstStart.StartAsync(Cancellation));

        Assert.Contains(reason, exception.Message, StringComparison.Ordinal);
    }

    private static string CodeFile(AgFieldHubFactory server) => Path.Combine(server.DataFolderPath, "setup-code.txt");

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(code, (await response.Content.ReadFromJsonAsync<ApiErrorDto>(WebClient.Json, Cancellation))!.Code);
    }
}
