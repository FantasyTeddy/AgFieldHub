using System.Net;
using AgFieldHub.Core.Operations;
using AgFieldHub.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Host.Tests.WebApi;

/// <summary>The Backups and About tabs of the admin area: the state of the backups and "Back up now" (OPS-03).</summary>
[Requirement("OPS-03")]
public sealed class BackupStatusTests : IAsyncLifetime
{
    private readonly AgFieldHubFactory _factory = new();
    private WebClient _admin = null!;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private string BackupsFolder => Path.Combine(_factory.DataFolderPath, "backups");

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
    public async Task Without_a_backup_yet_nothing_needs_attention()
    {
        var status = await StatusAsync();

        Assert.Null(status.LastBackupAt);
        Assert.Equal(0, status.Kept);
        Assert.False(status.Running);
        Assert.Equal("None", status.Problem);
        Assert.Equal(Path.GetFullPath(BackupsFolder), status.Folder);
    }

    [Fact]
    public async Task Back_up_now_makes_a_backup_in_the_background()
    {
        var status = await BackUpNowAsync();

        // The time of a backup is in its file name, to the second.
        Assert.Equal(_factory.Clock.GetUtcNow().AddTicks(-(_factory.Clock.GetUtcNow().Ticks % TimeSpan.TicksPerSecond)), status.LastBackupAt);
        Assert.Equal(1, status.Kept);
        Assert.Equal(new FileInfo(Assert.Single(Directory.GetFiles(BackupsFolder))).Length, status.TotalBytes);
        Assert.Equal("None", status.Problem);
    }

    [Fact]
    public async Task A_backup_in_progress_is_shown_until_it_is_done()
    {
        // A running cleanup holds the maintenance lock: the backup waits for it, and is in progress meanwhile.
        var held = await _factory.Services.GetRequiredService<AgFieldHub.Storage.Maintenance.MaintenanceLock>().AcquireAsync(Cancellation);
        BackupStatusDto status;
        try
        {
            using (var response = await _admin.PostAsync("/app/api/admin/backups", null))
            {
                Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
            }

            status = await StatusAsync();
            Assert.True(status.Running);
            Assert.Equal(0, status.Kept);
        }
        finally
        {
            held.Dispose();
        }

        for (var attempt = 0; attempt < 200 && (status = await StatusAsync()).Running; attempt++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50), Cancellation);
        }

        Assert.False(status.Running);
        Assert.Equal(1, status.Kept);
    }

    [Fact]
    public async Task A_failed_backup_is_shown_with_its_reason_until_one_succeeds()
    {
        await File.WriteAllTextAsync(BackupsFolder, "a file where the backup folder should be", Cancellation);

        await BackUpNowAsync();
        var status = await BackUpNowAsync();

        Assert.Equal("Failed", status.Problem);
        Assert.Equal(2, status.FailuresInARow);
        Assert.False(string.IsNullOrWhiteSpace(status.FailureReason));
        Assert.Equal(_factory.Clock.GetUtcNow(), status.FailedAt);

        File.Delete(BackupsFolder);
        status = await BackUpNowAsync();
        Assert.Equal("None", status.Problem);
        Assert.Equal(0, status.FailuresInARow);
        Assert.Null(status.FailureReason);
    }

    [Fact]
    public async Task Backups_older_than_two_days_need_attention()
    {
        await BackUpNowAsync();

        _factory.Clock.Advance(TimeSpan.FromDays(2) - TimeSpan.FromMinutes(1));
        Assert.Equal("None", (await StatusAsync()).Problem);

        _factory.Clock.Advance(TimeSpan.FromMinutes(2));
        var status = await StatusAsync();
        Assert.Equal("Old", status.Problem);
        Assert.Equal(2, status.OldAfterDays);
    }

    [Fact]
    [Requirement("UI-03")]
    public async Task The_bell_shows_admins_a_backup_problem_and_other_users_nothing()
    {
        Assert.Null((await _admin.GetJsonAsync<AttentionDto>("/app/api/attention")).Backups);
        await File.WriteAllTextAsync(BackupsFolder, "a file where the backup folder should be", Cancellation);
        await BackUpNowAsync();

        var shown = (await _admin.GetJsonAsync<AttentionDto>("/app/api/attention")).Backups;
        Assert.Equal("Failed", shown?.Problem);
        Assert.Equal(1, shown?.FailuresInARow);

        using var user = await _factory.CreateLoggedInClientAsync(await _factory.AddUserAsync());
        Assert.Null((await user.GetJsonAsync<AttentionDto>("/app/api/attention")).Backups);
    }

    [Fact]
    public async Task About_shows_the_version_and_the_data_folder()
    {
        var about = await _admin.GetJsonAsync<AboutDto>("/app/api/admin/about");

        Assert.False(string.IsNullOrWhiteSpace(about.Version));
        Assert.DoesNotMatch(@"\+[0-9a-f]{8}", about.Version);
        Assert.Equal(Path.GetFullPath(_factory.DataFolderPath), about.DataFolder);
    }

    [Fact]
    [Requirement("ACC-03")]
    public async Task Only_admins_see_the_backups_and_back_up()
    {
        var user = await _factory.AddUserAsync();
        using var browser = await _factory.CreateLoggedInClientAsync(user);

        foreach (var path in new[] { "/app/api/admin/backups", "/app/api/admin/about" })
        {
            using var response = await browser.GetAsync(path);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        using var post = await browser.PostAsync("/app/api/admin/backups", null);
        Assert.Equal(HttpStatusCode.Forbidden, post.StatusCode);
        await Task.Delay(TimeSpan.FromMilliseconds(300), Cancellation);
        Assert.False(Directory.Exists(BackupsFolder));
    }

    [Theory]
    [InlineData("1.0.0+eb695feeffc411a17837b1493173eb58b664fb4b", "1.0.0+eb695fe")]
    [InlineData("1.0.0+eb695fe", "1.0.0+eb695fe")]
    [InlineData("1.2.3", "1.2.3")]
    public void The_commit_in_the_version_is_shortened(string version, string shown) =>
        Assert.Equal(shown, AgFieldHubApplication.ShortVersion(version));

    private Task<BackupStatusDto> StatusAsync() => _admin.GetJsonAsync<BackupStatusDto>("/app/api/admin/backups");

    /// <summary>"Back up now", then waits until the backup is done, as the tab does.</summary>
    private async Task<BackupStatusDto> BackUpNowAsync()
    {
        var before = (await StatusAsync()).FailuresInARow + (await StatusAsync()).Kept;
        using (var response = await _admin.PostAsync("/app/api/admin/backups", null))
        {
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        for (var attempt = 0; attempt < 200; attempt++)
        {
            var status = await StatusAsync();
            if (!status.Running && status.FailuresInARow + status.Kept != before)
            {
                return status;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(50), Cancellation);
        }

        throw new InvalidOperationException("The backup did not finish.");
    }

    private sealed record BackupStatusDto(
        DateTimeOffset? LastBackupAt,
        int Kept,
        long TotalBytes,
        string Folder,
        bool Running,
        DateTimeOffset? FailedAt,
        string? FailureReason,
        int FailuresInARow,
        string Problem,
        int OldAfterDays);

    private sealed record AboutDto(string Version, string DataFolder);

    private sealed record AttentionDto(BackupStatusDto? Backups);
}
