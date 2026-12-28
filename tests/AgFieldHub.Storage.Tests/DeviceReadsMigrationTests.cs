using AgFieldHub.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Storage.Tests;

/// <summary>What devices read before the reads got a table of their own is still known after the migration (CON-01).</summary>
public sealed class DeviceReadsMigrationTests : IAsyncLifetime
{
    private const string PreviousMigration = "20261225070736_ServerLanguage";

    private StorageTestContext _context = null!;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _context = await StorageTestContext.CreateAsync(initialize: false);

    public ValueTask DisposeAsync() => _context.DisposeAsync();

    [Fact]
    public async Task Existing_device_bases_keep_their_reads_and_states()
    {
        _context.DataFolder.Create();
        var userId = Guid.CreateVersion7();
        var deviceId = Guid.CreateVersion7();
        var (read, unread) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        var version = Guid.CreateVersion7();
        await using (var scope = _context.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
            await db.GetService<IMigrator>().MigrateAsync(PreviousMigration, Cancellation);

            // Written with plain SQL in the schema of the previous migration.
            await db.Database.ExecuteSqlAsync(
                $"INSERT INTO AspNetUsers (Id, AccessFailedCount, EmailConfirmed, LockoutEnabled, PhoneNumberConfirmed, TwoFactorEnabled, UnitSystem, ColorScheme) VALUES ({Id(userId)}, 0, 0, 0, 0, 0, 'Metric', 'Auto')",
                Cancellation);
            await db.Database.ExecuteSqlAsync(
                $"INSERT INTO Devices (Id, UserId, Name, KeyHash, CreatedAt) VALUES ({Id(deviceId)}, {Id(userId)}, 'Device', 'hash', 0)",
                Cancellation);
            const string states = """[{"Name":"Field","Origin":{"Latitude":1,"Longitude":2},"Boundary":null,"GuidanceLines":[]}]""";
            foreach (var (field, reads) in new[] { (read, $$"""{"{{version}}":3}"""), (unread, "{}") })
            {
                await db.Database.ExecuteSqlAsync(
                    $"INSERT INTO Fields (Id, UserId, ExternalId, CreatedAt, IsPublic, CurrentVersionId, Name, Origin_Latitude, Origin_Longitude) VALUES ({Id(field)}, {Id(userId)}, {Id(Guid.NewGuid())}, 0, 0, {Id(version)}, 'Field', 1, 2)",
                    Cancellation);
                await db.Database.ExecuteSqlAsync(
                    $"INSERT INTO DeviceBases (DeviceId, FieldId, SentStates, ReadVersions) VALUES ({Id(deviceId)}, {Id(field)}, {states}, {reads})",
                    Cancellation);
            }
        }

        await _context.InitializeAsync();

        var migrated = await LoadAsync();
        Assert.Equal(new Dictionary<Guid, int> { [version] = 3 }, migrated[read].ReadVersions);
        Assert.Empty(migrated[unread].ReadVersions);
        Assert.All(migrated.Values, deviceBase => Assert.Equal("Field", Assert.Single(deviceBase.SentStates).Name));

        // Deleting a device still deletes everything that is known of it.
        await using (var scope = _context.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
            await db.Devices.Where(device => device.Id == deviceId).ExecuteDeleteAsync(Cancellation);
            Assert.Equal(0, await db.Database.SqlQuery<int>($"SELECT COUNT(*) AS Value FROM DeviceReads").SingleAsync(Cancellation));
        }

        Assert.Empty(await LoadAsync());
    }

    private async Task<Dictionary<Guid, DeviceBase>> LoadAsync()
    {
        await using var scope = _context.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>().DeviceBases.AsNoTracking()
            .ToDictionaryAsync(deviceBase => deviceBase.FieldId, Cancellation);
    }

    private static string Id(Guid id) => id.ToString("D").ToUpperInvariant();
}
