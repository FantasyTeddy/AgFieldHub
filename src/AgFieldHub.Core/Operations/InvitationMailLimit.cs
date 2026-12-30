namespace AgFieldHub.Core.Operations;

/// <summary>
/// Limits how many invitations a user can have sent by email, so that nobody uses the server to send mass emails (FRM-03):
/// the number of open invitations alone does not, as an invitation can be cancelled or sent again, and anyone can create farms.
/// All users together have a limit too: with invitations, someone can create any number of accounts. Kept in memory, so a restart forgets the count.
/// </summary>
public sealed class InvitationMailLimit(TimeProvider time)
{
    /// <summary>How many a user can send within <see cref="Period"/>.</summary>
    public const int Maximum = 50;

    /// <summary>How many all users together can send within <see cref="Period"/>.</summary>
    public const int MaximumOfAll = 200;

    public static readonly TimeSpan Period = TimeSpan.FromDays(1);

    private readonly Dictionary<Guid, Queue<DateTimeOffset>> _sent = [];
    private readonly Lock _lock = new();

    /// <summary>Counts one more email of the user; false if there were too many already, of this user or of all.</summary>
    public bool TryAdd(Guid userId)
    {
        lock (_lock)
        {
            var now = time.GetUtcNow();
            foreach (var (user, times) in _sent.ToList())
            {
                while (times.TryPeek(out var first) && now - first >= Period)
                {
                    times.Dequeue();
                }

                if (times.Count == 0)
                {
                    _sent.Remove(user);
                }
            }

            if (!_sent.TryGetValue(userId, out var sent))
            {
                _sent[userId] = sent = new Queue<DateTimeOffset>();
            }

            if (sent.Count >= Maximum || _sent.Values.Sum(times => times.Count) >= MaximumOfAll)
            {
                return false;
            }

            sent.Enqueue(now);
            return true;
        }
    }
}
