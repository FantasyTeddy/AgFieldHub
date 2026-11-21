using AgFieldHub.Storage.Maintenance;

namespace AgFieldHub.Storage.Tests;

public sealed class MaintenanceScheduleTests
{
    private static readonly TimeZoneInfo Zurich = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    private static DateTimeOffset Local(int month, int day, int hour, int minute = 0)
    {
        var local = new DateTime(2026, month, day, hour, minute, 0);
        return new DateTimeOffset(local, Zurich.GetUtcOffset(local));
    }

    [Fact]
    public void After_todays_backup_the_next_run_is_tomorrow_at_3()
    {
        var next = MaintenanceSchedule.NextRun(Local(11, 21, 12), Zurich, lastBackup: Local(11, 21, 3, 1));

        Assert.Equal(Local(11, 22, 3), next);
    }

    [Fact]
    public void Before_3_with_yesterdays_backup_the_next_run_is_today_at_3()
    {
        var next = MaintenanceSchedule.NextRun(Local(11, 21, 1), Zurich, lastBackup: Local(11, 20, 3, 1));

        Assert.Equal(Local(11, 21, 3), next);
    }

    [Fact]
    public void A_missed_run_is_due_now()
    {
        var now = Local(11, 21, 8);

        Assert.Equal(now, MaintenanceSchedule.NextRun(now, Zurich, lastBackup: Local(11, 20, 3, 1)));
        Assert.Equal(now, MaintenanceSchedule.NextRun(now, Zurich, lastBackup: null));
    }

    [Fact]
    public void A_backup_made_by_hand_after_3_counts_as_todays_run()
    {
        var next = MaintenanceSchedule.NextRun(Local(11, 21, 12), Zurich, lastBackup: Local(11, 21, 10));

        Assert.Equal(Local(11, 22, 3), next);
    }

    [Fact]
    public void On_the_days_the_clock_changes_the_run_is_at_3_local_time()
    {
        // 29 March 2026: 02:00 becomes 03:00. 25 October 2026: 03:00 becomes 02:00.
        Assert.Equal(Local(3, 29, 3), MaintenanceSchedule.NextRun(Local(3, 28, 12), Zurich, Local(3, 28, 3)));
        Assert.Equal(new DateTimeOffset(2026, 3, 29, 1, 0, 0, TimeSpan.Zero), Local(3, 29, 3));
        Assert.Equal(Local(10, 25, 3), MaintenanceSchedule.NextRun(Local(10, 24, 12), Zurich, Local(10, 24, 3)));
    }
}
