using Microsoft.Data.Sqlite;

namespace AgFieldHub.Storage.Maintenance;

/// <summary>
/// Moves the content of SQLite's write-ahead log into the database file (a checkpoint), so that the log does not grow without
/// end. Reads and writes continue meanwhile (architecture, section 2.5).
/// </summary>
public sealed class DatabaseCheckpoint(DataFolder dataFolder)
{
    /// <summary>
    /// Moves what no running read still needs in the log. Does nothing if the log has nothing new. Returns false if parts of
    /// the log are left for the next run.
    /// </summary>
    public bool Run()
    {
        using var connection = new SqliteConnection(
            new SqliteConnectionStringBuilder { DataSource = dataFolder.DatabaseFile, Mode = SqliteOpenMode.ReadWrite }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();

        // PASSIVE never waits for others and never makes them wait.
        command.CommandText = "PRAGMA synchronous=NORMAL; PRAGMA wal_autocheckpoint=0; PRAGMA wal_checkpoint(PASSIVE);";
        using var reader = command.ExecuteReader();
        do
        {
            // The checkpoint's row: whether it was blocked, the pages in the log, and the pages moved.
            if (reader.FieldCount == 3 && reader.Read())
            {
                return reader.GetInt64(0) == 0 && reader.GetInt64(1) == reader.GetInt64(2);
            }
        }
        while (reader.NextResult());

        return false;
    }
}
