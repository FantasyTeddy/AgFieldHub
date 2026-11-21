namespace AgFieldHub.Storage.Maintenance;

/// <summary>
/// When the daily backup and cleanup run: at 03:00 server time (architecture, section 6.3). A run that was missed, for
/// example because the computer was switched off at night, is made up shortly after the start.
/// </summary>
public static class MaintenanceSchedule
{
    public static readonly TimeOnly TimeOfDay = new(3, 0);

    /// <summary>The time to wait after the start before a missed run, so that it does not slow down the start.</summary>
    public static readonly TimeSpan DelayAfterStart = TimeSpan.FromMinutes(1);

    /// <summary>How long to wait before a failed backup is tried again.</summary>
    public static readonly TimeSpan RetryAfterFailure = TimeSpan.FromHours(1);

    /// <summary>
    /// The longest wait before the schedule is checked again, so that a changed clock or a computer waking from sleep is
    /// noticed.
    /// </summary>
    public static readonly TimeSpan CheckInterval = TimeSpan.FromMinutes(10);

    /// <summary>
    /// The next run. It is due now if no backup was made since the last scheduled time; otherwise at the next scheduled time.
    /// After a failed run, the next one is not before <see cref="RetryAfterFailure"/> has passed.
    /// </summary>
    public static DateTimeOffset NextRun(DateTimeOffset now, TimeZoneInfo timeZone, DateTimeOffset? lastBackup, DateTimeOffset? lastFailure = null)
    {
        var next = NextScheduledRun(now, timeZone, lastBackup);
        return lastFailure is { } failed && failed + RetryAfterFailure > next ? failed + RetryAfterFailure : next;
    }

    private static DateTimeOffset NextScheduledRun(DateTimeOffset now, TimeZoneInfo timeZone, DateTimeOffset? lastBackup)
    {
        var lastScheduled = Scheduled(DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, timeZone).DateTime), timeZone);
        if (lastScheduled > now)
        {
            lastScheduled = Scheduled(DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, timeZone).DateTime).AddDays(-1), timeZone);
        }

        if (lastBackup is null || lastBackup < lastScheduled)
        {
            return now;
        }

        return Scheduled(DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(lastScheduled, timeZone).DateTime).AddDays(1), timeZone);
    }

    /// <summary>The newest daily backup in the folder made by AgFieldHub, by the time in its name.</summary>
    public static DateTimeOffset? LastBackup(string folder) =>
        Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder, "agfieldhub-backup-*.zip").Select(path => BackupFile.GetTime(Path.GetFileName(path))).Max()
            : null;

    /// <summary>The scheduled time on a day. If the clock skips that hour (daylight saving), the run is an hour later.</summary>
    private static DateTimeOffset Scheduled(DateOnly day, TimeZoneInfo timeZone)
    {
        var local = day.ToDateTime(TimeOfDay);
        while (timeZone.IsInvalidTime(local))
        {
            local = local.AddHours(1);
        }

        return new DateTimeOffset(local, timeZone.GetUtcOffset(local));
    }
}
