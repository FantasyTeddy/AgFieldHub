namespace AgFieldHub.Core.Operations;

/// <summary>
/// Counts what happened within a day, for each of its causes and for all together. Kept in memory, so a restart forgets the count.
/// </summary>
internal sealed class DailyLimit(TimeProvider time, int maximum, int maximumOfAll = int.MaxValue)
{
    public static readonly TimeSpan Period = TimeSpan.FromDays(1);

    // In the order of the time.
    private readonly List<(Guid Cause, DateTimeOffset At)> _counted = [];
    private readonly Lock _lock = new();

    /// <summary>Counts one more; false if there were too many already, of this cause or of all.</summary>
    public bool TryAdd(Guid cause)
    {
        lock (_lock)
        {
            var now = time.GetUtcNow();
            _counted.RemoveAll(entry => now - entry.At >= Period);
            if (_counted.Count >= maximumOfAll || _counted.Count(entry => entry.Cause == cause) >= maximum)
            {
                return false;
            }

            _counted.Add((cause, now));
            return true;
        }
    }
}
