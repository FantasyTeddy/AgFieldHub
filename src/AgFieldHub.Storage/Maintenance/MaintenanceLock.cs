namespace AgFieldHub.Storage.Maintenance;

/// <summary>
/// Keeps backups, the file cleanup and database migrations from running at the same time (architecture, section 6.4), also
/// when one of them runs as a management command in another process. The lock is a file in the data folder that is held
/// open exclusively.
/// </summary>
public sealed class MaintenanceLock(DataFolder dataFolder, TimeProvider time)
{
    private static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(1);

    /// <summary>Waits until no other backup, cleanup or migration runs, and returns the held lock.</summary>
    public async Task<IDisposable> AcquireAsync(CancellationToken cancellationToken)
    {
        var path = Path.Combine(dataFolder.Path, "maintenance.lock");
        while (true)
        {
            if (LockFile.TryOpen(path) is { } held)
            {
                return held;
            }

            await Task.Delay(RetryInterval, time, cancellationToken);
        }
    }
}
