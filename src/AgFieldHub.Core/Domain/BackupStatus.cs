namespace AgFieldHub.Core.Domain;

/// <summary>
/// The state of the daily backups, for the admin area (OPS-03, architecture 6.3): the newest backup, what the backup folder
/// holds, a backup in progress, and failures since the newest backup.
/// </summary>
/// <param name="LastBackupAt">When the newest backup of the backup folder was made; null if there is none.</param>
/// <param name="Kept">The number of backups in the folder, including those made before updates.</param>
/// <param name="TotalBytes">Their size together.</param>
/// <param name="Folder">The backup folder on the server.</param>
/// <param name="Running">Whether a backup is being made now.</param>
/// <param name="FailedAt">When the last failed backup was tried, if one failed since this server started.</param>
/// <param name="FailureReason">Why it failed.</param>
/// <param name="FailuresInARow">How many backups failed since the last successful one, since this server started.</param>
public sealed record BackupStatus(
    DateTimeOffset? LastBackupAt,
    int Kept,
    long TotalBytes,
    string Folder,
    bool Running,
    DateTimeOffset? FailedAt,
    string? FailureReason,
    int FailuresInARow)
{
    /// <summary>
    /// Backups older than this need attention (user's choice, M4): one missed daily run plus a margin, so that a server
    /// that was off for a night does not warn.
    /// </summary>
    public static readonly TimeSpan OldAfter = TimeSpan.FromDays(2);

    /// <summary>What needs the admin's attention, if anything.</summary>
    public BackupProblem Problem(DateTimeOffset now) =>
        FailuresInARow > 0 ? BackupProblem.Failed
        : LastBackupAt is { } last && now - last > OldAfter ? BackupProblem.Old
        : BackupProblem.None;
}

/// <summary>What is wrong with the backups.</summary>
public enum BackupProblem
{
    /// <summary>
    /// Nothing. Also when there is no backup yet: the first one is made a minute after the start, and a failure of it is
    /// reported.
    /// </summary>
    None,

    /// <summary>The last backup failed.</summary>
    Failed,

    /// <summary>The newest backup is older than <see cref="BackupStatus.OldAfter"/>.</summary>
    Old,
}
