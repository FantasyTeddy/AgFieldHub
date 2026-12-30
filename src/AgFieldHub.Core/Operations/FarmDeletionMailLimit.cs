namespace AgFieldHub.Core.Operations;

/// <summary>
/// Limits how often the members of a farm are told by email that it is to be deleted (FRM-08), as an owner can delete it and
/// cancel that any number of times. Kept in memory, so a restart forgets the count.
/// </summary>
public sealed class FarmDeletionMailLimit(TimeProvider time)
{
    /// <summary>How many times within <see cref="Period"/>.</summary>
    public const int Maximum = 3;

    public static readonly TimeSpan Period = TimeSpan.FromDays(1);

    private readonly List<(Guid FarmId, DateTimeOffset At)> _sent = [];
    private readonly Lock _lock = new();

    /// <summary>Counts one more time for the farm; false if there were too many already.</summary>
    public bool TryAdd(Guid farmId)
    {
        lock (_lock)
        {
            var now = time.GetUtcNow();
            _sent.RemoveAll(sent => now - sent.At >= Period);
            if (_sent.Count(sent => sent.FarmId == farmId) >= Maximum)
            {
                return false;
            }

            _sent.Add((farmId, now));
            return true;
        }
    }
}
