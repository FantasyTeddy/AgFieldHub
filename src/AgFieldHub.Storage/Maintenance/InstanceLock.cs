namespace AgFieldHub.Storage.Maintenance;

/// <summary>
/// Marks the data folder as in use by a running AgFieldHub. The server holds it for as long as it runs, so a second server
/// on the same data folder is refused, and a management command does not migrate or put back the database underneath a
/// running server. The lock is a file in the data folder that is held open exclusively, which also works between processes.
/// </summary>
public sealed class InstanceLock(DataFolder dataFolder) : IDisposable
{
    private readonly Lock _gate = new();
    private FileStream? _held;

    /// <summary>Takes the lock if no other process holds it. Taking it again in the same process succeeds.</summary>
    public bool TryAcquire()
    {
        lock (_gate)
        {
            if (_held is not null)
            {
                return true;
            }

            _held = LockFile.TryOpen(Path.Combine(dataFolder.Path, "instance.lock"));
            return _held is not null;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _held?.Dispose();
            _held = null;
        }
    }
}

/// <summary>A file held open exclusively as a lock between processes.</summary>
internal static class LockFile
{
    /// <summary>Opens the lock file exclusively, or returns null while another process (or handle) holds it.</summary>
    /// <remarks>
    /// Only read access is requested, so a lock file that another user created (for example a command run as root) still
    /// works. On Linux and macOS, .NET enforces FileShare.None between processes with an advisory lock.
    /// </remarks>
    public static FileStream? TryOpen(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try
        {
            return new FileStream(path, FileMode.OpenOrCreate, FileAccess.Read, FileShare.None, 1, FileOptions.None);
        }
        catch (IOException)
        {
            return null;
        }
    }
}
