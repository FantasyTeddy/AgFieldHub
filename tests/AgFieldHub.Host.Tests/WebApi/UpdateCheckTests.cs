using System.Net;
using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;
using AgFieldHub.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Host.Tests.WebApi;

/// <summary>The update notice (OPS-06).</summary>
[Requirement("OPS-06")]
public sealed class UpdateCheckTests : IAsyncLifetime
{
    private readonly FakeReleases _releases = new();
    private readonly AgFieldHubFactory _factory;
    private WebClient _admin = null!;

    public UpdateCheckTests()
    {
        _factory = new AgFieldHubFactory { Releases = _releases };
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private UpdateChecker Checker => _factory.Services.GetRequiredService<UpdateChecker>();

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

    [Fact]
    public async Task A_newer_release_is_shown_to_admins_and_in_their_bell_only()
    {
        _releases.Tag = "v99.1.0";
        Assert.Equal(new StatusDto(true, null, null, false, false), await StatusAsync());

        await Checker.CheckIfDueAsync(Cancellation);

        Assert.Equal(new StatusDto(true, _factory.Clock.GetUtcNow(), "99.1.0", true, false), await StatusAsync());
        Assert.Equal("99.1.0", (await _admin.GetJsonAsync<AttentionDto>("/app/api/attention")).NewVersion);
        using var user = await _factory.CreateLoggedInClientAsync(await _factory.AddUserAsync());
        Assert.Null((await user.GetJsonAsync<AttentionDto>("/app/api/attention")).NewVersion);
        using var refused = await user.GetAsync("/app/api/admin/updates");
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
    }

    [Theory]
    // The version of a build that is no release (Directory.Build.props).
    [InlineData("v0.0.0-dev", "0.0.0-dev")]
    [InlineData(null, null)]
    public async Task Without_a_newer_release_there_is_nothing_to_do(string? tag, string? shown)
    {
        _releases.Tag = tag;

        await Checker.CheckIfDueAsync(Cancellation);

        Assert.Equal(new StatusDto(true, _factory.Clock.GetUtcNow(), shown, false, false), await StatusAsync());
        Assert.Null((await _admin.GetJsonAsync<AttentionDto>("/app/api/attention")).NewVersion);
    }

    [Fact]
    public async Task It_asks_once_a_day()
    {
        await Checker.CheckIfDueAsync(Cancellation);
        _factory.Clock.Advance(TimeSpan.FromHours(23));
        await Checker.CheckIfDueAsync(Cancellation);
        Assert.Equal(1, _releases.Requests);

        _factory.Clock.Advance(TimeSpan.FromHours(1));
        await Checker.CheckIfDueAsync(Cancellation);
        Assert.Equal(2, _releases.Requests);
    }

    [Fact]
    public async Task A_failed_check_keeps_what_is_known_and_is_repeated_after_an_hour()
    {
        _releases.Tag = "v99.1.0";
        await Checker.CheckIfDueAsync(Cancellation);
        var checkedAt = _factory.Clock.GetUtcNow();
        _factory.Clock.Advance(TimeSpan.FromDays(1));
        _releases.Failure = new HttpRequestException("no internet");

        await Checker.CheckIfDueAsync(Cancellation);

        Assert.Equal(new StatusDto(true, checkedAt, "99.1.0", true, true), await StatusAsync());
        _factory.Clock.Advance(TimeSpan.FromMinutes(59));
        await Checker.CheckIfDueAsync(Cancellation);
        Assert.Equal(2, _releases.Requests);

        _factory.Clock.Advance(TimeSpan.FromMinutes(1));
        _releases.Failure = null;
        await Checker.CheckIfDueAsync(Cancellation);
        Assert.Equal(new StatusDto(true, _factory.Clock.GetUtcNow(), "99.1.0", true, false), await StatusAsync());
    }

    [Fact]
    public async Task A_release_without_a_version_counts_as_a_failed_check()
    {
        _releases.Tag = "nightly";

        await Checker.CheckIfDueAsync(Cancellation);

        Assert.Equal(new StatusDto(true, null, null, false, true), await StatusAsync());
    }

    [Fact]
    public async Task Switched_off_it_asks_nothing_and_forgets_what_it_found()
    {
        _releases.Tag = "v99.1.0";
        await Checker.CheckIfDueAsync(Cancellation);

        await SwitchAsync(false);
        _factory.Clock.Advance(TimeSpan.FromDays(3));
        await Checker.CheckIfDueAsync(Cancellation);

        Assert.Equal(1, _releases.Requests);
        Assert.Equal(new StatusDto(false, null, null, false, false), await StatusAsync());
        Assert.Null((await _admin.GetJsonAsync<AttentionDto>("/app/api/attention")).NewVersion);
    }

    [Fact]
    public async Task Switched_on_again_it_asks_soon()
    {
        await SwitchAsync(false);
        _releases.Tag = "v99.1.0";

        await SwitchAsync(true);

        // The server's own loop does it, without a call from the test and long before its first check after a start.
        await _releases.Requested.WaitAsync(TimeSpan.FromSeconds(20), Cancellation);
        Assert.Equal(1, _releases.Requests);
    }

    private async Task SwitchAsync(bool enabled)
    {
        using var response = await _admin.PutAsync("/app/api/admin/settings/update-check", new { enabled });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private Task<StatusDto> StatusAsync() => _admin.GetJsonAsync<StatusDto>("/app/api/admin/updates");

    private sealed record StatusDto(bool Enabled, DateTimeOffset? CheckedAt, string? LatestVersion, bool UpdateAvailable, bool Failed);

    private sealed record AttentionDto(string? NewVersion);

    private sealed class FakeReleases : IReleaseSource
    {
        private readonly TaskCompletionSource _requested = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _requests;

        public string? Tag { get; set; }

        public Exception? Failure { get; set; }

        public int Requests => _requests;

        public Task Requested => _requested.Task;

        public Task<string?> GetLatestTagAsync(CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _requests);
            _requested.TrySetResult();
            return Failure is null ? Task.FromResult(Tag) : Task.FromException<string?>(Failure);
        }
    }
}
