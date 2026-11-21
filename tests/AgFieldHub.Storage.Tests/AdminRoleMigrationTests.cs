using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Storage.Tests;

/// <summary>Accounts made before roles existed get an admin from the migration: the oldest account.</summary>
public sealed class AdminRoleMigrationTests : IAsyncLifetime
{
    private const string PreviousMigration = "20261118200049_DismissedDuplicatesAndOpenEntryFlag";

    private StorageTestContext _context = null!;

    public async ValueTask InitializeAsync() => _context = await StorageTestContext.CreateAsync(initialize: false);

    public ValueTask DisposeAsync() => _context.DisposeAsync();

    [Fact]
    public async Task The_oldest_existing_account_becomes_admin()
    {
        var cancellation = TestContext.Current.CancellationToken;
        _context.DataFolder.Create();
        await using (var scope = _context.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>().GetService<IMigrator>().MigrateAsync(PreviousMigration, cancellation);
        }

        // Inserted newest first, so that the order of insertion is not what decides.
        var oldest = Guid.CreateVersion7(DateTimeOffset.UtcNow.AddDays(-30));
        var newer = Guid.CreateVersion7(DateTimeOffset.UtcNow.AddDays(-1));
        await using (var scope = _context.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
            foreach (var id in new[] { newer, oldest })
            {
                await db.Database.ExecuteSqlAsync(
                    $"INSERT INTO AspNetUsers (Id, AccessFailedCount, EmailConfirmed, LockoutEnabled, PhoneNumberConfirmed, TwoFactorEnabled, UnitSystem, ColorScheme) VALUES ({id.ToString().ToUpperInvariant()}, 0, 0, 0, 0, 0, 'Metric', 'Auto')",
                    cancellation);
            }
        }

        await _context.InitializeAsync();

        await using (var scope = _context.CreateScope())
        {
            var users = await scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>().Users.ToDictionaryAsync(user => user.Id, cancellation);
            Assert.True(users[oldest].IsAdmin);
            Assert.False(users[newer].IsAdmin);
            Assert.All(users.Values, user => Assert.Null(user.DisabledAt));
        }
    }
}
