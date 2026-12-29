using AgFieldHub.Storage.Maintenance;
using Microsoft.Data.Sqlite;

namespace AgFieldHub.Storage.Tests;

/// <summary>The copy of the database in a backup (OPS-03), made with SQLite's online backup while the server runs.</summary>
public sealed class DatabaseCopyTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "agfieldhub-tests", Guid.NewGuid().ToString("N"));

    public DatabaseCopyTests() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_folder, recursive: true);
    }

    /// <summary>
    /// Another connection may hold the database for a moment, as the server's writes and checkpoints do. The copy waits for
    /// it instead of failing with "database is locked": the cause of a backup that failed during uploads.
    /// </summary>
    [Fact]
    public async Task The_copy_waits_for_a_lock_held_for_a_moment()
    {
        var source = Path.Combine(_folder, "agfieldhub.db");
        Execute(source, "PRAGMA journal_mode=WAL; CREATE TABLE Fields (Name TEXT); INSERT INTO Fields VALUES ('North');");
        using var holder = Open(source);
        Run(holder, "PRAGMA locking_mode=EXCLUSIVE; BEGIN EXCLUSIVE; INSERT INTO Fields VALUES ('South');");
        var release = Task.Run(async () =>
        {
            await Task.Delay(TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken);
            Run(holder, "COMMIT;");
            holder.Close();
        }, TestContext.Current.CancellationToken);

        var copy = Path.Combine(_folder, "copy.db");
        BackupWriter.CopyDatabase(source, copy, cancellationToken: TestContext.Current.CancellationToken);
        await release;

        using var check = Open(copy);
        using var count = check.CreateCommand();
        count.CommandText = "SELECT COUNT(*) FROM Fields";
        Assert.Equal(2L, count.ExecuteScalar());
    }

    /// <summary>
    /// The copy is made in portions, with pauses for the server's requests. What the server writes between two portions is not
    /// in the copy, and does not make it start over, which would never end while devices upload.
    /// </summary>
    [Fact]
    public void The_copy_has_the_state_at_its_start_while_others_keep_writing()
    {
        var source = Path.Combine(_folder, "agfieldhub.db");
        Execute(source, "PRAGMA journal_mode=WAL; CREATE TABLE Pairs (First BLOB, Second INTEGER);");
        Execute(source, "WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 2000) INSERT INTO Pairs SELECT randomblob(6000), 1 FROM n;");
        using var writer = Open(source);
        var pace = new WritingPace(writer);

        var copy = Path.Combine(_folder, "copy.db");
        BackupWriter.CopyDatabase(source, copy, pace, TestContext.Current.CancellationToken);

        Assert.InRange(pace.Writes, 2, WritingPace.MaximumWrites - 1);
        using var check = Open(copy);
        using var command = check.CreateCommand();
        command.CommandText = "SELECT COUNT(*) || ' ' || MIN(Second) || ' ' || MAX(Second) || ' ' || (SELECT * FROM pragma_integrity_check) FROM Pairs";
        Assert.Equal("2000 1 1 ok", command.ExecuteScalar());
    }

    /// <summary>
    /// Writes to the source after each portion of the copy. Every row changes in one step, so a mixture of two states shows.
    /// </summary>
    private sealed class WritingPace(SqliteConnection writer) : DiskPace(considerate: true)
    {
        /// <summary>Several times the portions of the database. A copy that starts over with each write reaches it, and then ends.</summary>
        public const int MaximumWrites = 100;

        public int Writes { get; private set; }

        public override void AfterWriting(FileStream stream, long bytes)
        {
            base.AfterWriting(stream, bytes);
            if (Writes < MaximumWrites)
            {
                Run(writer, "BEGIN IMMEDIATE; UPDATE Pairs SET Second = Second + 1; COMMIT;");
                Writes++;
            }
        }
    }

    private static SqliteConnection Open(string path)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        connection.Open();
        return connection;
    }

    private static void Execute(string path, string sql)
    {
        using var connection = Open(path);
        Run(connection, sql);
    }

    private static void Run(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
