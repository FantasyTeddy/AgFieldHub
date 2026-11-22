using AgFieldHub.Core.Domain;

namespace AgFieldHub.Core.Ports;

/// <summary>Sends mail through the configured SMTP server (ACC-05, NFR-11).</summary>
public interface IEmailSender
{
    /// <summary>Sends one plain-text mail. Throws <see cref="EmailException"/> with the server's reason if it fails.</summary>
    Task SendAsync(SmtpConnection connection, EmailMessage message, CancellationToken cancellationToken);
}

/// <summary>Where and how to send, with the password readable.</summary>
public sealed record SmtpConnection(
    string Host, int Port, SmtpSecurity Security, string? User, string? Password, string SenderAddress, string? SenderName);

/// <summary>A plain-text mail.</summary>
public sealed record EmailMessage(string To, string Subject, string Body);

/// <summary>Sending failed; the message is the mail server's or the network's reason, for the admin.</summary>
public sealed class EmailException(string message, Exception? innerException = null) : Exception(message, innerException);
