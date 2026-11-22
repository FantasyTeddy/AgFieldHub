using AgFieldHub.Core.Ports;

namespace AgFieldHub.Core.Operations;

/// <summary>How long log files are kept (NFR-12). They contain IP addresses, so they are deleted after a period.</summary>
public sealed class LogRetention(ISettingsStore settings, ILogFiles logFiles, WriteLock writeLock)
{
    public const int MinimumDays = 1;

    public const int MaximumDays = 30;

    public const int DefaultDays = 7;

    public async Task<int> GetDaysAsync(CancellationToken cancellationToken) =>
        (await settings.GetAsync(cancellationToken)).LogRetentionDays;

    /// <summary>Changes the period and deletes the files outside it at once. False if it is outside 1 to 30 days.</summary>
    public async Task<bool> SetDaysAsync(int days, CancellationToken cancellationToken)
    {
        if (days is < MinimumDays or > MaximumDays)
        {
            return false;
        }

        using (await writeLock.AcquireAsync(cancellationToken))
        {
            var current = await settings.GetAsync(cancellationToken);
            current.LogRetentionDays = days;
            await settings.SaveAsync(current, cancellationToken);
        }

        logFiles.DeleteOlderThan(days);
        return true;
    }

    /// <summary>Deletes the files outside the period: part of the daily run.</summary>
    public async Task<int> CleanUpAsync(CancellationToken cancellationToken) =>
        logFiles.DeleteOlderThan(await GetDaysAsync(cancellationToken));
}
