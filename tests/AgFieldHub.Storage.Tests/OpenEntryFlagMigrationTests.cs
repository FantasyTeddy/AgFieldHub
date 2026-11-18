using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Storage.Tests;

/// <summary>
/// Receipts written before the open-entry flag get it from the migration: set if a notice or an attention entry has parts and
/// no handling.
/// </summary>
public sealed class OpenEntryFlagMigrationTests : IAsyncLifetime
{
    private const string PreviousMigration = "20261118182040_ReceiptCurrentVersionAndOutdatedParts";

    private StorageTestContext _context = null!;

    public async ValueTask InitializeAsync() => _context = await StorageTestContext.CreateAsync(initialize: false);

    public ValueTask DisposeAsync() => _context.DisposeAsync();

    [Fact]
    public async Task Existing_receipts_with_open_entries_are_flagged()
    {
        var cancellation = TestContext.Current.CancellationToken;
        _context.DataFolder.Create();
        var userId = Guid.CreateVersion7();
        var deviceId = Guid.CreateVersion7();
        var fieldId = Guid.CreateVersion7();
        var version = Guid.CreateVersion7();
        const string handling = """{"Action":"Confirmed","At":"2026-11-18T10:00:00+00:00","UserId":null,"Parts":["boundary"],"VersionId":null}""";
        var receipts = new (Guid Id, string Notice, string? NoticeHandling, string Attention, bool Expected)[]
        {
            (Guid.CreateVersion7(), "[]", null, "[]", false),
            (Guid.CreateVersion7(), "[\"boundary\"]", null, "[]", true),
            (Guid.CreateVersion7(), "[\"boundary\"]", handling, "[]", false),
            (Guid.CreateVersion7(), "[\"boundary\"]", handling, "[\"line:AB 1\"]", true),
        };

        await using (var scope = _context.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
            await db.GetService<IMigrator>().MigrateAsync(PreviousMigration, cancellation);
            await db.Database.ExecuteSqlAsync(
                $"INSERT INTO AspNetUsers (Id, AccessFailedCount, EmailConfirmed, LockoutEnabled, PhoneNumberConfirmed, TwoFactorEnabled, UnitSystem, ColorScheme) VALUES ({Id(userId)}, 0, 0, 0, 0, 0, 'Metric', 'Auto')",
                cancellation);
            await db.Database.ExecuteSqlAsync(
                $"INSERT INTO Devices (Id, UserId, Name, KeyHash, CreatedAt) VALUES ({Id(deviceId)}, {Id(userId)}, 'Device', 'hash', 0)",
                cancellation);
            await db.Database.ExecuteSqlAsync(
                $"INSERT INTO Fields (Id, UserId, ExternalId, CreatedAt, IsPublic, CurrentVersionId, Name, Origin_Latitude, Origin_Longitude) VALUES ({Id(fieldId)}, {Id(userId)}, {Id(Guid.NewGuid())}, 0, 0, {Id(version)}, 'Field', 1, 2)",
                cancellation);
            const string state = """{"Name":"Field","Origin":{"Latitude":1,"Longitude":2},"Boundary":null,"GuidanceLines":[]}""";
            await db.Database.ExecuteSqlAsync(
                $"INSERT INTO Versions (Id, FieldId, Number, PredecessorId, CreatedAt, DeviceId, Connector, Kind, State, AddsGuidanceLine) VALUES ({Id(version)}, {Id(fieldId)}, 1, NULL, 100, {Id(deviceId)}, 'agshare', 'Upload', {state}, 0)",
                cancellation);
            foreach (var receipt in receipts)
            {
                await db.Database.ExecuteSqlAsync(
                    $"INSERT INTO Receipts (Id, FieldId, DeviceId, ReceivedAt, Kind, VersionId, CurrentVersionId, NoticeParts, AttentionParts, NoticeOutdatedParts, AttentionOutdatedParts, NoticeHandling) VALUES ({Id(receipt.Id)}, {Id(fieldId)}, {Id(deviceId)}, 200, 'Upload', NULL, {Id(version)}, {receipt.Notice}, {receipt.Attention}, '[]', '[]', {receipt.NoticeHandling})",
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
                Assert.Equal(receipt.Expected, migrated[receipt.Id].HasOpenEntries);
            }
        }
    }

    private static string Id(Guid id) => id.ToString("D").ToUpperInvariant();
}
