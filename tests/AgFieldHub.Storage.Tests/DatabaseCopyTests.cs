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
        BackupWriter.CopyDatabase(source, copy);
        await release;

        using var check = Open(copy);
        using var count = check.CreateCommand();
        count.CommandText = "SELECT COUNT(*) FROM Fields";
        Assert.Equal(2L, count.ExecuteScalar());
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
