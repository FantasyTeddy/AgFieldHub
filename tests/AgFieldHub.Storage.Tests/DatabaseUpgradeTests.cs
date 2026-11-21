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
        var userId = await _context.AddUserAsync();

        await _context.InitializeAsync();

        Assert.Equal(await KnownMigrationsAsync(), await AppliedMigrationsAsync());
        var backup = Assert.Single(Directory.GetFiles(_context.DataFolder.BackupsFolder));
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

    [Fact]
    public async Task A_failing_migration_stops_the_start_and_leaves_the_database_as_it_was()
    {
        _context = await StorageTestContext.CreateAsync(
            services => services.ConfigureDbContext<AgFieldHubDbContext>(options =>
                options.ReplaceService<IMigrationsAssembly, MigrationsWithAFailingOne>()),
            initialize: false);
        var previous = await MigrateToPreviousAsync();
        var userId = await _context.AddUserAsync();

        var exception = await Assert.ThrowsAsync<DatabaseUpgradeException>(_context.InitializeAsync);

        Assert.Contains("left as it was before", exception.Message, StringComparison.Ordinal);
        var backup = Assert.Single(Directory.GetFiles(_context.DataFolder.BackupsFolder));
        Assert.Contains(backup, exception.Message, StringComparison.Ordinal);

        // The real migration that ran before the failing one is undone too.
        var applied = await AppliedMigrationsAsync();
        Assert.Equal(previous, applied[^1]);
        Assert.Equal((await KnownMigrationsAsync()).Count - 1, applied.Count);
        Assert.False(File.Exists(AsidePath));
        Assert.True(await UserExistsAsync(userId));
    }

    [Fact]
    public async Task A_database_of_a_newer_version_is_refused_without_changes()
    {
        _context = await StorageTestContext.CreateAsync();
        await ExecuteAsync("INSERT INTO __EFMigrationsHistory (MigrationId, ProductVersion) VALUES ('29991231235959_FromTheFuture', '99.0.0')");

        var exception = await Assert.ThrowsAsync<DatabaseUpgradeException>(_context.InitializeAsync);

        Assert.Contains("newer version of AgFieldHub", exception.Message, StringComparison.Ordinal);
        Assert.Contains("29991231235959_FromTheFuture", await AppliedMigrationsAsync());
        Assert.False(Directory.Exists(_context.DataFolder.BackupsFolder));
    }

    [Fact]
    public async Task After_an_interrupted_migration_the_copied_database_is_put_back_and_migrated_again()
    {
        _context = await StorageTestContext.CreateAsync(initialize: false);
        await MigrateToPreviousAsync();
        var userId = await _context.AddUserAsync();
        SqliteConnection.ClearAllPools();
        File.Copy(_context.DataFolder.DatabaseFile, AsidePath);

        // The interrupted migration had already changed the database.
        var lostUser = await _context.AddUserAsync();
        SqliteConnection.ClearAllPools();

        await _context.InitializeAsync();

        Assert.Equal(await KnownMigrationsAsync(), await AppliedMigrationsAsync());
        Assert.True(await UserExistsAsync(userId));
        Assert.False(await UserExistsAsync(lostUser));
        Assert.False(File.Exists(AsidePath));
    }

    private string AsidePath => _context.DataFolder.DatabaseFile + ".before-upgrade";

    /// <summary>Brings a new database to the second-last migration, as an older version left it, and returns that migration.</summary>
    private async Task<string> MigrateToPreviousAsync()
    {
        _context.DataFolder.Create();
        var previous = (await KnownMigrationsAsync())[^2];
        await using var scope = _context.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
        await db.GetService<IMigrator>().MigrateAsync(previous, Cancellation);
        return previous;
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

    private async Task<bool> UserExistsAsync(Guid id)
    {
        await using var scope = _context.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>().Users.AnyAsync(user => user.Id == id, Cancellation);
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
}
