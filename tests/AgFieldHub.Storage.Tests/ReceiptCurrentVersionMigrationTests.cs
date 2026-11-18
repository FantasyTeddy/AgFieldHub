using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Storage.Tests;

/// <summary>
/// Receipts written before they recorded their current version get it from the migration: the version they created, or else
/// the last version created up to the receipt.
/// </summary>
public sealed class ReceiptCurrentVersionMigrationTests : IAsyncLifetime
{
    private const string PreviousMigration = "20261118175420_NoticeAndAttentionHandling";

    private StorageTestContext _context = null!;

    public async ValueTask InitializeAsync() => _context = await StorageTestContext.CreateAsync(initialize: false);

    public ValueTask DisposeAsync() => _context.DisposeAsync();

    [Fact]
    public async Task Existing_receipts_get_their_current_version_and_no_outdated_parts()
    {
        var cancellation = TestContext.Current.CancellationToken;
        _context.DataFolder.Create();
        var userId = Guid.CreateVersion7();
        var deviceId = Guid.CreateVersion7();
        var fieldId = Guid.CreateVersion7();
        var first = Guid.CreateVersion7();
        var second = Guid.CreateVersion7();
        // Receipts: one per version, and two that created none, between and after the versions.
        var receipts = new (Guid Id, long Time, Guid? Version, Guid Expected)[]
        {
            (Guid.CreateVersion7(), 100, first, first),
            (Guid.CreateVersion7(), 150, null, first),
            (Guid.CreateVersion7(), 200, second, second),
            (Guid.CreateVersion7(), 250, null, second),
        };

        await using (var scope = _context.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
            await db.GetService<IMigrator>().MigrateAsync(PreviousMigration, cancellation);

            // Written with plain SQL in the schema of the previous migration: identifiers as upper-case text, times as ticks.
            await db.Database.ExecuteSqlAsync(
                $"INSERT INTO AspNetUsers (Id, AccessFailedCount, EmailConfirmed, LockoutEnabled, PhoneNumberConfirmed, TwoFactorEnabled, UnitSystem, ColorScheme) VALUES ({Id(userId)}, 0, 0, 0, 0, 0, 'Metric', 'Auto')",
                cancellation);
            await db.Database.ExecuteSqlAsync(
                $"INSERT INTO Devices (Id, UserId, Name, KeyHash, CreatedAt) VALUES ({Id(deviceId)}, {Id(userId)}, 'Device', 'hash', 0)",
                cancellation);
            await db.Database.ExecuteSqlAsync(
                $"INSERT INTO Fields (Id, UserId, ExternalId, CreatedAt, IsPublic, CurrentVersionId, Name, Origin_Latitude, Origin_Longitude) VALUES ({Id(fieldId)}, {Id(userId)}, {Id(Guid.NewGuid())}, 0, 0, {Id(second)}, 'Field', 1, 2)",
                cancellation);
            const string state = """{"Name":"Field","Origin":{"Latitude":1,"Longitude":2},"Boundary":null,"GuidanceLines":[]}""";
            await db.Database.ExecuteSqlAsync(
                $"INSERT INTO Versions (Id, FieldId, Number, PredecessorId, CreatedAt, DeviceId, Connector, Kind, State, AddsGuidanceLine) VALUES ({Id(first)}, {Id(fieldId)}, 1, NULL, 100, {Id(deviceId)}, 'agshare', 'Upload', {state}, 0)",
                cancellation);
            await db.Database.ExecuteSqlAsync(
                $"INSERT INTO Versions (Id, FieldId, Number, PredecessorId, CreatedAt, DeviceId, Connector, Kind, State, AddsGuidanceLine) VALUES ({Id(second)}, {Id(fieldId)}, 2, {Id(first)}, 200, {Id(deviceId)}, 'agshare', 'Upload', {state}, 0)",
                cancellation);
            foreach (var receipt in receipts)
            {
                await db.Database.ExecuteSqlAsync(
                    $"INSERT INTO Receipts (Id, FieldId, DeviceId, ReceivedAt, Kind, VersionId, NoticeParts, AttentionParts) VALUES ({Id(receipt.Id)}, {Id(fieldId)}, {Id(deviceId)}, {receipt.Time}, 'Upload', {(receipt.Version is { } version ? Id(version) : null)}, '[]', '[\"boundary\"]')",
                    cancellation);
            }
        }

        await _context.InitializeAsync();

        await using (var scope = _context.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
            var migrated = await db.Receipts.AsNoTracking().ToDictionaryAsync(receipt => receipt.Id, cancellation);
            foreach (var receipt in receipts)
            {
                Assert.Equal(receipt.Expected, migrated[receipt.Id].CurrentVersionId);
                Assert.Empty(migrated[receipt.Id].AttentionOutdatedParts);
                Assert.Empty(migrated[receipt.Id].NoticeOutdatedParts);
            }
        }
    }

    private static string Id(Guid id) => id.ToString("D").ToUpperInvariant();
}
