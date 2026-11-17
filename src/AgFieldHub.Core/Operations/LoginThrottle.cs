using System.Net;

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

    private readonly FailureThrottle _accounts = new(time);
    private readonly FailureThrottle _addresses = new(time, AddressFreeFailures);

    /// <summary>
    /// Starts a login attempt. Returns null if the password may be checked; the attempt must then be ended with
    /// <see cref="EndAttempt"/>. Otherwise returns how long the address must wait.
    /// </summary>
    public TimeSpan? BeginAttempt(IPAddress? address, string email) =>
        _addresses.WaitingTime(AddressSource(address)) ?? _accounts.BeginAttempt(AccountSource(address, email));

    public void EndAttempt(IPAddress? address, string email, bool failed)
    {
        _accounts.EndAttempt(AccountSource(address, email), failed);
        if (failed)
        {
            _addresses.RecordFailure(AddressSource(address));
        }
    }

    private static string AddressSource(IPAddress? address) => FailureThrottle.Source("login", address, ipv6PrefixLength: 48);

    private static string AccountSource(IPAddress? address, string email) =>
        FailureThrottle.Source("login", address) + ":" + email.Trim().ToUpperInvariant();
}
