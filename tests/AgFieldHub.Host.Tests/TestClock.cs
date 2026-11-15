namespace AgFieldHub.Host.Tests;

/// <summary>A clock that starts at the current time and only moves when it is advanced.</summary>
public sealed class TestClock : TimeProvider
{
    private DateTimeOffset _now = DateTimeOffset.UtcNow;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan time) => _now += time;
}
