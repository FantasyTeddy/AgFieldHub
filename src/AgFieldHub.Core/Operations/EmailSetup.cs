using System.ComponentModel.DataAnnotations;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Core.Operations;

/// <summary>Email in the admin area (ACC-05, ACC-07): the SMTP server, a test mail, and sending.</summary>
public sealed class EmailSetup(ISettingsStore settings, ISecretProtector protector, IEmailSender sender, WriteLock writeLock)
{
    public Task<ServerSettings> GetAsync(CancellationToken cancellationToken) => settings.GetAsync(cancellationToken);

    /// <summary>
    /// Sets up email. A null password keeps the stored one, so that the admin need not type it again to change something
    /// else; an empty one removes it.
    /// </summary>
    public async Task<bool> SaveAsync(EmailInput input, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(input.Host) || input.Port is < 1 or > 65535
            || !new EmailAddressAttribute().IsValid(input.SenderAddress?.Trim()))
        {
            return false;
        }

        using var writing = await writeLock.AcquireAsync(cancellationToken);
        var current = await settings.GetAsync(cancellationToken);
        var user = string.IsNullOrWhiteSpace(input.User) ? null : input.User.Trim();

        // The stored password is kept only for the same server and user: otherwise whoever changes the server could have it
        // sent to theirs (review of M4 part 2).
        if (input.Password is null
            && (!string.Equals(current.SmtpHost, input.Host.Trim(), StringComparison.OrdinalIgnoreCase) || current.SmtpUser != user))
        {
            current.SmtpPasswordProtected = null;
        }

        current.SmtpHost = input.Host.Trim();
        current.SmtpPort = input.Port;
        current.SmtpSecurity = input.Security;
        current.SmtpUser = user;
        if (input.Password is not null)
        {
            current.SmtpPasswordProtected = input.Password.Length == 0 ? null : protector.Protect(input.Password);
        }

        current.SenderAddress = input.SenderAddress!.Trim();
        current.SenderName = string.IsNullOrWhiteSpace(input.SenderName) ? null : input.SenderName.Trim();
        await settings.SaveAsync(current, cancellationToken);
        return true;
    }

    /// <summary>Switches email off: invitations and reset links are then shown in the admin area again.</summary>
    public async Task ClearAsync(CancellationToken cancellationToken)
    {
        using var writing = await writeLock.AcquireAsync(cancellationToken);
        var current = await settings.GetAsync(cancellationToken);
        current.SmtpHost = null;
        current.SmtpUser = null;
        current.SmtpPasswordProtected = null;
        current.SenderAddress = null;
        current.SenderName = null;
        await settings.SaveAsync(current, cancellationToken);
    }

    /// <summary>Sends a mail if email is set up. Returns false without email; throws <see cref="EmailException"/> on failure.</summary>
    public async Task<bool> SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        var current = await settings.GetAsync(cancellationToken);
        if (!current.EmailConfigured)
        {
            return false;
        }

        string? password = null;
        if (current.SmtpPasswordProtected is { } stored)
        {
            password = protector.Unprotect(stored)
                ?? throw new EmailException("The stored SMTP password cannot be read, for example after the keys in the data folder were replaced. Enter it again.");
        }

        await sender.SendAsync(
            new SmtpConnection(current.SmtpHost!, current.SmtpPort, current.SmtpSecurity, current.SmtpUser, password, current.SenderAddress!, current.SenderName),
            message,
            cancellationToken);
        return true;
    }
}

/// <summary>The email settings as the admin enters them. A null password keeps the stored one.</summary>
public sealed record EmailInput(
    string? Host, int Port, SmtpSecurity Security, string? User, string? Password, string? SenderAddress, string? SenderName);
