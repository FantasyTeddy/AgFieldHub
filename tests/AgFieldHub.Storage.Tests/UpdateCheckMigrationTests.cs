using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Storage.Tests;

/// <summary>On servers whose settings were saved before the update check existed, it is on, as on new ones (OPS-06).</summary>
public sealed class UpdateCheckMigrationTests : IAsyncLifetime
{
    private const string PreviousMigration = "20261225055055_SiteTexts";

    private StorageTestContext _context = null!;

    public async ValueTask InitializeAsync() => _context = await StorageTestContext.CreateAsync(initialize: false);

    public ValueTask DisposeAsync() => _context.DisposeAsync();

    [Fact]
    public async Task Existing_settings_have_the_update_check_on()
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
            Assert.True(settings.UpdateCheckEnabled);
        }
    }
}
