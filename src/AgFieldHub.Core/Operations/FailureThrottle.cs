using System.Collections.Concurrent;

namespace AgFieldHub.Core.Operations;

/// <summary>
/// Slows down repeated failures from the same source, such as failed logins or unknown API keys (NFR-10).
/// Only failures wait, so requests that succeed are never affected.
/// </summary>
/// <remarks>
/// The first <see cref="FreeFailures"/> failures of a source answer immediately. Each further failure waits twice as long as
/// the previous one, starting at one second, up to <see cref="MaximumDelay"/>. A source is forgotten
/// <see cref="ForgetAfter"/> after its last failure. Sources are kept in memory, so a restart forgets them.
/// </remarks>
public class FailureThrottle(TimeProvider time)
{
    public const int FreeFailures = 3;

    public static readonly TimeSpan MaximumDelay = TimeSpan.FromSeconds(30);

    public static readonly TimeSpan ForgetAfter = TimeSpan.FromMinutes(15);

    /// <summary>Above this number of sources, forgotten ones are removed, so that memory stays bounded.</summary>
    private const int CleanupThreshold = 10_000;

    private readonly ConcurrentDictionary<string, Failures> _sources = new();

    /// <summary>Records a failure of the source and waits before the failure is answered.</summary>
    public async Task OnFailureAsync(string source, CancellationToken cancellationToken)
    {
        var delay = RecordFailure(source);
        if (delay > TimeSpan.Zero)
        {
            await WaitAsync(delay, cancellationToken);
        }
    }

    /// <summary>Records a failure and returns how long its answer waits.</summary>
    public TimeSpan RecordFailure(string source)
    {
        var now = time.GetUtcNow();
        if (_sources.Count > CleanupThreshold)
        {
            foreach (var (key, value) in _sources)
            {
                if (now - value.Last > ForgetAfter)
                {
                    _sources.TryRemove(key, out _);
                }
            }
        }

        var failures = _sources.AddOrUpdate(
            source,
            _ => new Failures(1, now),
            (_, previous) => now - previous.Last > ForgetAfter ? new Failures(1, now) : new Failures(previous.Count + 1, now));
        return DelayAfter(failures.Count);
    }

    /// <summary>The delay of the given failure in a row.</summary>
    public static TimeSpan DelayAfter(int failures)
    {
        if (failures <= FreeFailures)
        {
            return TimeSpan.Zero;
        }

        var exponent = Math.Min(failures - FreeFailures - 1, 10);
        var delay = TimeSpan.FromSeconds(1 << exponent);
        return delay < MaximumDelay ? delay : MaximumDelay;
    }

    /// <summary>Waits before a failure is answered. Tests replace it to observe the delays.</summary>
    protected virtual Task WaitAsync(TimeSpan delay, CancellationToken cancellationToken) =>
        Task.Delay(delay, time, cancellationToken);

    private sealed record Failures(int Count, DateTimeOffset Last);
}
