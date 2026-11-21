using AgFieldHub.Storage;
using AgFieldHub.Storage.Maintenance;

namespace AgFieldHub.Host;

/// <summary>
/// Runs the daily backup and, after it, the file cleanup (architecture, section 6.3). A failure is logged and the next run
/// happens as scheduled.
/// </summary>
internal sealed partial class MaintenanceService(
    IServiceProvider services, DataFolder dataFolder, TimeProvider time, ILogger<MaintenanceService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(MaintenanceSchedule.DelayAfterStart, time, stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            var next = MaintenanceSchedule.NextRun(
                time.GetUtcNow(), time.LocalTimeZone, MaintenanceSchedule.LastBackup(dataFolder.BackupsFolder));
            var wait = next - time.GetUtcNow();
            if (wait > TimeSpan.Zero)
            {
                await Task.Delay(wait, time, stoppingToken);
            }

            await RunAsync(stoppingToken);
        }
    }

    /// <summary>One run: a backup with the retention policy, then the cleanup.</summary>
    internal async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            var path = await services.GetRequiredService<BackupWriter>()
                .WriteAsync(dataFolder.BackupsFolder, applyRetention: true, cancellationToken);
            LogBackup(logger, path);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogBackupFailed(logger, exception, dataFolder.BackupsFolder);
        }

        try
        {
            await using var scope = services.CreateAsyncScope();
            var removed = await scope.ServiceProvider.GetRequiredService<OriginalCleanup>().RunAsync(cancellationToken);
            LogCleanup(logger, removed);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogCleanupFailed(logger, exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Created the backup: {Path}")]
    private static partial void LogBackup(ILogger logger, string path);

    [LoggerMessage(Level = LogLevel.Error, Message = "The backup into {Folder} failed.")]
    private static partial void LogBackupFailed(ILogger logger, Exception exception, string folder);

    [LoggerMessage(Level = LogLevel.Information, Message = "The cleanup removed {Count} original files that nothing refers to.")]
    private static partial void LogCleanup(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "The cleanup of original files failed.")]
    private static partial void LogCleanupFailed(ILogger logger, Exception exception);
}
