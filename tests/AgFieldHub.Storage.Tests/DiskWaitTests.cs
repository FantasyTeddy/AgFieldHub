using System.Data.Common;
using System.Text;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;
using AgFieldHub.Storage.Maintenance;
using AgFieldHub.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Storage.Tests;

/// <summary>
/// Which writes wait until they are on the disk. On the SD card of a Raspberry Pi, each such wait takes long and holds up all
/// other requests (NFR-03). What a client was told is saved must be safe (NFR-02); what the server only notes need not be.
/// </summary>
public sealed class DiskWaitTests : IAsyncLifetime
{
    private const long Normal = 1;
    private const long Full = 2;

    private readonly RecordCommits _commits = new();
    private StorageTestContext _context = null!;
    private Device _device = null!;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _context = await StorageTestContext.CreateAsync(services => services
            .AddSingleton<IInterceptor>(_commits)
            .AddSingleton<IFormatWriter, TestWriter>());
        _device = await _context.AddDeviceAsync(await _context.AddUserAsync());
        _commits.Levels.Clear();
        _commits.UpdateLevels.Clear();
    }

    public ValueTask DisposeAsync() => _context.DisposeAsync();

    [Fact]
    [Requirement("NFR-02")]
    public async Task An_upload_waits_for_the_disk_also_after_quick_writes_on_the_same_connection()
    {
        var field = Guid.NewGuid();
        await UploadAsync(field, "First");
        await ContactAsync();
        await ReadAsync(field);
        await UploadAsync(field, "Second");

        Assert.Equal([Full, Normal, Full], _commits.Levels);
    }

    [Fact]
    public async Task The_contact_of_a_device_does_not_wait_for_the_disk()
    {
        await ContactAsync();

        Assert.Equal([Normal], _commits.UpdateLevels);
        await using var scope = _context.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
        Assert.NotNull(await db.Devices.Where(device => device.Id == _device.Id).Select(device => device.LastSeenAt).SingleAsync(Cancellation));
        Assert.Equal(Full, await LevelAsync(db));
    }

    [Fact]
    public async Task Requests_leave_the_log_to_the_checkpoint_which_moves_all_of_it()
    {
        // Other tests close all unused connections, and SQLite empties and deletes the log with the last one.
        await using var open = new SqliteConnection(
            new SqliteConnectionStringBuilder { DataSource = _context.DataFolder.DatabaseFile, Pooling = false }.ToString());
        await open.OpenAsync(Cancellation);
        ReadTables(open);

        // More than the 1000 pages after which SQLite would make a checkpoint within a request.
        var text = new string('x', 100_000);
        for (var number = 0; number < 25; number++)
        {
            await UploadAsync(Guid.NewGuid(), $"{number}{text}");
        }

        var log = new FileInfo(_context.DataFolder.DatabaseFile + "-wal");
        Assert.True(log.Length > 1200 * 4096, $"The log has {log.Length} bytes.");

        var checkpoint = new DatabaseCheckpoint(_context.DataFolder);
        Assert.True(checkpoint.Run());
        Assert.True(checkpoint.Run());

        // The next write starts the log from its beginning, so it does not grow.
        log.Refresh();
        var before = log.Length;
        await UploadAsync(Guid.NewGuid(), "small");
        log.Refresh();
        Assert.Equal(before, log.Length);
    }

    [Fact]
    public async Task A_checkpoint_neither_waits_for_a_running_write_nor_disturbs_it()
    {
        var field = Guid.NewGuid();
        await UploadAsync(field, "First");
        await using var scope = _context.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IFieldStore>();
        await using (var transaction = await store.BeginTransactionAsync(Cancellation))
        {
            var stored = await store.FindFieldAsync(_device.UserId, field, Cancellation);
            stored!.Name = "Changed";
            await store.SaveChangesAsync(Cancellation);

            new DatabaseCheckpoint(_context.DataFolder).Run();

            await transaction.CommitAsync(Cancellation);
        }

        await using var other = _context.CreateScope();
        var found = await other.ServiceProvider.GetRequiredService<IFieldStore>().FindFieldAsync(_device.UserId, field, Cancellation);
        Assert.Equal("Changed", found!.Name);
    }

    private async Task UploadAsync(Guid field, string content)
    {
        await using var scope = _context.CreateScope();
        await scope.ServiceProvider.GetRequiredService<FieldOperations>().StoreUploadAsync(
            _device, field, Encoding.UTF8.GetBytes(content), StorageTestContext.TestFormat.Name, "test-connector", Cancellation);
    }

    private async Task ReadAsync(Guid field)
    {
        await using var scope = _context.CreateScope();
        Assert.NotNull(await scope.ServiceProvider.GetRequiredService<FieldOperations>()
            .GetFieldAsync(_device, field, StorageTestContext.TestFormat.Name, Cancellation));
    }

    private async Task ContactAsync()
    {
        await using var scope = _context.CreateScope();
        await scope.ServiceProvider.GetRequiredService<DeviceOperations>().RecordContactAsync(_device, Cancellation);
    }

    private static async Task<long> LevelAsync(AgFieldHubDbContext db)
    {
        await db.Database.OpenConnectionAsync(Cancellation);
        try
        {
            return ReadLevel(db.Database.GetDbConnection());
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    private static void ReadTables(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master;";
        command.ExecuteScalar();
    }

    private static long ReadLevel(DbConnection connection)
    {
        using var command = ((SqliteConnection)connection).CreateCommand();
        command.CommandText = "PRAGMA synchronous;";
        return (long)command.ExecuteScalar()!;
    }

    /// <summary>Notes how safe each committed transaction and each update without one is: the SQLite setting "synchronous".</summary>
    private sealed class RecordCommits : DbCommandInterceptor, IDbTransactionInterceptor
    {
        public List<long> Levels { get; } = [];

        public List<long> UpdateLevels { get; } = [];

        public Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
        {
            Levels.Add(ReadLevel(eventData.Context!.Database.GetDbConnection()));
            return Task.CompletedTask;
        }

        public override ValueTask<int> NonQueryExecutedAsync(
            DbCommand command, CommandExecutedEventData eventData, int result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.StartsWith("UPDATE", StringComparison.Ordinal))
            {
                UpdateLevels.Add(ReadLevel(command.Connection!));
            }

            return ValueTask.FromResult(result);
        }
    }

    private sealed class TestWriter : IFormatWriter
    {
        public string Format => StorageTestContext.TestFormat.Name;

        public byte[] WriteField(FieldSnapshot field) => Encoding.UTF8.GetBytes(field.State.Name);

        public byte[] WriteFieldList(IReadOnlyList<FieldSummary> fields) => [];
    }
}
