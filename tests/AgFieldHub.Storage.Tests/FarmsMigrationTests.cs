using System.Globalization;
using AgFieldHub.Core.Domain;
using AgFieldHub.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Storage.Tests;

/// <summary>With the update from 0.9, each account gets a farm with its fields and devices, and nothing else changes (FRM-01).</summary>
[Requirement("FRM-01")]
[Requirement("OPS-05")]
public sealed class FarmsMigrationTests : IAsyncLifetime
{
    /// <summary>The last migration of version 0.9.</summary>
    private const string PreviousMigration = "20261228145154_DeviceReads";

    /// <summary>What the migration changes on purpose; everything else must be the same afterwards.</summary>
    private static readonly string[] ChangedColumns = ["UserId", "FarmId"];

    /// <summary>What later migrations add.</summary>
    private static readonly string[] LaterColumns = ["Import", "FieldCount"];

    private readonly Guid _north = Guid.NewGuid();
    private StorageTestContext _context = null!;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _context = await StorageTestContext.CreateAsync(initialize: false);

    public ValueTask DisposeAsync() => _context.DisposeAsync();

    [Fact]
    public async Task Each_account_gets_a_farm_with_exactly_its_own_data()
    {
        _context.DataFolder.Create();
        await using (var scope = _context.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>().GetService<IMigrator>().MigrateAsync(PreviousMigration, Cancellation);
        }

        SqliteConnection.ClearAllPools();
        var usual = Guid.CreateVersion7();
        var disabled = Guid.CreateVersion7();
        var toBeDeleted = Guid.CreateVersion7();
        var empty = Guid.CreateVersion7();
        var accounts = new[] { usual, disabled, toBeDeleted, empty };
        var owners = new Dictionary<string, Dictionary<string, Guid>>();
        Dictionary<string, List<string>> before;
        await using (var connection = await OpenAsync())
        {
            await InsertAsync(connection, "AspNetUsers", ("Id", usual));
            await InsertAsync(connection, "AspNetUsers", ("Id", disabled), ("DisabledAt", 5));
            await InsertAsync(connection, "AspNetUsers", ("Id", toBeDeleted), ("DeletionDueAt", 5));
            await InsertAsync(connection, "AspNetUsers", ("Id", empty));

            // All but one have the same external field id, which must stay apart.
            foreach (var account in accounts[..3])
            {
                await AddDataAsync(connection, account);
            }

            foreach (var table in new[] { "Devices", "Fields", "DismissedDuplicates", "Activities" })
            {
                owners[table] = await OwnersAsync(connection, $"SELECT Id, UserId FROM {table}");
                Assert.Equal(3, owners[table].Values.Distinct().Count());
            }

            before = await DumpAsync(connection);
        }

        SqliteConnection.ClearAllPools();
        await _context.InitializeAsync();
        SqliteConnection.ClearAllPools();

        await using (var connection = await OpenAsync())
        {
            var after = await DumpAsync(connection);
            Assert.All(before, table => Assert.Equal(table.Value, after[table.Key]));
            Assert.Empty(await ReadAsync(connection, "PRAGMA foreign_key_check"));
            Assert.Equal(["ok"], await ReadAsync(connection, "PRAGMA integrity_check"));

            // Everything is in the farm of the account it belonged to.
            foreach (var (table, expected) in owners)
            {
                Assert.Equal(expected, await OwnersAsync(
                    connection, $"SELECT data.Id, FarmMembers.UserId FROM {table} data JOIN FarmMembers ON FarmMembers.FarmId = data.FarmId"));
            }
        }

        await using (var scope = _context.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
            var farms = await db.Farms.ToListAsync(Cancellation);
            var members = await db.FarmMembers.ToListAsync(Cancellation);
            Assert.Equal(accounts.Order(), members.Select(member => member.UserId).Order());
            Assert.Equal(farms.Select(farm => farm.Id).Order(), members.Select(member => member.FarmId).Order());
            Assert.All(members, member => Assert.Equal(FarmRole.Owner, member.Role));
            Assert.All(farms, farm =>
            {
                Assert.Null(farm.Name);
                Assert.DoesNotContain(farm.Id, accounts);
                Assert.InRange(farm.CreatedAt, DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddMinutes(1));
            });

            // Only what was done in the web interface names a person: the account the field belonged to.
            var activities = await db.Activities.ToListAsync(Cancellation);
            Assert.All(activities, activity => Assert.Equal(
                activity.DeviceId is null ? members.Single(member => member.FarmId == activity.FarmId).UserId : null, activity.UserId));
            Assert.Equal(3, activities.Count(activity => activity.UserId is not null));

            // The external id is unique within a farm, and only there.
            Assert.Equal(3, await db.Fields.CountAsync(field => field.ExternalId == _north, Cancellation));
        }

        await using (var connection = await OpenAsync())
        {
            var farm = Assert.Single(await ReadAsync(connection, "SELECT FarmId FROM Fields LIMIT 1"));
            await Assert.ThrowsAsync<SqliteException>(() => InsertAsync(connection, "Fields", ("Id", Guid.NewGuid()), ("FarmId", farm), ("ExternalId", _north)));
        }
    }

