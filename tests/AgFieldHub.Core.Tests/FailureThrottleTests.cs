using System.Net;
using AgFieldHub.Core.Operations;
using AgFieldHub.Testing;

namespace AgFieldHub.Core.Tests;

[Requirement("NFR-10")]
public class FailureThrottleTests
{
    private readonly ManualClock _clock = new();

    [Fact]
    public void The_waiting_time_doubles_after_the_free_failures_up_to_30_seconds()
    {
        Assert.Equal(
            [0, 0, 0, 1, 2, 4, 8, 16, 30, 30],
            Enumerable.Range(1, 10).Select(failures => (int)FailureThrottle.DelayAfter(failures).TotalSeconds));
    }

    [Fact]
    public void A_source_gets_one_attempt_at_a_time()
    {
        var throttle = new FailureThrottle(_clock);

        Assert.Null(throttle.BeginAttempt("a"));
        Assert.Equal(FailureThrottle.BusyDelay, throttle.BeginAttempt("a"));
        Assert.Null(throttle.BeginAttempt("b"));

        throttle.EndAttempt("a", failed: false);
        Assert.Null(throttle.BeginAttempt("a"));
    }

    [Fact]
    public void A_source_is_forgotten_15_minutes_after_its_last_failure()
    {
        var throttle = new FailureThrottle(_clock);
        for (var i = 0; i < 6; i++)
        {
            throttle.RecordFailure("a");
        }

        Assert.NotNull(throttle.WaitingTime("a"));

        _clock.Advance(FailureThrottle.ForgetAfter + TimeSpan.FromSeconds(1));

        Assert.Null(throttle.WaitingTime("a"));
        Assert.Equal(0, throttle.Count);

        // Its count starts again: three more failures are free.
        for (var i = 0; i < 3; i++)
        {
            throttle.RecordFailure("a");
        }

        Assert.Null(throttle.WaitingTime("a"));
    }

    [Fact]
    public void The_number_of_remembered_sources_is_bounded()
    {
        var throttle = new FailureThrottle(_clock);

        for (var i = 0; i < FailureThrottle.MaximumSources + 500; i++)
        {
            throttle.RecordFailure($"source {i}");
            _clock.Advance(TimeSpan.FromMilliseconds(1));
        }

        Assert.InRange(throttle.Count, 1, FailureThrottle.MaximumSources);

        // The sources that failed most recently are kept.
        for (var i = 0; i < 3; i++)
        {
            throttle.RecordFailure($"source {FailureThrottle.MaximumSources + 499}");
        }

        Assert.NotNull(throttle.WaitingTime($"source {FailureThrottle.MaximumSources + 499}"));
    }

    [Theory]
    [InlineData("2001:db8:1:2::1", "2001:db8:1:2:ffff::9", true)] // the same /64 network
    [InlineData("2001:db8:1:2::1", "2001:db8:1:3::1", false)]
    [InlineData("192.0.2.1", "::ffff:192.0.2.1", true)] // IPv4 written as IPv6
    [InlineData("192.0.2.1", "192.0.2.2", false)]
    public void IPv6_addresses_count_per_network(string first, string second, bool same)
    {
        var a = FailureThrottle.Source("login", IPAddress.Parse(first));
        var b = FailureThrottle.Source("login", IPAddress.Parse(second));

        Assert.Equal(same, a == b);
    }

    [Fact]
    public void IPv6_addresses_can_be_counted_per_wider_network()
    {
        var a = FailureThrottle.Source("login", IPAddress.Parse("2001:db8:1:2::1"), ipv6PrefixLength: 48);
        var b = FailureThrottle.Source("login", IPAddress.Parse("2001:db8:1:ffff::1"), ipv6PrefixLength: 48);
        var c = FailureThrottle.Source("login", IPAddress.Parse("2001:db8:2::1"), ipv6PrefixLength: 48);

        Assert.Equal(a, b);
        Assert.NotEqual(a, c);
    }

    [Fact]
    public void A_success_clears_the_count()
    {
        var throttle = new FailureThrottle(_clock);
        for (var i = 0; i < FailureThrottle.FreeFailures; i++)
        {
            Assert.Null(throttle.BeginAttempt("a"));
            throttle.EndAttempt("a", failed: true);
        }

        Assert.Null(throttle.BeginAttempt("a"));
        throttle.EndAttempt("a", failed: false);

        Assert.Equal(0, throttle.Count);
    }

    private sealed class ManualClock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 11, 17, 8, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan time) => _now += time;
    }
}
