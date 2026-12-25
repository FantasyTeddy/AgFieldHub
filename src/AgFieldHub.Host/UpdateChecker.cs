using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;
using AgFieldHub.Storage.Maintenance;

namespace AgFieldHub.Host;

/// <summary>
/// Asks once a day whether there is a new release, unless the admin switched it off (OPS-06, NFR-11). A failed check is
/// tried again after an hour. The result is kept in memory.
/// </summary>
internal sealed partial class UpdateChecker(
    IServiceProvider services, IReleaseSource releases, WriteLock writeLock, TimeProvider time, ILogger<UpdateChecker> logger)
    : BackgroundService, IUpdateCheck
{
    internal static readonly TimeSpan Interval = TimeSpan.FromDays(1);

    internal static readonly TimeSpan RetryAfterFailure = TimeSpan.FromHours(1);

    /// <summary>How often the loop looks whether a check is due, as the clock may change in between.</summary>
    private static readonly TimeSpan LookInterval = TimeSpan.FromMinutes(10);

    private static readonly Result Nothing = new(null, null, null, Failed: false);

    private readonly SemaphoreSlim _wake = new(0, 1);

    /// <summary>Replaced as a whole.</summary>
    private volatile Result _result = Nothing;

    public async Task<UpdateStatus> GetStatusAsync(CancellationToken cancellationToken)
    {
        if (!await IsEnabledAsync(cancellationToken))
        {
            return new UpdateStatus(false, null, null, false, false);
        }

        var result = _result;
        return new UpdateStatus(
            true,
            result.CheckedAt,
            result.Latest?.ToString(),
            result.Latest is { } latest && ReleaseVersion.Parse(BackupFile.ProgramVersion) is { } own && latest.IsNewerThan(own),
            result.Failed);
    }

    public async Task SetEnabledAsync(bool enabled, CancellationToken cancellationToken)
    {
        using (await writeLock.AcquireAsync(cancellationToken))
        {
            await using var scope = services.CreateAsyncScope();
            var store = scope.ServiceProvider.GetRequiredService<ISettingsStore>();
            var settings = await store.GetAsync(cancellationToken);
            if (settings.UpdateCheckEnabled == enabled)
            {
                return;
            }

            settings.UpdateCheckEnabled = enabled;
            await store.SaveAsync(settings, cancellationToken);
            _result = Nothing;
        }

        if (enabled)
        {
            Wake();
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Not at once: a server that restarts again and again must not ask each time.
        await _wake.WaitAsync(MaintenanceSchedule.DelayAfterStart, stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await CheckIfDueAsync(stoppingToken);
            }
            // An exception leaving a background service stops the whole server.
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                LogFailed(logger, exception);
            }

            await _wake.WaitAsync(LookInterval, stoppingToken);
        }
    }

    /// <summary>Asks for the newest release if the check is on and due.</summary>
    internal async Task CheckIfDueAsync(CancellationToken cancellationToken)
    {
        var before = _result;
        var now = time.GetUtcNow();
        if (!await IsEnabledAsync(cancellationToken)
            || (before.TriedAt is { } tried && now - tried < (before.Failed ? RetryAfterFailure : Interval) && now >= tried))
        {
            return;
        }

        try
        {
            var tag = await releases.GetLatestTagAsync(cancellationToken);
            var latest = ReleaseVersion.Parse(tag);
            if (tag is not null && latest is null)
            {
                throw new FormatException("The newest release has no version as its tag.");
            }

            _result = new Result(now, now, latest, Failed: false);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // One line without the stack trace: a server without internet writes this every hour.
            LogNoAnswer(logger, exception.Message);
            // What was known stays known: a server without internet for a day still shows the update it found.
            _result = before with { TriedAt = now, Failed = true };
        }
    }

    private async Task<bool> IsEnabledAsync(CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<ISettingsStore>().GetAsync(cancellationToken)).UpdateCheckEnabled;
    }

    private void Wake()
    {
        try
        {
            _wake.Release();
        }
        catch (SemaphoreFullException)
        {
            // The loop is about to look anyway.
        }
    }

    public override void Dispose()
    {
        _wake.Dispose();
        base.Dispose();
    }

    private sealed record Result(DateTimeOffset? TriedAt, DateTimeOffset? CheckedAt, ReleaseVersion? Latest, bool Failed);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The check for a new release got no usable answer and is tried again in an hour: {Reason}")]
    private static partial void LogNoAnswer(ILogger logger, string reason);

    [LoggerMessage(Level = LogLevel.Error, Message = "The check for a new release failed.")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
