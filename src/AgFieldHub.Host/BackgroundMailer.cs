using System.Threading.Channels;
using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Host;

/// <summary>
/// Sends mails after the request has been answered, so that the time of the answer does not tell whether a mail was sent:
/// for example whether an account with an address exists (forgotten password, ACC-05). Failures are logged.
/// </summary>
internal sealed partial class BackgroundMailer(IServiceProvider services, ILogger<BackgroundMailer> logger) : BackgroundService, IBackgroundMailer
{
    private readonly Channel<EmailMessage> _queue = Channel.CreateBounded<EmailMessage>(
        new BoundedChannelOptions(100) { FullMode = BoundedChannelFullMode.DropWrite });

    public void Enqueue(EmailMessage message)
    {
        if (!_queue.Writer.TryWrite(message))
        {
            LogQueueFull(logger);
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var message in _queue.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                await using var scope = services.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<EmailSetup>().SendAsync(message, stoppingToken);
            }
            // Nothing that goes wrong with one mail may end the loop: an exception leaving a background service stops the
            // whole server.
            catch (Exception exception) when (exception is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
            {
                LogFailed(logger, exception);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "A mail could not be sent.")]
    private static partial void LogFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Too many emails are waiting to be sent; one was dropped.")]
    private static partial void LogQueueFull(ILogger logger);
}
