using AgFieldHub.Storage.Maintenance;

namespace AgFieldHub.Host;

/// <summary>Runs the checkpoints of the database in the background, so that no request has to (architecture, section 2.5).</summary>
internal sealed partial class CheckpointService(DatabaseCheckpoint checkpoint, ILogger<CheckpointService> logger) : BackgroundService
{
    // Often, so that each checkpoint is small: while an SD card writes its pages, the next upload has to wait for them.
    internal static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var failed = false;
        using var timer = new PeriodicTimer(Interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                checkpoint.Run();
                failed = false;
            }
            catch (Exception exception)
            {
                // Nothing is lost: the content stays in the log until a later run. Logged once, not every second.
                if (!failed)
                {
                    LogFailed(logger, exception);
                }

                failed = true;
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The write-ahead log could not be moved into the database. It is tried again every second.")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
