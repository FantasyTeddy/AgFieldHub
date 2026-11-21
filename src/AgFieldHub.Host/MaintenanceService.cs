using AgFieldHub.Storage;
using AgFieldHub.Storage.Maintenance;

namespace AgFieldHub.Host;

/// <summary>
/// Runs the daily backup and, after it, the file cleanup (architecture, section 6.3). A failed backup is logged and tried
/// again after an hour; nothing that goes wrong here stops the server.
/// </summary>
internal sealed partial class MaintenanceService(
    IServiceProvider services, DataFolder dataFolder, TimeProvider time, ILogger<MaintenanceService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(MaintenanceSchedule.DelayAfterStart, time, stoppingToken);
        DateTimeOffset? lastFailure = null;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var now = time.GetUtcNow();
                var next = MaintenanceSchedule.NextRun(
                    now, time.LocalTimeZone, MaintenanceSchedule.LastBackup(dataFolder.BackupsFolder), lastFailure);
                if (next > now)
                {
                    // The schedule is checked again at least every few minutes, as the clock may change in between.
                    var wait = next - now;
                    await Task.Delay(wait < MaintenanceSchedule.CheckInterval ? wait : MaintenanceSchedule.CheckInterval, time, stoppingToken);
                    continue;
                }

                lastFailure = await RunAsync(stoppingToken) ? null : time.GetUtcNow();
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogScheduleFailed(logger, exception);
                lastFailure = time.GetUtcNow();
                await Task.Delay(MaintenanceSchedule.RetryAfterFailure, time, stoppingToken);
            }
        }
    }

    /// <summary>One run: a backup with the retention policy, then the cleanup. Returns whether the backup succeeded.</summary>
    internal async Task<bool> RunAsync(CancellationToken cancellationToken)
    {
        var succeeded = false;
        try
        {
            var path = await services.GetRequiredService<BackupWriter>()
                .WriteAsync(dataFolder.BackupsFolder, applyRetention: true, cancellationToken);
            LogBackup(logger, path);
            succeeded = true;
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

        return succeeded;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Created the backup: {Path}")]
    private static partial void LogBackup(ILogger logger, string path);

    [LoggerMessage(Level = LogLevel.Error, Message = "The backup into {Folder} failed. It is tried again in an hour.")]
    private static partial void LogBackupFailed(ILogger logger, Exception exception, string folder);

    [LoggerMessage(Level = LogLevel.Information, Message = "The cleanup removed {Count} original files that nothing refers to.")]
    private static partial void LogCleanup(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "The cleanup of original files failed.")]
    private static partial void LogCleanupFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "The schedule of the daily backup could not be checked. It is checked again in an hour.")]
    private static partial void LogScheduleFailed(ILogger logger, Exception exception);
}
