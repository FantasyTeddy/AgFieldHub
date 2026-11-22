using AgFieldHub.Core.Domain;

namespace AgFieldHub.Core.Ports;

/// <summary>The daily backups, as the admin area sees them (OPS-03).</summary>
public interface IBackups
{
    BackupStatus GetStatus();

    /// <summary>
    /// Starts a backup in the background, by the same rules as the daily one: it counts as the backup of its day. Returns
    /// false if a backup is being made already.
    /// </summary>
    bool Start();
}
