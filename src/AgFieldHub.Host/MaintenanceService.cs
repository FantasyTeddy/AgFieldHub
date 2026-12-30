using AgFieldHub.Core.Operations;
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
        var succeeded = await services.GetRequiredService<BackupRunner>().RunAsync(cancellationToken);
        if (!succeeded)
        {
            LogRetry(logger);
        }

        // Farms and accounts whose deletion is due go first, so that the cleanup that follows removes their original files (FRM-08, ACC-09).
        try
        {
            await using var scope = services.CreateAsyncScope();
            var run = await scope.ServiceProvider.GetRequiredService<FarmDeletion>().DeleteDueAsync(cancellationToken);
            LogFarms(logger, run.Deleted);
            foreach (var (id, error) in run.Failed)
            {
                LogFarmFailed(logger, error, id);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogFarmsFailed(logger, exception);
        }

        try
        {
            await using var scope = services.CreateAsyncScope();
            var run = await scope.ServiceProvider.GetRequiredService<AccountDeletion>().DeleteDueAsync(cancellationToken);
            LogAccounts(logger, run.Deleted);
            foreach (var (id, error) in run.Failed)
            {
                LogAccountFailed(logger, error, id);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogAccountsFailed(logger, exception);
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

        // On its own: log files hold IP addresses, so they are deleted even when the file cleanup fails (NFR-12).
        try
        {
            await using var scope = services.CreateAsyncScope();
            var logFiles = await scope.ServiceProvider.GetRequiredService<LogRetention>().CleanUpAsync(cancellationToken);
            LogLogFiles(logger, logFiles);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogLogFilesFailed(logger, exception);
        }

        return succeeded;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The daily backup is tried again in an hour.")]
    private static partial void LogRetry(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "The cleanup removed {Count} original files that nothing refers to.")]
    private static partial void LogCleanup(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted {Count} farms whose deletion was due.")]
    private static partial void LogFarms(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "The farm {Id} could not be deleted. It is tried again with the next run.")]
    private static partial void LogFarmFailed(ILogger logger, Exception exception, Guid id);

    [LoggerMessage(Level = LogLevel.Error, Message = "The deletion of farms that were due failed. It is tried again with the next run.")]
    private static partial void LogFarmsFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted {Count} accounts whose deletion was due.")]
    private static partial void LogAccounts(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "The account {Id} could not be deleted. It is tried again with the next run.")]
    private static partial void LogAccountFailed(ILogger logger, Exception exception, Guid id);

    [LoggerMessage(Level = LogLevel.Error, Message = "The deletion of accounts that were due failed. It is tried again with the next run.")]
    private static partial void LogAccountsFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "The cleanup removed {Count} log files older than the retention period.")]
    private static partial void LogLogFiles(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "The deletion of old log files failed. It is tried again with the next run.")]
    private static partial void LogLogFilesFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "The cleanup of original files failed.")]
    private static partial void LogCleanupFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "The schedule of the daily backup could not be checked. It is checked again in an hour.")]
    private static partial void LogScheduleFailed(ILogger logger, Exception exception);
}
