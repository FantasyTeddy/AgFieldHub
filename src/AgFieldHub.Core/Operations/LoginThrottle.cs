using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace AgFieldHub.Core.Operations;

/// <summary>
/// Limits failed logins (NFR-10) with two counters, so that an attacker can neither try many passwords for one account nor
/// keep other people out who share the attacker's address, for example behind a reverse proxy or a farm's internet line.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Per address and account: three failures in a row are free, then the address must wait increasingly long before it
/// may try that account again, and only one attempt runs at a time. A successful login clears this count.</item>
/// <item>Per address (IPv6 per /48 network): <see cref="AddressFreeFailures"/> failures for any accounts are free, then the
/// address must wait. This stops trying few passwords on many accounts, and rarely affects a shared address.</item>
/// </list>
/// Attempts that must wait are refused before the password is checked.
/// </remarks>
public sealed class LoginThrottle(TimeProvider time)
{
    public const int AddressFreeFailures = 50;

    /// <summary>How many login attempts of one address are checked at the same time.</summary>
    public const int ParallelAttemptsPerAddress = 4;

    private readonly FailureThrottle _accounts = new(time);
    private readonly FailureThrottle _addresses = new(time, AddressFreeFailures);

    /// <summary>The attempts of each address that are being checked now.</summary>
    private readonly Dictionary<string, int> _running = [];
    private readonly Lock _lock = new();

    /// <summary>
    /// Starts a login attempt. Returns null if the password may be checked; the attempt must then be ended with
    /// <see cref="EndAttempt"/>. Otherwise returns how long the address must wait.
    /// </summary>
    /// <remarks>
    /// Only a few attempts of an address are checked at the same time, so that sending many in parallel does not get more
    /// passwords checked before the failures are counted.
    /// </remarks>
    public TimeSpan? BeginAttempt(IPAddress? address, string email)
    {
        var source = AddressSource(address);
        lock (_lock)
        {
            if (_addresses.WaitingTime(source) is { } wait)
            {
                return wait;
            }

            var running = _running.GetValueOrDefault(source);
            if (running >= ParallelAttemptsPerAddress)
            {
                return FailureThrottle.BusyDelay;
            }

            if (_accounts.BeginAttempt(AccountSource(address, email)) is { } accountWait)
            {
                return accountWait;
            }

            _running[source] = running + 1;
            return null;
        }
    }

    public void EndAttempt(IPAddress? address, string email, bool failed)
    {
        var source = AddressSource(address);
        lock (_lock)
        {
            _accounts.EndAttempt(AccountSource(address, email), failed);
            if (failed)
            {
                _addresses.RecordFailure(source);
            }

            if (_running.TryGetValue(source, out var running) && running > 1)
            {
                _running[source] = running - 1;
            }
            else
            {
                _running.Remove(source);
            }
        }
    }

    private static string AddressSource(IPAddress? address) => FailureThrottle.Source("login", address, ipv6PrefixLength: 48);

    /// <remarks>The address is hashed: sent by anyone, it can have any length, and it is remembered for a while.</remarks>
    private static string AccountSource(IPAddress? address, string email) =>
        FailureThrottle.Source("login", address) + ":"
        + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(email.Trim().ToUpperInvariant())));
}
