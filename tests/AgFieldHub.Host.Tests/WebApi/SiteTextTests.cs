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
        Assert.Equal(new OverviewDto(false, false, new TextDto(null, null)), await OverviewAsync());
        Assert.Equal(new TextDto(null, null), await ReadAsync("PrivacyPolicy"));
    }

    [Theory]
    [InlineData("PrivacyPolicy", true, false)]
    [InlineData("LegalNotice", false, true)]
    public async Task A_filled_in_page_is_readable_without_login(string kind, bool privacyPolicy, bool legalNotice)
    {
        await SaveAsync(kind, "# Who we are", null);

        var overview = await OverviewAsync();
        Assert.Equal((privacyPolicy, legalNotice), (overview.PrivacyPolicy, overview.LegalNotice));
        Assert.Equal(new TextDto("# Who we are", null), await ReadAsync(kind));
    }

    [Fact]
    public async Task The_welcome_text_comes_with_the_overview()
    {
        await SaveAsync("Welcome", "Hello", "Hallo");

        Assert.Equal(new OverviewDto(false, false, new TextDto("Hello", "Hallo")), await OverviewAsync());
    }

    [Fact]
    public async Task Saving_replaces_one_text_and_an_empty_one_removes_it()
    {
        await SaveAsync("LegalNotice", "Notice", "Impressum");
        await SaveAsync("PrivacyPolicy", "Privacy", null);

        await SaveAsync("LegalNotice", " \r\n ", "Impressum\r\nneu");

        Assert.Equal(new TextDto(null, "Impressum\nneu"), await ReadAsync("LegalNotice"));
        Assert.Equal(new TextDto("Privacy", null), await ReadAsync("PrivacyPolicy"));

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

        using var response = await _admin.PutAsync($"/app/api/admin/site-texts/{kind}", new { en = "new", de = new string('a', maximum + 1) });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("TextTooLong", (await response.Content.ReadFromJsonAsync<ApiErrorDto>(WebClient.Json, Cancellation))!.Code);
        Assert.Equal(new TextDto(new string('a', maximum), null), await ReadAsync(kind));
    }

    [Fact]
    public async Task Only_admins_write_texts()
    {
        using var user = await _factory.CreateLoggedInClientAsync(await _factory.AddUserAsync());
        await _visitor.OpenAsync();

        using var asUser = await user.PutAsync("/app/api/admin/site-texts/Welcome", new { en = "Hello" });
        using var asVisitor = await _visitor.PutAsync("/app/api/admin/site-texts/Welcome", new { en = "Hello" });

        Assert.Equal(HttpStatusCode.Forbidden, asUser.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, asVisitor.StatusCode);
        Assert.Null((await OverviewAsync()).Welcome.En);
    }

    [Fact]
    public async Task A_number_without_a_text_is_not_found()
    {
        using var read = await _visitor.GetAsync("/app/api/site-texts/7");
        using var write = await _admin.PutAsync("/app/api/admin/site-texts/7", new { en = "Hello" });

        Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, write.StatusCode);
    }

    private Task<OverviewDto> OverviewAsync() => _visitor.GetJsonAsync<OverviewDto>("/app/api/site-texts");

    private Task<TextDto> ReadAsync(string kind) => _visitor.GetJsonAsync<TextDto>($"/app/api/site-texts/{kind}");

    private async Task SaveAsync(string kind, string? en, string? de)
    {
        using var response = await _admin.PutAsync($"/app/api/admin/site-texts/{kind}", new { en, de });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private sealed record TextDto(string? En, string? De);

    private sealed record OverviewDto(bool PrivacyPolicy, bool LegalNotice, TextDto Welcome);
}
