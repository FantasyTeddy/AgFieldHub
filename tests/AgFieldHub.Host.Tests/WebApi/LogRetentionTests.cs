using System.Globalization;
using System.Net;
using AgFieldHub.Core.Operations;
using AgFieldHub.Storage;
using AgFieldHub.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Host.Tests.WebApi;

/// <summary>Log files: written per day into the data folder, and deleted after the period the admin sets (NFR-12).</summary>
[Requirement("NFR-12")]
public sealed class LogRetentionTests : IAsyncLifetime
{
    private readonly AgFieldHubFactory _factory = new();
    private WebClient _admin = null!;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private string LogsFolder => Path.Combine(_factory.DataFolderPath, "logs");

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
    public async Task The_server_writes_its_log_into_a_file_of_the_day()
    {
        await using var server = new AgFieldHubFactory { WriteLogFiles = true };
        // The first start logs the set-up code; any request will do to make sure the server has started.
        using (var browser = server.CreateWebClient())
        {
            await browser.OpenAsync();
        }

        var file = Assert.Single(Directory.GetFiles(Path.Combine(server.DataFolderPath, "logs"), "agfieldhub-*.log"));
        Assert.Matches(@"agfieldhub-\d{8}\.log$", file);
        await using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        Assert.Contains("[INF]", await reader.ReadToEndAsync(Cancellation), StringComparison.Ordinal);
    }

    [Fact]
    public async Task By_default_the_files_of_the_last_seven_days_are_kept()
    {
        Assert.Equal(7, (await SettingsAsync()).LogRetentionDays);
        var files = CreateDays(-10, -7, -6, 0);
        File.WriteAllText(Path.Combine(LogsFolder, "agfieldhub-" + Day(-8) + "_001.log"), "a further file of an old day");
        File.WriteAllText(Path.Combine(LogsFolder, "notes.txt"), "not a log file");

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            Assert.Equal(3, await scope.ServiceProvider.GetRequiredService<LogRetention>().CleanUpAsync(Cancellation));
        }

        Assert.False(File.Exists(files[-10]));
        Assert.False(File.Exists(files[-7]));
        Assert.True(File.Exists(files[-6]));
        Assert.True(File.Exists(files[0]));
        Assert.True(File.Exists(Path.Combine(LogsFolder, "notes.txt")));
    }

    [Fact]
    public async Task A_shorter_period_deletes_the_older_files_at_once()
    {
        var files = CreateDays(-5, -2, -1, 0);

        using (var response = await _admin.PutAsync("/app/api/admin/settings/log-retention", new { days = 2 }))
        {
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        Assert.Equal(2, (await SettingsAsync()).LogRetentionDays);
        Assert.False(File.Exists(files[-5]));
        Assert.False(File.Exists(files[-2]));
        Assert.True(File.Exists(files[-1]));
        Assert.True(File.Exists(files[0]));
    }

    [Fact]
    public async Task The_daily_run_deletes_the_older_files()
    {
        var files = CreateDays(-30, 0);
        var service = new MaintenanceService(
            _factory.Services, _factory.Services.GetRequiredService<DataFolder>(), _factory.Clock,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<MaintenanceService>.Instance);

        await service.RunAsync(Cancellation);

        Assert.False(File.Exists(files[-30]));
        Assert.True(File.Exists(files[0]));
    }

    /// <summary>Log files hold IP addresses: they are deleted even when the cleanup of original files fails.</summary>
    [Fact]
    public async Task A_failing_file_cleanup_does_not_keep_the_log_files()
    {
        var files = CreateDays(-30, 0);
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            // An original that nothing refers to, which the database refuses to delete, whatever the reason.
            var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
            var hash = new string('b', 64);
            await db.Database.ExecuteSqlAsync($"INSERT INTO Originals (Hash, Format, Size) VALUES ({hash}, 'AgShare', 1)", Cancellation);
            await db.Database.ExecuteSqlRawAsync(
                "CREATE TRIGGER refuse BEFORE DELETE ON Originals BEGIN SELECT RAISE(ABORT, 'refused'); END", Cancellation);
        }

        var service = new MaintenanceService(
            _factory.Services, _factory.Services.GetRequiredService<DataFolder>(), _factory.Clock,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<MaintenanceService>.Instance);

        await service.RunAsync(Cancellation);

        Assert.False(File.Exists(files[-30]));
        Assert.True(File.Exists(files[0]));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(31)]
    [InlineData(-1)]
    public async Task Periods_outside_one_to_thirty_days_are_refused(int days)
    {
        using var response = await _admin.PutAsync("/app/api/admin/settings/log-retention", new { days });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("InvalidLogRetention", (await response.Content.ReadFromJsonAsync<ApiErrorDto>(WebClient.Json, Cancellation))!.Code);
        Assert.Equal(7, (await SettingsAsync()).LogRetentionDays);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(30)]
    public async Task One_and_thirty_days_are_accepted(int days)
    {
        using var response = await _admin.PutAsync("/app/api/admin/settings/log-retention", new { days });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(days, (await SettingsAsync()).LogRetentionDays);
    }

    [Fact]
    [Requirement("ACC-03")]
    public async Task Only_admins_change_the_period()
    {
        using var user = await _factory.CreateLoggedInClientAsync(await _factory.AddUserAsync());

        using var response = await user.PutAsync("/app/api/admin/settings/log-retention", new { days = 1 });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private Task<SettingsDto> SettingsAsync() => _admin.GetJsonAsync<SettingsDto>("/app/api/admin/settings");

    /// <summary>The day, relative to today in the server's time zone, as in the name of a log file.</summary>
    private string Day(int offset) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(_factory.Clock.GetUtcNow(), _factory.Clock.LocalTimeZone).DateTime)
            .AddDays(offset)
            .ToString("yyyyMMdd", CultureInfo.InvariantCulture);

    /// <summary>Log files of the given days, as the server writes them.</summary>
    private Dictionary<int, string> CreateDays(params int[] offsets)
    {
        Directory.CreateDirectory(LogsFolder);
        var files = new Dictionary<int, string>();
        foreach (var offset in offsets)
        {
            // Named as Serilog names them.
            var path = Path.Combine(LogsFolder, $"agfieldhub-{Day(offset)}.log");
            File.WriteAllText(path, "a log line");
            files[offset] = path;
        }

        return files;
    }

    private sealed record SettingsDto(int LogRetentionDays);
}
