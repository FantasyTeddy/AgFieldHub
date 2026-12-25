using System.Net;
using AgFieldHub.Core.Operations;
using AgFieldHub.Storage;
using AgFieldHub.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Host.Tests.WebApi;

/// <summary>The operator's privacy policy, legal notice and welcome text (ACC-10).</summary>
[Requirement("ACC-10")]
public sealed class SiteTextTests : IAsyncLifetime
{
    private readonly AgFieldHubFactory _factory = new();
    private WebClient _admin = null!;
    private WebClient _visitor = null!;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        var admin = await _factory.AddUserAsync();
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AccountAdministration>().SetAdminAsync(admin.Id, true, Cancellation);
        }

        _admin = await _factory.CreateLoggedInClientAsync(admin);
        _visitor = _factory.CreateWebClient();
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        _visitor.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task Nothing_is_filled_in_by_default()
    {
        {
            var overview = await OverviewAsync();
            Assert.Equal((false, false), (overview.PrivacyPolicy, overview.LegalNotice));
            Assert.Equal(Text(null, null), overview.Welcome.Texts);
        }
        Assert.Equal(Text(null, null), (await ReadAsync("PrivacyPolicy")).Texts);
    }

    [Theory]
    [InlineData("PrivacyPolicy", true, false)]
    [InlineData("LegalNotice", false, true)]
    public async Task A_filled_in_page_is_readable_without_login(string kind, bool privacyPolicy, bool legalNotice)
    {
        await SaveAsync(kind, "# Who we are", null);

        var overview = await OverviewAsync();
        Assert.Equal((privacyPolicy, legalNotice), (overview.PrivacyPolicy, overview.LegalNotice));
        Assert.Equal(Text("# Who we are", null), (await ReadAsync(kind)).Texts);
    }

    [Fact]
    public async Task The_welcome_text_comes_with_the_overview()
    {
        await SaveAsync("Welcome", "Hello", "Hallo");

        {
            var overview = await OverviewAsync();
            Assert.Equal((false, false), (overview.PrivacyPolicy, overview.LegalNotice));
            Assert.Equal(Text("Hello", "Hallo"), overview.Welcome.Texts);
        }
    }

    [Fact]
    public async Task Saving_replaces_one_text_and_an_empty_one_removes_it()
    {
        await SaveAsync("LegalNotice", "Notice", "Impressum");
        await SaveAsync("PrivacyPolicy", "Privacy", null);

        await SaveAsync("LegalNotice", " \r\n ", "Impressum\r\nneu");

        Assert.Equal(Text(null, "Impressum\nneu"), (await ReadAsync("LegalNotice")).Texts);
        Assert.Equal(Text("Privacy", null), (await ReadAsync("PrivacyPolicy")).Texts);

        await SaveAsync("LegalNotice", null, "");

        Assert.False((await OverviewAsync()).LegalNotice);
        await using var scope = _factory.Services.CreateAsyncScope();
        Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>().SiteTexts.CountAsync(Cancellation));
    }

    [Theory]
    [InlineData("Welcome", SiteTexts.MaximumWelcomeLength)]
    [InlineData("PrivacyPolicy", SiteTexts.MaximumPageLength)]
    public async Task A_text_that_is_too_long_is_refused_and_nothing_is_saved(string kind, int maximum)
    {
        await SaveAsync(kind, new string('a', maximum), null);

        using var response = await _admin.PatchAsync($"/app/api/admin/site-texts/{kind}", new { texts = new { en = "new", de = new string('a', maximum + 1) } });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("TextTooLong", (await response.Content.ReadFromJsonAsync<ApiErrorDto>(WebClient.Json, Cancellation))!.Code);
        Assert.Equal(Text(new string('a', maximum), null), (await ReadAsync(kind)).Texts);
    }

    [Theory]
    [InlineData("""{"texts":{"en":"new","xx":"new"}}""")]
    [InlineData("""{"texts":null}""")]
    [InlineData("{}")]
    public async Task A_language_AgFieldHub_does_not_have_and_missing_texts_are_refused(string body)
    {
        await SaveAsync("LegalNotice", "Notice", null);

        using var response = await _admin.PatchAsync("/app/api/admin/site-texts/LegalNotice", System.Text.Json.JsonElement.Parse(body));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(Text("Notice", null), (await ReadAsync("LegalNotice")).Texts);
    }

    [Fact]
    public async Task A_language_that_is_left_out_stays_as_it_is()
    {
        await SaveAsync("LegalNotice", "Notice", "Impressum");

        using var response = await _admin.PatchAsync("/app/api/admin/site-texts/LegalNotice", new { texts = new { en = "New" } });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(Text("New", "Impressum"), (await ReadAsync("LegalNotice")).Texts);
    }

    [Fact]
    public async Task Texts_come_with_the_language_of_the_server()
    {
        (await _admin.PutAsync("/app/api/admin/settings/server-language", new { language = "de" })).Dispose();

        Assert.Equal("de", (await ReadAsync("LegalNotice")).ServerLanguage);
        Assert.Equal("de", (await OverviewAsync()).Welcome.ServerLanguage);
    }

    [Fact]
    public async Task Only_admins_write_texts()
    {
        using var user = await _factory.CreateLoggedInClientAsync(await _factory.AddUserAsync());
        await _visitor.OpenAsync();

        using var asUser = await user.PatchAsync("/app/api/admin/site-texts/Welcome", new { texts = new { en = "Hello" } });
        using var asVisitor = await _visitor.PatchAsync("/app/api/admin/site-texts/Welcome", new { texts = new { en = "Hello" } });

        Assert.Equal(HttpStatusCode.Forbidden, asUser.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, asVisitor.StatusCode);
        Assert.Null((await OverviewAsync()).Welcome.Texts.GetValueOrDefault("en"));
    }

    [Fact]
    public async Task A_number_without_a_text_is_not_found()
    {
        using var read = await _visitor.GetAsync("/app/api/site-texts/7");
        using var write = await _admin.PatchAsync("/app/api/admin/site-texts/7", new { texts = new { en = "Hello" } });

        Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, write.StatusCode);
    }

    private Task<OverviewDto> OverviewAsync() => _visitor.GetJsonAsync<OverviewDto>("/app/api/site-texts");

    private Task<TextDto> ReadAsync(string kind) => _visitor.GetJsonAsync<TextDto>($"/app/api/site-texts/{kind}");

    private async Task SaveAsync(string kind, string? en, string? de)
    {
        using var response = await _admin.PatchAsync($"/app/api/admin/site-texts/{kind}", new { texts = new { en, de } });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private static Dictionary<string, string> Text(string? en, string? de) =>
        new[] { ("en", en), ("de", de) }.Where(text => text.Item2 is not null).ToDictionary(text => text.Item1, text => text.Item2!);

    private sealed record TextDto(Dictionary<string, string> Texts, string ServerLanguage);

    private sealed record OverviewDto(bool PrivacyPolicy, bool LegalNotice, TextDto Welcome);
}
