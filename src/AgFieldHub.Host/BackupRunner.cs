using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;
using AgFieldHub.Storage;
using AgFieldHub.Storage.Maintenance;

namespace AgFieldHub.Host;

/// <summary>
/// Makes the backups of the daily run and of "Back up now", and keeps their failures for the admin area. The newest backup
/// is read from the backup folder, so it is right after a restart too; failures are kept only while the server runs, as
/// the next run a minute after a start reports them again.
/// </summary>
internal sealed partial class BackupRunner(
    IServiceProvider services, DataFolder dataFolder, TimeProvider time, IHostApplicationLifetime lifetime,
    ILogger<BackupRunner> logger) : IBackups
{
    private readonly Lock _lock = new();
    private int _running;
    private DateTimeOffset? _failedAt;
    private string? _failureReason;
    private int _failuresInARow;

    public BackupStatus GetStatus()
    {
        var folder = dataFolder.BackupsFolder;
        var files = Directory.Exists(folder)
            ? new DirectoryInfo(folder).EnumerateFiles("agfieldhub-backup-*.zip").ToList()
            : [];
        lock (_lock)
        {
            return new BackupStatus(
                MaintenanceSchedule.LastBackup(folder),
                files.Count,
                files.Sum(file => file.Length),
                folder,
                Volatile.Read(ref _running) > 0,
                _failedAt,
                _failureReason,
                _failuresInARow);
        }
    }

    public bool Start()
    {
        if (Volatile.Read(ref _running) > 0)
        {
            return false;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await RunAsync(lifetime.ApplicationStopping);
            }
            catch (OperationCanceledException)
            {
            }
        });
        return true;
    }

    /// <summary>Makes a backup with the retention policy. Returns whether it succeeded; a failure is logged and kept.</summary>
    public async Task<bool> RunAsync(CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _running);
        try
        {
            var path = await services.GetRequiredService<BackupWriter>()
                .WriteAsync(dataFolder.BackupsFolder, applyRetention: true, cancellationToken);
            LogBackup(logger, path);
            lock (_lock)
            {
                _failuresInARow = 0;
                _failedAt = null;
                _failureReason = null;
            }

            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogBackupFailed(logger, exception, dataFolder.BackupsFolder);
            lock (_lock)
            {
                _failuresInARow++;
                _failedAt = time.GetUtcNow();
                _failureReason = exception.Message;
            }

            return false;
        }
        finally
        {
            Interlocked.Decrement(ref _running);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Created the backup: {Path}")]
    private static partial void LogBackup(ILogger logger, string path);

    [LoggerMessage(Level = LogLevel.Error, Message = "The backup into {Folder} failed.")]
    private static partial void LogBackupFailed(ILogger logger, Exception exception, string folder);
}
