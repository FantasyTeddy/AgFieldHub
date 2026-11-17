using System.Net;
using AgFieldHub.Testing;

namespace AgFieldHub.Host.Tests.WebApi;

/// <summary>The client address behind a trusted reverse proxy, as used for slowing down failures (NFR-10).</summary>
public sealed class TrustedProxyTests
{
    private static readonly IPAddress Proxy = IPAddress.Parse("10.0.0.1");

    [Fact]
    [Requirement("NFR-10")]
    public async Task Behind_a_trusted_proxy_failures_count_per_forwarded_address()
    {
        await using var factory = new AgFieldHubFactory
        {
            ConnectionAddress = Proxy,
            Settings = { ["AgFieldHub:TrustedProxies:0"] = "10.0.0.1" },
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
    public async Task An_invalid_proxy_address_stops_the_server_with_a_clear_message()
    {
        await using var factory = new AgFieldHubFactory { Settings = { ["AgFieldHub:TrustedProxies:0"] = "not an address" } };

        var exception = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains("AgFieldHub:TrustedProxies", exception.ToString(), StringComparison.Ordinal);
    }

    /// <summary>A failed login of a client behind the proxy.</summary>
    private static async Task<HttpStatusCode> LoginAsync(AgFieldHubFactory factory, TestUser user, string clientAddress)
    {
        using var client = factory.CreateWebClient();
        client.ForwardedFor = clientAddress;
        using var response = await client.LoginAsync(user.Email, "wrong password, long enough");
        return response.StatusCode;
    }
}
