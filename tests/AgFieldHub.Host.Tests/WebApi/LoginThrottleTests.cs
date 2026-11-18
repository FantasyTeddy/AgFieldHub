using System.Net;
using AgFieldHub.Core.Operations;
using AgFieldHub.Testing;

namespace AgFieldHub.Host.Tests.WebApi;

/// <summary>Failed logins counted per address and account, and per address (NFR-10).</summary>
[Requirement("NFR-10")]
public sealed class LoginThrottleTests
{
    private const string WrongPassword = "wrong password, long enough";

    [Fact]
    public async Task An_attacker_does_not_keep_others_out_who_share_the_address()
    {
        await using var factory = new AgFieldHubFactory();
        var victim = await factory.AddUserAsync();
        var colleague = await factory.AddUserAsync();
        using var attacker = factory.CreateWebClient();
        using var other = factory.CreateWebClient();
        await attacker.OpenAsync();
        await other.OpenAsync();

        // The attacker keeps trying one account, waiting out each waiting time.
        for (var i = 0; i < 20; i++)
        {
            await LoginAsync(attacker, victim.Email, WrongPassword);
            factory.Clock.Advance(FailureThrottle.MaximumDelay);
        }

        // Right after a failure, the attacker must wait.
        Assert.Equal(HttpStatusCode.Unauthorized, await LoginAsync(attacker, victim.Email, WrongPassword));
        Assert.Equal(HttpStatusCode.TooManyRequests, await LoginAsync(attacker, victim.Email, WrongPassword));

        // Someone else at the same address logs in to their own account.
        Assert.Equal(HttpStatusCode.OK, await LoginAsync(other, colleague.Email, AgFieldHubFactory.Password));
    }

    [Fact]
    public async Task A_successful_login_clears_the_count_of_the_account()
    {
        await using var factory = new AgFieldHubFactory();
        var user = await factory.AddUserAsync();
        using var client = factory.CreateWebClient();
        await client.OpenAsync();

        for (var round = 0; round < 3; round++)
        {
            for (var i = 0; i < FailureThrottle.FreeFailures; i++)
            {
                Assert.Equal(HttpStatusCode.Unauthorized, await LoginAsync(client, user.Email, WrongPassword));
            }

            Assert.Equal(HttpStatusCode.OK, await LoginAsync(client, user.Email, AgFieldHubFactory.Password));
            await client.DeleteAsync("/app/api/session");
        }
    }

    [Fact]
    public async Task Trying_many_accounts_from_one_address_must_wait_too()
    {
        await using var factory = new AgFieldHubFactory();
        var user = await factory.AddUserAsync();
        using var client = factory.CreateWebClient();
        await client.OpenAsync();

        // One guess each for many accounts.
        for (var i = 0; i < LoginThrottle.AddressFreeFailures + 1; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, await LoginAsync(client, $"user{i}@example.com", WrongPassword));
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, await LoginAsync(client, "another@example.com", WrongPassword));
        Assert.Equal(HttpStatusCode.TooManyRequests, await LoginAsync(client, user.Email, AgFieldHubFactory.Password));
    }

    [Fact]
    public async Task Parallel_guesses_for_many_accounts_from_one_address_stay_within_its_budget()
    {
        await using var factory = new AgFieldHubFactory();
        using var client = factory.CreateWebClient();
        await client.OpenAsync();

        var statuses = await Task.WhenAll(Enumerable.Range(0, 3 * LoginThrottle.AddressFreeFailures)
            .Select(i => LoginAsync(client, $"user{i}@example.com", WrongPassword)));

        // Only the free failures of the address, plus the few attempts running at the same time, are checked.
        Assert.InRange(
            statuses.Count(status => status == HttpStatusCode.Unauthorized),
            1,
            LoginThrottle.AddressFreeFailures + LoginThrottle.ParallelAttemptsPerAddress);
        Assert.All(
            statuses.Where(status => status != HttpStatusCode.Unauthorized),
            status => Assert.Equal(HttpStatusCode.TooManyRequests, status));
    }

    private static async Task<HttpStatusCode> LoginAsync(WebClient client, string email, string password)
    {
        using var response = await client.PostAsync("/app/api/session", new { email, password });
        return response.StatusCode;
    }
}