    /// <summary>A device with a valid key and one with a revoked key, two fields, and a row in each table that refers to them.</summary>
    private async Task AddDataAsync(SqliteConnection connection, Guid user)
    {
        var (device, revoked) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        await InsertAsync(connection, "Devices", ("Id", device), ("UserId", user), ("Name", "Tractor"), ("KeyHash", $"key {device}"), ("LastSeenAt", 7));
        await InsertAsync(connection, "Devices", ("Id", revoked), ("UserId", user), ("Name", "Old"), ("KeyHash", $"key {revoked}"), ("RevokedAt", 8));
        await InsertAsync(connection, "Originals", ("Hash", $"hash {user}"), ("Size", 3), ("Format", "test"));
        var fields = new List<Guid>();
        foreach (var external in new[] { _north, Guid.NewGuid() })
        {
            var (field, first, second, receipt) = (Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());
            fields.Add(field);
            await InsertAsync(
                connection, "Fields", ("Id", field), ("UserId", user), ("ExternalId", external), ("CurrentVersionId", second), ("Name", $"Field of {user}"),
                ("Origin_Latitude", 47.123456789), ("Origin_Longitude", 8.5), ("IsPublic", 1), ("TrashedAt", external == _north ? null : 9),
                ("TrashedByDeviceId", external == _north ? null : revoked));
            await InsertAsync(connection, "Versions", ("Id", first), ("FieldId", field), ("Number", 1), ("DeviceId", device), ("Kind", "Upload"), ("OriginalHash", $"hash {user}"), ("State", "{}"));
            await InsertAsync(connection, "Versions", ("Id", second), ("FieldId", field), ("Number", 2), ("UserId", user), ("Kind", "Restore"), ("State", "{}"));
            await InsertAsync(connection, "Receipts", ("Id", receipt), ("FieldId", field), ("DeviceId", device), ("VersionId", first), ("CurrentVersionId", second), ("Kind", "Upload"));
            await InsertAsync(connection, "Conflicts", ("Id", Guid.CreateVersion7()), ("FieldId", field), ("VersionId", first), ("OtherVersionId", second), ("ReceiptId", receipt));
            await InsertAsync(connection, "DeviceBases", ("DeviceId", device), ("FieldId", field), ("SentStates", "[]"));
            await InsertAsync(connection, "DeviceReads", ("DeviceId", device), ("FieldId", field), ("ReadVersions", $$"""{"{{first}}":1}"""));
            await InsertAsync(connection, "Activities", ("Id", Guid.CreateVersion7()), ("UserId", user), ("FieldId", field), ("Time", 1), ("Kind", "Upload"), ("DeviceId", device), ("VersionId", first));
        }

        await InsertAsync(connection, "Activities", ("Id", Guid.CreateVersion7()), ("UserId", user), ("FieldId", fields[0]), ("Time", 2), ("Kind", "VersionRestored"));
        await InsertAsync(connection, "DismissedDuplicates", ("Id", Guid.CreateVersion7()), ("UserId", user), ("FieldId", fields[0]), ("OtherFieldId", fields[1]));
    }

    private async Task<SqliteConnection> OpenAsync()
    {
        var connection = new SqliteConnection($"Data Source={_context.DataFolder.DatabaseFile};Foreign Keys=True");
        await connection.OpenAsync(Cancellation);
        return connection;
    }

    /// <summary>Inserts a row as the schema has it now. Required columns without a given value get an empty one.</summary>
    private static async Task InsertAsync(SqliteConnection connection, string table, params (string Column, object? Value)[] values)
    {
        var row = values.ToDictionary(value => value.Column, value => value.Value is Guid id ? id.ToString("D").ToUpperInvariant() : value.Value);
        foreach (var column in await ReadAsync(connection, $"SELECT name || '|' || type FROM pragma_table_info('{table}') WHERE \"notnull\" = 1"))
        {
            var parts = column.Split('|');
            row.TryAdd(parts[0], parts[1] == "TEXT" ? string.Empty : 0);
        }

        await using var command = connection.CreateCommand();
        command.CommandText = $"INSERT INTO \"{table}\" ({string.Join(", ", row.Keys.Select(name => $"\"{name}\""))}) VALUES ({string.Join(", ", row.Keys.Select(name => $"${name}"))})";
        foreach (var (name, value) in row)
        {
            command.Parameters.AddWithValue($"${name}", value ?? DBNull.Value);
        }

        await command.ExecuteNonQueryAsync(Cancellation);
    }

    /// <summary>All rows of all tables, without the columns the migration changes.</summary>
    private static async Task<Dictionary<string, List<string>>> DumpAsync(SqliteConnection connection)
    {
        var dump = new Dictionary<string, List<string>>();
        foreach (var table in await ReadAsync(connection, "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite%' AND name NOT LIKE '\\_\\_EF%' ESCAPE '\\'"))
        {
            // The person of a version stays; the owner of the other tables becomes their farm. A later migration adds the names
            // of people (FRM-07).
            var columns = (await ReadAsync(connection, $"SELECT name FROM pragma_table_info('{table}') ORDER BY name"))
                .Where(column => table != "AspNetUsers" || column is not ("Name" or "NormalizedName"))
                .Where(column => !LaterColumns.Contains(column))
                .Where(column => table == "Versions" || !ChangedColumns.Contains(column));
            dump[table] = await ReadAsync(connection, $"SELECT {string.Join(" || '|' || ", columns.Select(column => $"quote(\"{column}\")"))} AS line FROM \"{table}\" ORDER BY line");
        }

        return dump;
    }

    private static async Task<Dictionary<string, Guid>> OwnersAsync(SqliteConnection connection, string sql)
    {
        var owners = new Dictionary<string, Guid>();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await using var reader = await command.ExecuteReaderAsync(Cancellation);
        while (await reader.ReadAsync(Cancellation))
        {
            owners.Add(reader.GetString(0), Guid.Parse(reader.GetString(1)));
        }

        return owners;
    }

    private static async Task<List<string>> ReadAsync(SqliteConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await using var reader = await command.ExecuteReaderAsync(Cancellation);
        var values = new List<string>();
        while (await reader.ReadAsync(Cancellation))
        {
            values.Add(Convert.ToString(reader.GetValue(0), CultureInfo.InvariantCulture)!);
        }

        return values;
    }
}
