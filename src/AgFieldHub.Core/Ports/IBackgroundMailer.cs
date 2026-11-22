namespace AgFieldHub.Core.Ports;

/// <summary>Sends mails after the request has been answered; failures are logged, not reported.</summary>
public interface IBackgroundMailer
{
    void Enqueue(EmailMessage message);
}
