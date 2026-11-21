namespace AgFieldHub.Storage.Maintenance;

/// <summary>
/// Keeps backups and the file cleanup from running at the same time (architecture, section 6.4), also when one of them
/// runs as a management command in another process. The lock is a file in the data folder that is held open exclusively.
/// </summary>
public sealed class MaintenanceLock(DataFolder dataFolder, TimeProvider time)
{
    private static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(1);

    private string FilePath => Path.Combine(dataFolder.Path, "maintenance.lock");

    /// <summary>Waits until no other backup or cleanup runs, and returns the held lock.</summary>
    public async Task<IDisposable> AcquireAsync(CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(dataFolder.Path);
        while (true)
        {
            try
            {
                // On Linux and macOS, .NET enforces FileShare.None between processes with an advisory lock.
                return new FileStream(FilePath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.None);
            }
            catch (IOException)
            {
                await Task.Delay(RetryInterval, time, cancellationToken);
            }
        }
    }
}
