using AgFieldHub.Storage.Maintenance;

namespace AgFieldHub.Storage.Tests;

public sealed class BackupRetentionTests
{
    private static readonly TimeZoneInfo Zurich = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    // Saturday, 21 November 2026, 12:00 in Zurich.
    private static readonly DateTimeOffset Now = new(2026, 11, 21, 11, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Of_many_daily_backups_the_last_7_days_and_the_newest_of_each_of_the_4_calendar_weeks_before_are_kept()
    {
        var paths = Enumerable.Range(0, 60).Select(day => Name(Now.AddDays(-day).AddHours(-8))).ToList();

        var deleted = BackupRetention.SelectToDelete(paths, Now, Zurich);

        // Days 0 to 6 ago (21 back to 15 November). The calendar weeks before the current one end on Sundays 15 November
        // (already kept), 8 and 1 November and 25 October: 13, 20 and 27 days ago.
        Assert.Equal([.. paths.Take(7), paths[13], paths[20], paths[27]], paths.Except(deleted));
    }

    [Fact]
    public void Applied_after_each_daily_backup_it_keeps_7_days_and_the_last_day_of_each_of_the_4_calendar_weeks_before()
    {
        // 90 days of daily backups at 03:00, each followed by the retention policy, as the daily run does.
        var folder = new List<string>();
        var start = Now.AddDays(-89).AddHours(-8);
        for (var day = 0; day < 90; day++)
        {
            var time = start.AddDays(day);
            folder.Add(Name(time));
            foreach (var deleted in BackupRetention.SelectToDelete(folder, time, Zurich))
            {
                folder.Remove(deleted);
            }
        }

        // Saturday 21 November: 15 to 21 November daily; Sundays 15, 8 and 1 November and 25 October for the weeks before.
        // The current week (from Monday 16 November) is covered by the daily backups.
        var kept = folder.Select(path => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(BackupFile.GetTime(Path.GetFileName(path))!.Value, Zurich).DateTime)).Order().ToList();
        Assert.Equal(
            [new(2026, 10, 25), new(2026, 11, 1), new(2026, 11, 8), new(2026, 11, 15), new(2026, 11, 16), new(2026, 11, 17), new(2026, 11, 18), new(2026, 11, 19), new(2026, 11, 20), new(2026, 11, 21)],
            kept);
    }

    [Fact]
    public void Backups_made_before_an_update_are_left_alone_by_the_daily_policy_and_the_newest_2_are_kept()
    {
        string[] beforeUpdate =
        [
            Path.Combine("backups", BackupFile.GetName(Now.AddDays(-200), BackupKind.BeforeUpdate)),
            Path.Combine("backups", BackupFile.GetName(Now.AddDays(-100), BackupKind.BeforeUpdate)),
            Path.Combine("backups", BackupFile.GetName(Now.AddDays(-50), BackupKind.BeforeUpdate)),
        ];

        Assert.Empty(BackupRetention.SelectToDelete(beforeUpdate, Now, Zurich));
        Assert.Equal([beforeUpdate[0]], BackupRetention.SelectBeforeUpdateToDelete(beforeUpdate));
    }

    [Fact]
    public void Of_several_backups_on_one_day_the_newest_is_kept()
    {
        var morning = Name(Now.AddHours(-5));
        var noon = Name(Now.AddHours(-1));
        var sameSecond = Name(Now.AddHours(-1), number: 2);

        var deleted = BackupRetention.SelectToDelete([morning, noon, sameSecond], Now, Zurich);

        Assert.Equal([morning, noon], deleted.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Days_are_calendar_days_of_the_server()
    {
        // 23:30 and 00:30 in Zurich are on different days, although both are on the same UTC day.
        var lateEvening = Name(new DateTimeOffset(2026, 11, 19, 22, 30, 0, TimeSpan.Zero));
        var afterMidnight = Name(new DateTimeOffset(2026, 11, 19, 23, 30, 0, TimeSpan.Zero));

        Assert.Empty(BackupRetention.SelectToDelete([lateEvening, afterMidnight], Now, Zurich));
    }

    [Fact]
    public void Backups_older_than_5_weeks_are_deleted_and_dated_in_the_future_are_kept()
    {
        var old = Name(Now.AddDays(-40));
        var future = Name(Now.AddDays(3));

        Assert.Equal([old], BackupRetention.SelectToDelete([old, future], Now, Zurich));
    }

    [Fact]
    public void Files_not_named_like_a_backup_are_never_deleted()
    {
        string[] others =
        [
            "agfieldhub-backup-old.zip",
            "my-copy.zip",
            "agfieldhub-backup-20200101T000000Z.zip.partial",
            "agfieldhub-backup-20261340T000000Z.zip",
        ];

        Assert.Empty(BackupRetention.SelectToDelete(others, Now, Zurich));
    }

    private static string Name(DateTimeOffset time, int number = 1)
    {
        var name = BackupFile.GetName(time);
        return Path.Combine("backups", number == 1 ? name : $"{Path.GetFileNameWithoutExtension(name)}-{number}.zip");
    }
}
