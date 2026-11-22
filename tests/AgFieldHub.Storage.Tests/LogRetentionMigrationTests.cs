using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Storage.Tests;

/// <summary>Server settings saved before the log retention existed get its default, not 0 days (NFR-12).</summary>
public sealed class LogRetentionMigrationTests : IAsyncLifetime
{
    private const string PreviousMigration = "20261122105726_ServerAddress";

    private StorageTestContext _context = null!;

    public async ValueTask InitializeAsync() => _context = await StorageTestContext.CreateAsync(initialize: false);

    public ValueTask DisposeAsync() => _context.DisposeAsync();

    [Fact]
    public async Task Existing_settings_keep_log_files_for_seven_days()
    {
        var cancellation = TestContext.Current.CancellationToken;
        _context.DataFolder.Create();
        await using (var scope = _context.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
            await db.GetService<IMigrator>().MigrateAsync(PreviousMigration, cancellation);
            await db.Database.ExecuteSqlAsync(
                $"INSERT INTO ServerSettings (Id, RegistrationOpen, SmtpPort, SmtpSecurity) VALUES (1, 1, 587, 'StartTls')",
                cancellation);
        }

        await _context.InitializeAsync();

        await using (var scope = _context.CreateScope())
        {
            var settings = await scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>().ServerSettings.SingleAsync(cancellation);
            Assert.Equal(7, settings.LogRetentionDays);
            Assert.True(settings.RegistrationOpen);
        }
    }
}
