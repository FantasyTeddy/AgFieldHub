using System.Net;
using AgFieldHub.Core.Operations;
using AgFieldHub.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Host.Tests.WebApi;

/// <summary>The main language of the server (ACC-07): set at set-up (see <see cref="SetupTests"/>), or later as here.</summary>
[Requirement("ACC-07")]
public sealed class ServerLanguageTests : IAsyncLifetime
{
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

    [Theory]
    [InlineData("de-AT, en;q=0.5", "de")]
    [InlineData("en;q=0.5, de", "de")]
    [InlineData("fr, it", "en")]
    [InlineData(null, "en")]
    public async Task A_server_without_one_takes_the_language_of_the_first_admin_who_opens_the_admin_area(string? browser, string expected)
    {
        _admin.AcceptLanguage = browser;
        Assert.Equal(expected, await LanguageAsync());

        // From then on it is stored, whatever other browsers ask for.
        _admin.AcceptLanguage = expected == "de" ? "en" : "de";
        Assert.Equal(expected, await LanguageAsync());
    }

    [Fact]
    public async Task The_language_the_admin_chose_counts_more_than_the_browser()
    {
        (await _admin.PutAsync("/app/api/account/preferences", new { language = "de", unitSystem = "Metric", colorScheme = "Auto" })).Dispose();
        _admin.AcceptLanguage = "en";

        Assert.Equal("de", await LanguageAsync());
    }

    [Fact]
    public async Task The_first_admins_choice_counts_even_before_and_when_another_admin_comes_first()
    {
        (await _admin.PutAsync("/app/api/account/preferences", new { language = "de", unitSystem = "Metric", colorScheme = "Auto" })).Dispose();
        var second = await _factory.AddUserAsync();
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AccountAdministration>().SetAdminAsync(second.Id, true, Cancellation);
        }

        using var visitor = _factory.CreateWebClient();
        Assert.Equal("de", (await visitor.GetJsonAsync<SettingsDto>("/app/api/site-texts/LegalNotice")).ServerLanguage);

        using var browser = await _factory.CreateLoggedInClientAsync(second);
        (await browser.PutAsync("/app/api/account/preferences", new { language = "en", unitSystem = "Metric", colorScheme = "Auto" })).Dispose();
        browser.AcceptLanguage = "en";
        Assert.Equal("de", (await browser.GetJsonAsync<SettingsDto>("/app/api/admin/settings")).ServerLanguage);
    }

    [Fact]
    public async Task An_admin_changes_it_to_a_language_AgFieldHub_has()
    {
        using var changed = await _admin.PutAsync("/app/api/admin/settings/server-language", new { language = "de" });
        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
        Assert.Equal("de", await LanguageAsync());

        foreach (var wrong in new[] { "fr", "", null })
        {
            using var refused = await _admin.PutAsync("/app/api/admin/settings/server-language", new { language = wrong });
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        }

        Assert.Equal("de", await LanguageAsync());
        using var user = await _factory.CreateLoggedInClientAsync(await _factory.AddUserAsync());
        using var forbidden = await user.PutAsync("/app/api/admin/settings/server-language", new { language = "en" });
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    private async Task<string> LanguageAsync() => (await _admin.GetJsonAsync<SettingsDto>("/app/api/admin/settings")).ServerLanguage;

    private sealed record SettingsDto(string ServerLanguage);
}
