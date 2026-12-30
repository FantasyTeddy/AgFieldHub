using System.Text;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;
using AgFieldHub.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Storage.Tests;

/// <summary>A database with data of the walking skeleton (milestone M1) is migrated and keeps all its versions rebuildable.</summary>
public sealed class UpgradeFromM1Tests : IAsyncLifetime
{
    private const string InitialMigration = "20261115191358_Initial";

    private StorageTestContext _context = null!;

    public async ValueTask InitializeAsync() => _context = await StorageTestContext.CreateAsync(initialize: false);

    public ValueTask DisposeAsync() => _context.DisposeAsync();

    [Fact]
    [Requirement("VER-04")]
    public async Task Versions_from_before_the_migration_are_rebuilt_and_the_field_can_be_updated()
    {
        var cancellation = TestContext.Current.CancellationToken;
        _context.DataFolder.Create();
        var userId = Guid.CreateVersion7();
        var deviceId = Guid.CreateVersion7();
        var fieldId = Guid.CreateVersion7();
        var externalId = Guid.NewGuid();
        var first = Guid.CreateVersion7();
        var second = Guid.CreateVersion7();

        await using (var scope = _context.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
            await db.GetService<IMigrator>().MigrateAsync(InitialMigration, cancellation);

            // The schema of M1, written with plain SQL: identifiers as upper-case text and times as ticks, as EF Core stores them.
            var files = scope.ServiceProvider.GetRequiredService<IOriginalFileStore>();
            await db.Database.ExecuteSqlAsync(
                $"INSERT INTO AspNetUsers (Id, AccessFailedCount, EmailConfirmed, LockoutEnabled, PhoneNumberConfirmed, TwoFactorEnabled) VALUES ({Id(userId)}, 0, 0, 0, 0, 0)",
                cancellation);
            await db.Database.ExecuteSqlAsync(
                $"INSERT INTO Devices (Id, UserId, Name, KeyHash, CreatedAt) VALUES ({Id(deviceId)}, {Id(userId)}, 'M1 device', 'hash', 0)",
                cancellation);
            await db.Database.ExecuteSqlAsync(
                $"INSERT INTO Fields (Id, UserId, ExternalId, CreatedAt, IsPublic, CurrentVersionId, Name, Origin_Latitude, Origin_Longitude) VALUES ({Id(fieldId)}, {Id(userId)}, {Id(externalId)}, 0, 0, {Id(second)}, 'Second', 1, 2)",
                cancellation);

            Guid? predecessor = null;
            var number = 1;
            foreach (var (id, name) in new[] { (first, "First"), (second, "Second") })
            {
                var content = Encoding.UTF8.GetBytes(name);
                var hash = ContentHash.Compute(content);
                await files.StoreAsync(hash, content, cancellation);
                await db.Database.ExecuteSqlAsync(
                    $"INSERT INTO Originals (Hash, Size, Format) VALUES ({hash}, {content.Length}, {StorageTestContext.TestFormat.Name})",
                    cancellation);
                var state = $$"""{"Name":"{{name}}","Origin":{"Latitude":1,"Longitude":2},"Boundary":null,"GuidanceLines":[]}""";
                await db.Database.ExecuteSqlAsync(
                    $"INSERT INTO Versions (Id, FieldId, Number, PredecessorId, CreatedAt, DeviceId, Connector, Kind, OriginalHash, State) VALUES ({Id(id)}, {Id(fieldId)}, {number}, {(predecessor is { } p ? Id(p) : null)}, 0, {Id(deviceId)}, 'agshare', 'Upload', {hash}, {state})",
                    cancellation);
                predecessor = id;
                number++;
            }
        }

        await _context.InitializeAsync();

        await using (var scope = _context.CreateScope())
        {
            var report = await scope.ServiceProvider.GetRequiredService<StateRebuild>().CheckAsync(cancellation);
            Assert.Equal(2, report.CheckedVersions);
            Assert.Empty(report.Differences);
        }

        await using (var scope = _context.CreateScope())
        {
            var device = await scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>().Devices.AsNoTracking().SingleAsync(cancellation);
            Assert.Equal(deviceId, device.Id);
            var result = await scope.ServiceProvider.GetRequiredService<FieldOperations>().StoreUploadAsync(
                device, externalId, Encoding.UTF8.GetBytes("Third"), StorageTestContext.TestFormat.Name, "agshare", cancellation);
            Assert.Equal(WriteResult.Updated, result);
        }

        await using (var scope = _context.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
            Assert.Equal(["First", "Second", "Third"], await db.Versions.OrderBy(v => v.Number).Select(v => v.State.Name).ToListAsync(cancellation));
            Assert.Empty((await scope.ServiceProvider.GetRequiredService<StateRebuild>().CheckAsync(cancellation)).Differences);
        }
    }

    private static string Id(Guid id) => id.ToString("D").ToUpperInvariant();
}
