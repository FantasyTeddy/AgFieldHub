namespace AgFieldHub.Storage.Maintenance;

/// <summary>
/// Which backups are kept (architecture, section 6.4): the newest of each of the last 7 days, and the newest of each of the
/// 4 calendar weeks (Monday to Sunday) before the current week. Days and weeks are those of the server's time zone. A
/// week's newest backup does not change once the week is over, so it stays until the week is too old.
/// Only daily backups, recognised by their file name, are ever deleted by this policy. Backups made before an update are
/// kept separately: the newest <see cref="BeforeUpdate"/> of them.
/// </summary>
public static class BackupRetention
{
    public const int Days = 7;

    public const int Weeks = 4;

    public const int BeforeUpdate = 2;

    /// <summary>Returns the daily backups to delete.</summary>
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

        for (var day = 0; day < Days; day++)
        {
            KeepNewest(today.AddDays(-day), today.AddDays(-day));
        }

        var currentWeek = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        for (var week = 1; week <= Weeks; week++)
        {
            var monday = currentWeek.AddDays(-7 * week);
            KeepNewest(monday, monday.AddDays(6));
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

    /// <summary>Returns the backups made before an update that are older than the newest <see cref="BeforeUpdate"/>.</summary>
    public static IReadOnlyList<string> SelectBeforeUpdateToDelete(IEnumerable<string> paths) =>
    [
        .. paths
            .Select(path => (Path: path, Time: BackupFile.GetTime(Path.GetFileName(path), BackupKind.BeforeUpdate)))
            .Where(backup => backup.Time is not null)
            .OrderByDescending(backup => backup.Time)
            .ThenByDescending(backup => BackupFile.GetNumber(Path.GetFileName(backup.Path)))
            .Skip(BeforeUpdate)
            .Select(backup => backup.Path),
    ];

    /// <summary>
    /// Deletes the backups in the folder that the retention policy does not keep. The backup <paramref name="keep"/>, just
    /// written, is never deleted, even if the clock was set back since an earlier backup.
    /// </summary>
    public static void Apply(string folder, DateTimeOffset now, TimeZoneInfo timeZone, string keep)
    {
        var files = Directory.EnumerateFiles(folder, "agfieldhub-backup-*.zip").ToList();
        foreach (var path in SelectToDelete(files, now, timeZone).Concat(SelectBeforeUpdateToDelete(files)))
        {
            if (string.Equals(Path.GetFullPath(path), Path.GetFullPath(keep), StringComparison.Ordinal))
            {
                continue;
            }

            File.Delete(path);
        }
    }
}
