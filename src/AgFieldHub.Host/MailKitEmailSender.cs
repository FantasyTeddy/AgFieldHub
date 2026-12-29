using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace AgFieldHub.Host;

/// <summary>Sends mail with MailKit (MIT), the library Microsoft recommends for SMTP.</summary>
internal sealed class MailKitEmailSender : IEmailSender
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    public async Task SendAsync(SmtpConnection connection, EmailMessage message, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        using var client = new SmtpClient { Timeout = (int)Timeout.TotalMilliseconds };
        try
        {
            var mail = new MimeMessage();
            mail.From.Add(new MailboxAddress(connection.SenderName ?? "AgFieldHub", connection.SenderAddress));
            mail.To.Add(MailboxAddress.Parse(message.To));
            mail.Subject = message.Subject;
            mail.Body = new TextPart("plain") { Text = message.Body };

            await client.ConnectAsync(connection.Host, connection.Port, connection.Security switch
            {
                SmtpSecurity.Tls => SecureSocketOptions.SslOnConnect,
                SmtpSecurity.None => SecureSocketOptions.None,
                _ => SecureSocketOptions.StartTls,
            }, timeout.Token);
            if (connection.User is not null)
            {
                await client.AuthenticateAsync(connection.User, connection.Password ?? string.Empty, timeout.Token);
            }

            await client.SendAsync(mail, timeout.Token);
            await client.DisconnectAsync(quit: true, timeout.Token);
        }
        // Every failure of the mail server or of the settings is reported with its reason. MailKit also throws, for example,
        // NotSupportedException for STARTTLS or a login the server does not offer, and ParseException
        // for an address with a space. Only the caller's cancellation passes.
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            throw new EmailException(exception is OperationCanceledException ? "The mail server did not answer within 30 seconds." : exception.Message, exception);
        }
    }
}
