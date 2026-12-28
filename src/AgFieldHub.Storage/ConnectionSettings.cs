using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace AgFieldHub.Storage;

/// <summary>
/// The SQLite settings of every connection (architecture, section 2.5). They belong to the connection, not to the database,
/// and connections are reused, so they are set each time one is opened.
/// </summary>
internal sealed class ConnectionSettings : DbConnectionInterceptor
{
    public static readonly ConnectionSettings Instance = new();

    // FULL: a committed write is on the disk, also after a power loss.
    // No automatic checkpoints: they would run within a request, which on an SD card can take seconds while all other writes
    // wait. DatabaseCheckpoint does this work in the background.
    private const string Settings = "PRAGMA synchronous=FULL; PRAGMA wal_autocheckpoint=0;";

    /// <summary>
    /// Opens the connection for a write that need not wait until it is on the disk. A power loss within the next seconds can
    /// undo it, but never damages the database. The setting ends when the connection is closed; the caller closes it.
    /// </summary>
    public static async Task OpenForQuickWriteAsync(DbContext db, CancellationToken cancellationToken)
    {
        await db.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            await db.Database.ExecuteSqlRawAsync("PRAGMA synchronous=NORMAL;", cancellationToken);
        }
        catch
        {
            await db.Database.CloseConnectionAsync();
            throw;
        }
    }

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        using var command = connection.CreateCommand();
        command.CommandText = Settings;
        command.ExecuteNonQuery();
    }

    public override async Task ConnectionOpenedAsync(
        DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = Settings;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
