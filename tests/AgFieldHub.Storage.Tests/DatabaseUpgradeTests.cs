using System.Data.Common;
using System.Reflection;
using AgFieldHub.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Internal;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Storage.Tests;

/// <summary>Migrating the database on start, with a backup first and the old file put back on failure (OPS-05).</summary>
[Requirement("OPS-05")]
public sealed class DatabaseUpgradeTests : IAsyncLifetime
{
    private StorageTestContext _context = null!;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        if (_context is not null)
        {
            await _context.DisposeAsync();
        }
    }

    [Fact]
    public async Task A_database_of_an_older_version_is_backed_up_and_migrated()
    {
        _context = await StorageTestContext.CreateAsync(initialize: false);
        var previous = await MigrateToPreviousAsync();
        var userId = await AddUserAsync();

        await _context.InitializeAsync();

        Assert.Equal(await KnownMigrationsAsync(), await AppliedMigrationsAsync());
        var backup = Assert.Single(Directory.GetFiles(_context.DataFolder.BackupsFolder));
        Assert.EndsWith("-before-update.zip", backup, StringComparison.Ordinal);
        Assert.Contains($"\"migration\": \"{previous}\"", await ReadDescriptionAsync(backup), StringComparison.Ordinal);
        Assert.False(File.Exists(AsidePath));
        Assert.True(await UserExistsAsync(userId));
    }

    [Fact]
    public async Task A_new_database_is_created_without_a_backup()
    {
        _context = await StorageTestContext.CreateAsync(initialize: false);

        await _context.InitializeAsync();

        Assert.Equal(await KnownMigrationsAsync(), await AppliedMigrationsAsync());
        Assert.False(Directory.Exists(_context.DataFolder.BackupsFolder) && Directory.EnumerateFiles(_context.DataFolder.BackupsFolder).Any());
    }

    /// <summary>
    /// Some migrations rebuild a table, for which SQLite must leave the transaction. An interruption there, for example by a
    /// power loss, leaves a migration half done, which could not be continued.
    /// </summary>
    [Fact]
    public async Task An_interrupted_first_start_is_started_over()
    {
        var commands = new Interruption();
        _context = await StorageTestContext.CreateAsync(services => services.AddSingleton<IInterceptor>(commands));
        await _context.DisposeAsync();
        var points = commands.Seen.Index()
            .Where(command => command.Item.Contains("foreign_keys", StringComparison.Ordinal))
            .SelectMany(command => new[] { command.Index, command.Index + 1 })
            .ToList();
        Assert.NotEmpty(points);

        foreach (var point in points)
        {
            var interruption = new Interruption { At = point };
            _context = await StorageTestContext.CreateAsync(services => services.AddSingleton<IInterceptor>(interruption), initialize: false);
            await Assert.ThrowsAsync<OperationCanceledException>(_context.InitializeAsync);
            SqliteConnection.ClearAllPools();
            interruption.At = null;

            await _context.InitializeAsync();

            Assert.Equal(await KnownMigrationsAsync(), await AppliedMigrationsAsync());
            Assert.False(File.Exists(CreatingPath));
            await _context.DisposeAsync();
        }
    }

    [Fact]
    public async Task A_database_with_an_account_is_kept_even_if_the_mark_of_its_creation_is_left()
    {
        _context = await StorageTestContext.CreateAsync();
        var userId = await AddUserAsync();
        SqliteConnection.ClearAllPools();
        await File.WriteAllTextAsync(CreatingPath, string.Empty, Cancellation);

        await _context.InitializeAsync();

        Assert.True(await UserExistsAsync(userId));
        Assert.False(File.Exists(CreatingPath));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_database_that_another_AgFieldHub_is_creating_is_left_alone(bool marked)
    {
        _context = await StorageTestContext.CreateAsync(initialize: false);
        _context.DataFolder.Create();
        if (marked)
        {
            await File.WriteAllTextAsync(CreatingPath, string.Empty, Cancellation);
        }

        using var other = new Maintenance.InstanceLock(new DataFolder(_context.DataFolder.Path));
        Assert.True(other.TryAcquire());

        var exception = await Assert.ThrowsAsync<StorageStartException>(_context.InitializeAsync);

        Assert.Contains("is just being created", exception.Message, StringComparison.Ordinal);
        Assert.Equal(marked, File.Exists(CreatingPath));
    }

    [Fact]
    public async Task A_failing_migration_stops_the_start_and_leaves_the_database_as_it_was()
    {
        _context = await StorageTestContext.CreateAsync(
            services => services.ConfigureDbContext<AgFieldHubDbContext>(options =>
                options.ReplaceService<IMigrationsAssembly, MigrationsWithAFailingOne>()),
            initialize: false);
        var previous = await MigrateToPreviousAsync();
        var userId = await AddUserAsync();

        var exception = await Assert.ThrowsAsync<StorageStartException>(_context.InitializeAsync);

        Assert.Contains("left as it was before", exception.Message, StringComparison.Ordinal);
        var backup = Assert.Single(Directory.GetFiles(_context.DataFolder.BackupsFolder));
        Assert.Contains(backup, exception.Message, StringComparison.Ordinal);

        // The real migrations that ran before the failing one are undone too.
        var applied = await AppliedMigrationsAsync();
        Assert.Equal(previous, applied[^1]);
        Assert.Equal((await KnownMigrationsAsync()).TakeWhile(id => id != previous).Append(previous), applied);
        Assert.False(File.Exists(AsidePath));
        Assert.True(await UserExistsAsync(userId));
    }

    [Fact]
    public async Task A_database_of_a_newer_version_is_refused_without_changes()
    {
        _context = await StorageTestContext.CreateAsync();
        await ExecuteAsync("INSERT INTO __EFMigrationsHistory (MigrationId, ProductVersion) VALUES ('29991231235959_FromTheFuture', '99.0.0')");

        var exception = await Assert.ThrowsAsync<StorageStartException>(_context.InitializeAsync);

        Assert.Contains("newer version of AgFieldHub", exception.Message, StringComparison.Ordinal);
        Assert.Contains("29991231235959_FromTheFuture", await AppliedMigrationsAsync());
        Assert.False(Directory.Exists(_context.DataFolder.BackupsFolder));
    }

    [Fact]
    public async Task After_an_interrupted_migration_the_copied_database_is_put_back_and_migrated_again()
    {
        _context = await StorageTestContext.CreateAsync(initialize: false);
        await MigrateToPreviousAsync();
        var userId = await AddUserAsync();
        SqliteConnection.ClearAllPools();
        File.Copy(_context.DataFolder.DatabaseFile, AsidePath);

        // The interrupted migration had already changed the database.
        var lostUser = await AddUserAsync();
        SqliteConnection.ClearAllPools();

        await _context.InitializeAsync();

        Assert.Equal(await KnownMigrationsAsync(), await AppliedMigrationsAsync());
        Assert.True(await UserExistsAsync(userId));
        Assert.False(await UserExistsAsync(lostUser));
        Assert.False(File.Exists(AsidePath));
    }

    /// <summary>
    /// A restored database, or one put back after an interruption, is not in the mode with a write-ahead log. An upgrade that is
    /// killed then leaves a rollback journal, which SQLite would apply to the database that is put back: it no longer starts, or is
    /// destroyed.
    /// </summary>
    [Fact]
    public async Task The_journal_of_an_interrupted_migration_is_not_applied_to_the_database_that_is_put_back()
    {
        _context = await StorageTestContext.CreateAsync(initialize: false);
        await MigrateToPreviousAsync();
        var userId = await AddUserAsync();
        SqliteConnection.ClearAllPools();
        var database = _context.DataFolder.DatabaseFile;
        await ExecuteAsync("PRAGMA journal_mode=DELETE");
        File.Copy(database, AsidePath);

        // The migration completed one part, and was killed in the next, with some of its changes on the disk.
        await ExecuteAsync("CREATE TABLE Part (Id INTEGER PRIMARY KEY, Data BLOB); WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 500) INSERT INTO Part SELECT i, randomblob(3000) FROM n;");
        await using (var connection = Open())
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "PRAGMA cache_size=5; BEGIN IMMEDIATE; UPDATE AspNetUsers SET UnitSystem = 'Imperial'; DROP TABLE Devices; UPDATE Part SET Data = randomblob(3000);";
            await command.ExecuteNonQueryAsync(Cancellation);
            File.Copy(database, database + ".killed");
            File.Copy(database + "-journal", database + ".killed-journal");
        }

        File.Move(database + ".killed", database, overwrite: true);
        File.Move(database + ".killed-journal", database + "-journal", overwrite: true);

        await _context.InitializeAsync();

        Assert.Equal(await KnownMigrationsAsync(), await AppliedMigrationsAsync());
        Assert.True(await UserExistsAsync(userId));
        await using var check = Open();
        await using var integrity = check.CreateCommand();
        integrity.CommandText = "PRAGMA integrity_check";
        Assert.Equal("ok", await integrity.ExecuteScalarAsync(Cancellation));
    }

    [Fact]
    public async Task An_interrupted_copy_aside_is_never_put_back_and_is_removed()
    {
        _context = await StorageTestContext.CreateAsync(initialize: false);
        await MigrateToPreviousAsync();
        var userId = await AddUserAsync();
        SqliteConnection.ClearAllPools();

        // A power loss while the database was copied aside left an incomplete copy and its journal.
        await File.WriteAllTextAsync(AsidePath + ".copying", "SQLite format 3 and then nothing", Cancellation);
        await File.WriteAllTextAsync(AsidePath + ".copying-journal", "partial", Cancellation);

        await _context.InitializeAsync();

        Assert.True(await UserExistsAsync(userId));
        Assert.Equal(await KnownMigrationsAsync(), await AppliedMigrationsAsync());
        Assert.Empty(Directory.GetFiles(_context.DataFolder.Path, "*.copying*"));
        Assert.False(File.Exists(AsidePath));
    }

    [Fact]
    public async Task A_database_that_needs_an_update_is_not_migrated_while_another_AgFieldHub_uses_the_folder()
    {
        _context = await StorageTestContext.CreateAsync(initialize: false);
        var previous = await MigrateToPreviousAsync();

        // A running server holds the instance lock of the data folder.
        using var server = new Maintenance.InstanceLock(new DataFolder(_context.DataFolder.Path));
        Assert.True(server.TryAcquire());

        var exception = await Assert.ThrowsAsync<StorageStartException>(_context.InitializeAsync);

        Assert.Contains("AgFieldHub is running", exception.Message, StringComparison.Ordinal);
        Assert.Equal(previous, (await AppliedMigrationsAsync())[^1]);
        Assert.False(Directory.Exists(_context.DataFolder.BackupsFolder));
    }

    [Fact]
    public async Task A_database_copied_aside_is_not_put_back_while_another_AgFieldHub_uses_the_folder()
    {
        _context = await StorageTestContext.CreateAsync(initialize: false);
        await MigrateToPreviousAsync();
        var userId = await AddUserAsync();
        SqliteConnection.ClearAllPools();
        await File.WriteAllTextAsync(AsidePath, "the copy of a migration that is running now", Cancellation);
        using var server = new Maintenance.InstanceLock(new DataFolder(_context.DataFolder.Path));
        Assert.True(server.TryAcquire());

        await Assert.ThrowsAsync<StorageStartException>(_context.InitializeAsync);

        Assert.True(File.Exists(AsidePath));
        Assert.True(await UserExistsAsync(userId));
    }

    [Fact]
    public async Task A_data_folder_with_an_unfinished_restore_is_refused()
    {
        _context = await StorageTestContext.CreateAsync(initialize: false);
        Directory.CreateDirectory(Path.Combine(_context.DataFolder.Path, "restore-in-progress"));

        var exception = await Assert.ThrowsAsync<StorageStartException>(_context.InitializeAsync);

        Assert.Contains("restore", exception.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(_context.DataFolder.DatabaseFile));
    }

    /// <summary>
    /// The last migration of version 0.9. The next one, for farms, rebuilds tables outside of a transaction, so an upgrade that
    /// fails after it must put the copy of the database back.
    /// </summary>
    private const string PreviousMigration = "20261228145154_DeviceReads";

    private string AsidePath => _context.DataFolder.DatabaseFile + ".before-upgrade";

    private string CreatingPath => _context.DataFolder.DatabaseFile + ".creating";

    /// <summary>Brings a new database to <see cref="PreviousMigration"/>, as version 0.9 left it, and returns that migration.</summary>
    private async Task<string> MigrateToPreviousAsync()
    {
        _context.DataFolder.Create();
        await using var scope = _context.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
        await db.GetService<IMigrator>().MigrateAsync(PreviousMigration, Cancellation);
        return PreviousMigration;
    }

    private async Task<List<string>> KnownMigrationsAsync()
    {
        await using var scope = _context.CreateScope();
        return [.. scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>().Database.GetMigrations().Where(id => !id.Contains("Failing", StringComparison.Ordinal))];
    }

    /// <summary>The applied migrations, read with a plain connection so that no migration service is involved.</summary>
    private async Task<List<string>> AppliedMigrationsAsync()
    {
        await using var connection = Open();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT MigrationId FROM __EFMigrationsHistory ORDER BY MigrationId";
        await using var reader = await command.ExecuteReaderAsync(Cancellation);
        var result = new List<string>();
        while (await reader.ReadAsync(Cancellation))
        {
            result.Add(reader.GetString(0));
        }

        return result;
    }

    /// <summary>
    /// Adds a user with plain SQL, which works with the schema of every version. The model of this version may have columns
    /// that an older database does not have yet.
    /// </summary>
    private async Task<Guid> AddUserAsync()
    {
        var id = Guid.CreateVersion7();
        await ExecuteAsync($"INSERT INTO AspNetUsers (Id, AccessFailedCount, EmailConfirmed, LockoutEnabled, PhoneNumberConfirmed, TwoFactorEnabled, UnitSystem, ColorScheme) VALUES ('{id.ToString().ToUpperInvariant()}', 0, 0, 0, 0, 0, 'Metric', 'Auto')");
        return id;
    }

    private async Task<bool> UserExistsAsync(Guid id)
    {
        await using var connection = Open();
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) FROM AspNetUsers WHERE Id = '{id.ToString().ToUpperInvariant()}'";
        return (long)(await command.ExecuteScalarAsync(Cancellation))! == 1;
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = Open();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(Cancellation);
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = _context.DataFolder.DatabaseFile, Pooling = false }.ToString());
        connection.Open();
        return connection;
    }

    private static async Task<string> ReadDescriptionAsync(string backup)
    {
        await using var zip = await System.IO.Compression.ZipFile.OpenReadAsync(backup, Cancellation);
        await using var stream = await zip.GetEntry("backup.json")!.OpenAsync(Cancellation);
        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync(Cancellation);
    }

    /// <summary>The real migrations, followed by one that fails, as a faulty update would.</summary>
