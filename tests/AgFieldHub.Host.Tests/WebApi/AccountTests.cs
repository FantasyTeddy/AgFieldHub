using System.Net;
using AgFieldHub.Testing;

namespace AgFieldHub.Host.Tests.WebApi;

/// <summary>The settings of the logged-in user's account.</summary>
public sealed class AccountTests(AgFieldHubFactory factory) : IClassFixture<AgFieldHubFactory>
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    [Requirement("LANG-01")]
    [Requirement("UI-09")]
    public async Task A_user_chooses_language_and_unit_system()
    {
        var user = await factory.AddUserAsync();
        using var client = await factory.CreateLoggedInClientAsync(user);

        using var response = await client.PutAsync("/app/api/account/preferences", new { language = "de", unitSystem = "Imperial" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var account = (await client.OpenAsync()).Account!;
        Assert.Equal("de", account.Language);
        Assert.Equal("Imperial", account.UnitSystem);
    }

    [Theory]
    [InlineData("fr", "Metric")]
    [InlineData("", "Metric")]
    [InlineData("de", "Nautical")]
    public async Task Unknown_languages_and_unit_systems_are_rejected(string language, string unitSystem)
    {
        var user = await factory.AddUserAsync();
        using var client = await factory.CreateLoggedInClientAsync(user);

        using var response = await client.PutAsync("/app/api/account/preferences", new { language, unitSystem });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null((await client.OpenAsync()).Account!.Language);
    }

    [Fact]
    public async Task Account_settings_require_a_login()
    {
        using var client = factory.CreateWebClient();
        await client.OpenAsync();

        using var response = await client.PutAsync("/app/api/account/preferences", new { language = "de", unitSystem = "Metric" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task A_device_key_is_not_a_login()
    {
        var device = await factory.AddUserWithDeviceAsync();
        using var client = factory.CreateClient(device);

        using var response = await client.PutAsJsonAsync(
            "/app/api/account/preferences", new { language = "de", unitSystem = "Metric" }, Cancellation);

        // Without a session, the antiforgery check or the login check rejects the request; either way nothing changes.
        Assert.True(response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.BadRequest);
    }
}
