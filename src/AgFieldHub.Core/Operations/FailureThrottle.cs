using System.Net;
using System.Net.Sockets;

namespace AgFieldHub.Core.Operations;

/// <summary>
/// Limits repeated failures from the same source, such as failed logins or unknown API keys (NFR-10).
/// </summary>
/// <remarks>
/// <para>
/// The first <see cref="FreeFailures"/> failures of a source cost nothing. After each further failure, the source must wait
/// before its next attempt: one second, then twice as long each time, up to <see cref="MaximumDelay"/>. Attempts within the
/// waiting time are refused before anything is checked, so sending requests in parallel or not waiting for answers gains
/// nothing. A source also gets only one attempt at a time.
/// </para>
/// <para>
/// A source is forgotten <see cref="ForgetAfter"/> after its last failure. At most <see cref="MaximumSources"/> sources are
/// remembered; when there are more, the oldest are forgotten first. Sources are kept in memory, so a restart forgets them.
/// </para>
/// </remarks>
/// <param name="time">The clock.</param>
/// <param name="freeFailures">How many failures in a row cost nothing.</param>
public sealed class FailureThrottle(TimeProvider time, int freeFailures = FailureThrottle.FreeFailures)
{
    /// <summary>The default number of failures in a row that cost nothing.</summary>
    public const int FreeFailures = 3;

    public const int MaximumSources = 10_000;

    public static readonly TimeSpan MaximumDelay = TimeSpan.FromSeconds(30);

    public static readonly TimeSpan ForgetAfter = TimeSpan.FromMinutes(15);

    /// <summary>How long a source waits while another attempt of it is still being checked.</summary>
    public static readonly TimeSpan BusyDelay = TimeSpan.FromSeconds(1);

    private readonly Dictionary<string, Entry> _sources = [];
    private readonly Lock _lock = new();

    /// <summary>The number of remembered sources.</summary>
    public int Count
    {
        get
        {
            lock (_lock)
            {
                return _sources.Count;
            }
        }
    }

    /// <summary>
    /// Starts an attempt of the source. Returns null if the attempt may go ahead; it must then be ended with
    /// <see cref="EndAttempt"/>. Otherwise returns how long the source must wait.
    /// </summary>
    public TimeSpan? BeginAttempt(string source)
    {
        lock (_lock)
        {
            var now = time.GetUtcNow();
            var entry = Current(source, now);
            if (entry is not null)
            {
                if (entry.InProgress)
                {
                    return BusyDelay;
                }

                if (entry.BlockedUntil > now)
                {
                    return entry.BlockedUntil - now;
                }
            }

            _sources[source] = (entry ?? new Entry(0, now, now, false)) with { InProgress = true };
            return null;
        }
    }

    /// <summary>
    /// Ends an attempt started with <see cref="BeginAttempt"/>. A failure is counted; a success clears the source's count.
    /// </summary>
    public void EndAttempt(string source, bool failed)
    {
        lock (_lock)
        {
            if (failed)
            {
                RecordFailureLocked(source);
            }
            else
            {
                _sources.Remove(source);
            }
        }
    }

    /// <summary>How long the source must still wait, or null if it may try now. Does not start an attempt.</summary>
    public TimeSpan? WaitingTime(string source)
    {
        lock (_lock)
        {
            var now = time.GetUtcNow();
            var entry = Current(source, now);
            return entry is not null && entry.BlockedUntil > now ? entry.BlockedUntil - now : null;
        }
    }

    /// <summary>Counts a failure of a check that is not started with <see cref="BeginAttempt"/>.</summary>
    public void RecordFailure(string source)
    {
        lock (_lock)
        {
            RecordFailureLocked(source);
        }
    }

    /// <summary>The waiting time after the given failure in a row, when the given number of failures is free.</summary>
    public static TimeSpan DelayAfter(int failures, int free = FreeFailures)
    {
        if (failures <= free)
        {
            return TimeSpan.Zero;
        }

        var exponent = Math.Min(failures - free - 1, 10);
        var delay = TimeSpan.FromSeconds(1 << exponent);
        return delay < MaximumDelay ? delay : MaximumDelay;
    }

    /// <summary>
    /// The source of a request from an address, for a purpose such as "login". IPv6 addresses count per network, by default
    /// per /64, which a single connection usually has to itself; otherwise one client could use a new address for every
    /// attempt.
    /// </summary>
    public static string Source(string purpose, IPAddress? address, int ipv6PrefixLength = 64)
    {
        if (address is null)
        {
            return $"{purpose}:unknown";
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            var bytes = address.GetAddressBytes();
            var keep = ipv6PrefixLength / 8;
            Array.Clear(bytes, keep, bytes.Length - keep);
            return $"{purpose}:{new IPAddress(bytes)}/{ipv6PrefixLength}";
        }

        return $"{purpose}:{address}";
    }

    private void RecordFailureLocked(string source)
    {
        var now = time.GetUtcNow();
        var failures = (Current(source, now)?.Failures ?? 0) + 1;
        _sources[source] = new Entry(failures, now, now + DelayAfter(failures, freeFailures), false);
        if (_sources.Count > MaximumSources)
        {
            Shrink(now);
        }
    }

    /// <summary>The source's entry, unless it is forgotten.</summary>
    private Entry? Current(string source, DateTimeOffset now)
    {
        if (!_sources.TryGetValue(source, out var entry))
        {
            return null;
        }

        if (!entry.InProgress && now - entry.LastFailure > ForgetAfter)
        {
            _sources.Remove(source);
            return null;
        }

        return entry;
    }

    /// <summary>Forgets old sources, and if there are still too many, the ones that failed longest ago.</summary>
    private void Shrink(DateTimeOffset now)
    {
        foreach (var key in _sources.Where(pair => !pair.Value.InProgress && now - pair.Value.LastFailure > ForgetAfter)
            .Select(pair => pair.Key).ToList())
        {
            _sources.Remove(key);
        }

        var excess = _sources.Count - (MaximumSources * 9 / 10);
        if (excess > 0)
        {
            foreach (var key in _sources.Where(pair => !pair.Value.InProgress).OrderBy(pair => pair.Value.LastFailure)
                .Take(excess).Select(pair => pair.Key).ToList())
            {
                _sources.Remove(key);
            }
        }
    }

    private sealed record Entry(int Failures, DateTimeOffset LastFailure, DateTimeOffset BlockedUntil, bool InProgress);
}