#pragma warning disable EF1001 // MigrationsAssembly is internal to EF Core; only used to inject a failing migration.
    private sealed class MigrationsWithAFailingOne(
        ICurrentDbContext currentContext,
        IDbContextOptions options,
        IMigrationsIdGenerator idGenerator,
        IDiagnosticsLogger<DbLoggerCategory.Migrations> logger)
        : MigrationsAssembly(currentContext, options, idGenerator, logger)
    {
        public override IReadOnlyDictionary<string, TypeInfo> Migrations =>
            new SortedDictionary<string, TypeInfo>(base.Migrations.ToDictionary(), StringComparer.Ordinal)
            {
                ["29991231235959_Failing"] = typeof(FailingMigration).GetTypeInfo(),
            };
    }
#pragma warning restore EF1001

    private sealed class FailingMigration : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder) =>
            migrationBuilder.Sql("INSERT INTO TableThatDoesNotExist VALUES (1)");
    }

    /// <summary>Records the database commands, and stops before one of them as if AgFieldHub ended there.</summary>
    private sealed class Interruption : DbCommandInterceptor
    {
        public List<string> Seen { get; } = [];

        public int? At { get; set; }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default) =>
            Next(command, result);

        public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<object> result, CancellationToken cancellationToken = default) =>
            Next(command, result);

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default) =>
            Next(command, result);

        private ValueTask<T> Next<T>(DbCommand command, T result)
        {
            if (Seen.Count == At)
            {
                throw new OperationCanceledException();
            }

            Seen.Add(command.CommandText);
            return ValueTask.FromResult(result);
        }
    }
}
