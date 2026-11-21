using AgFieldHub.Storage.Maintenance;

namespace AgFieldHub.Storage.Tests;

public sealed class BackupRetentionTests
{
    private static readonly TimeZoneInfo Zurich = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    // Saturday, 21 November 2026, 12:00 in Zurich.
    private static readonly DateTimeOffset Now = new(2026, 11, 21, 11, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Daily_backups_keep_the_last_7_days_and_one_for_each_of_the_4_weeks_before()
    {
        var paths = Enumerable.Range(0, 60).Select(day => Name(Now.AddDays(-day).AddHours(-9))).ToList();

        var deleted = BackupRetention.SelectToDelete(paths, Now, Zurich);

        var kept = paths.Except(deleted).ToList();
        Assert.Equal(11, kept.Count);
        Assert.Equal(paths.Take(7), kept.Take(7));

        // The newest backup of each 7-day period before the last 7 days: days 7, 14, 21 and 28 ago.
        Assert.Equal([paths[7], paths[14], paths[21], paths[28]], kept.Skip(7));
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
        string[] others = ["agfieldhub-backup-old.zip", "my-copy.zip", "agfieldhub-backup-20200101T000000Z.zip.partial"];

        Assert.Empty(BackupRetention.SelectToDelete(others, Now, Zurich));
    }

    private static string Name(DateTimeOffset time, int number = 1)
    {
        var name = BackupFile.GetName(time);
        return Path.Combine("backups", number == 1 ? name : $"{Path.GetFileNameWithoutExtension(name)}-{number}.zip");
    }
}
