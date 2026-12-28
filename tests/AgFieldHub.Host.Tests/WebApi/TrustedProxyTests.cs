using System.Collections.Concurrent;
using System.Net;
using AgFieldHub.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AgFieldHub.Host.Tests.WebApi;

/// <summary>The client address behind a trusted reverse proxy, as used for slowing down failures (NFR-10).</summary>
public sealed class TrustedProxyTests
{
    private static readonly IPAddress Proxy = IPAddress.Parse("10.0.0.1");

    [Theory]
    [InlineData("10.0.0.1", "10.0.0.1")]
    [InlineData("10.0.0.0/8", "10.0.0.1")]
    [InlineData("10.0.0.0/8", "::ffff:10.0.0.1")]
    [InlineData("10.0.0.1", "10.0.0.1", "")]
    [Requirement("NFR-10")]
    public async Task Behind_a_trusted_proxy_failures_count_per_forwarded_address(string trusted, string connection, string item = ":0")
    {
        await using var factory = new AgFieldHubFactory
        {
            ConnectionAddress = IPAddress.Parse(connection),
            Settings = { ["AgFieldHub:TrustedProxies" + item] = trusted },
        };
        var user = await factory.AddUserAsync();

        // Four clients fail four times each: none has to wait before that, because each has its own count.
        for (var client = 1; client <= 4; client++)
        {
            for (var i = 0; i < 4; i++)
            {
                Assert.Equal(HttpStatusCode.Unauthorized, await LoginAsync(factory, user, $"192.0.2.{client}"));
            }
        }

        // Now each of them has to wait, but another client does not.
        Assert.Equal(HttpStatusCode.TooManyRequests, await LoginAsync(factory, user, "192.0.2.1"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await LoginAsync(factory, user, "192.0.2.4"));
        Assert.Equal(HttpStatusCode.Unauthorized, await LoginAsync(factory, user, "192.0.2.5"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("10.0.0.2")]
    [InlineData("10.0.1.0/24")]
    public async Task Without_a_trusted_proxy_the_forwarded_address_is_ignored(string? trustedProxy)
    {
        await using var factory = new AgFieldHubFactory
        {
            ConnectionAddress = Proxy,
            Settings = trustedProxy is null ? [] : new() { ["AgFieldHub:TrustedProxies:0"] = trustedProxy },
        };
        var user = await factory.AddUserAsync();

        // A client cannot escape the waiting time by claiming other addresses.
        for (var client = 1; client <= 4; client++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, await LoginAsync(factory, user, $"192.0.2.{client}"));
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, await LoginAsync(factory, user, "192.0.2.5"));
    }

    [Fact]
    public async Task Forwarded_requests_without_a_trusted_proxy_are_reported_once_in_the_log()
    {
        var log = new CapturingLoggerProvider();
        await using var factory = new AgFieldHubFactory
        {
            ConnectionAddress = Proxy,
            TestServices = services => services.AddSingleton<ILoggerProvider>(log),
        };
        var user = await factory.AddUserAsync();

        await LoginAsync(factory, user, "192.0.2.1");
        await LoginAsync(factory, user, "192.0.2.2");

        var warning = Assert.Single(log.Messages, message => message.Contains("X-Forwarded-For", StringComparison.Ordinal));
        Assert.Contains("AgFieldHub:TrustedProxies", warning, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Forwarded_requests_from_a_trusted_proxy_are_not_reported()
    {
        var log = new CapturingLoggerProvider();
        await using var factory = new AgFieldHubFactory
        {
            ConnectionAddress = Proxy,
            Settings = { ["AgFieldHub:TrustedProxies:0"] = "10.0.0.1" },
            TestServices = services => services.AddSingleton<ILoggerProvider>(log),
        };
        var user = await factory.AddUserAsync();

        await LoginAsync(factory, user, "192.0.2.1");

        Assert.DoesNotContain(log.Messages, message => message.Contains("X-Forwarded-For", StringComparison.Ordinal));
    }

    /// <summary>The proxy handles HTTPS, so the browser gets the cookies of HTTPS (<see cref="AgFieldHub.WebApi.SchemeCookies"/>).</summary>
    [Fact]
    public async Task Behind_a_trusted_proxy_with_HTTPS_the_cookies_are_those_of_HTTPS()
    {
        await using var factory = new AgFieldHubFactory
        {
            ConnectionAddress = Proxy,
            Settings = { ["AgFieldHub:TrustedProxies:0"] = "10.0.0.1" },
        };
        using var client = factory.CreateDefaultClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/app/api/session");
        request.Headers.Add("X-Forwarded-For", "192.0.2.1");
        request.Headers.Add("X-Forwarded-Proto", "https");

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.All(response.Headers.GetValues("Set-Cookie"), cookie => Assert.StartsWith("__Host-", cookie, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("not an address")]
    [InlineData("10.0.0.0/33")]
    public void An_invalid_proxy_address_stops_the_server_with_a_clear_message(string value)
    {
        var exception = Assert.Throws<SettingsException>(() => AgFieldHubApplication.Build(["--AgFieldHub:TrustedProxies:0", value]));

        Assert.Contains($"AgFieldHub:TrustedProxies contains \"{value}\"", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>A failed login of a client behind the proxy.</summary>
    private static async Task<HttpStatusCode> LoginAsync(AgFieldHubFactory factory, TestUser user, string clientAddress)
    {
        using var client = factory.CreateWebClient();
        client.ForwardedFor = clientAddress;
        using var response = await client.LoginAsync(user.Email, "wrong password, long enough");
        return response.StatusCode;
    }

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        private readonly ConcurrentQueue<string> _messages = new();

        public IReadOnlyList<string> Messages => [.. _messages];

        public ILogger CreateLogger(string categoryName) => new Logger(_messages);

        public void Dispose()
        {
        }

        private sealed class Logger(ConcurrentQueue<string> messages) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                if (IsEnabled(logLevel))
                {
                    messages.Enqueue(formatter(state, exception));
                }
            }
        }
    }
}
