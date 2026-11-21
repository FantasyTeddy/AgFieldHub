namespace AgFieldHub.Storage.Maintenance;

/// <summary>
/// Which backups are kept: the newest of each of the last 7 days, and the newest of each of the 4 weeks before
/// (architecture, section 6.4). Days are calendar days of the server's time zone. Only backups made by AgFieldHub, recognised
/// by their file name, are ever deleted.
/// </summary>
public static class BackupRetention
{
    public const int Days = 7;

    public const int Weeks = 4;

    /// <summary>Returns the backups to delete.</summary>
    public static IReadOnlyList<string> SelectToDelete(IEnumerable<string> paths, DateTimeOffset now, TimeZoneInfo timeZone)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, timeZone).DateTime);
        var backups = paths
            .Select(path => (Path: path, Time: BackupFile.GetTime(Path.GetFileName(path))))
            .Where(backup => backup.Time is not null)
            .Select(backup => (backup.Path, Time: backup.Time!.Value, Day: DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(backup.Time.Value, timeZone).DateTime)))
            .ToList();

        var kept = new HashSet<string>(StringComparer.Ordinal);

        // A backup dated after today (the clock was changed) is kept rather than guessed about.
        kept.UnionWith(backups.Where(backup => backup.Day > today).Select(backup => backup.Path));

        // Each period is a range of days; its newest backup is kept. The 7 days end today, each week ends where the next
        // later period begins.
        for (var day = 0; day < Days; day++)
        {
            KeepNewest(today.AddDays(-day), today.AddDays(-day));
        }

        var weekEnd = today.AddDays(-Days);
        for (var week = 0; week < Weeks; week++, weekEnd = weekEnd.AddDays(-7))
        {
            KeepNewest(weekEnd.AddDays(-6), weekEnd);
        }

        return [.. backups.Where(backup => !kept.Contains(backup.Path)).Select(backup => backup.Path)];

        void KeepNewest(DateOnly first, DateOnly last)
        {
            var newest = backups
                .Where(backup => backup.Day >= first && backup.Day <= last)
                .OrderByDescending(backup => backup.Time)
                .ThenByDescending(backup => BackupFile.GetNumber(Path.GetFileName(backup.Path)))
                .FirstOrDefault();
            if (newest.Path is not null)
            {
                kept.Add(newest.Path);
            }
        }
    }

    /// <summary>
    /// Deletes the backups in the folder that the retention policy does not keep. The backup <paramref name="keep"/>, just
    /// written, is never deleted, even if the clock was set back since an earlier backup.
    /// </summary>
    public static void Apply(string folder, DateTimeOffset now, TimeZoneInfo timeZone, string keep)
    {
        foreach (var path in SelectToDelete(Directory.EnumerateFiles(folder, "agfieldhub-backup-*.zip"), now, timeZone))
        {
            if (string.Equals(Path.GetFullPath(path), Path.GetFullPath(keep), StringComparison.Ordinal))
            {
                continue;
            }

            File.Delete(path);
        }
    }
}
