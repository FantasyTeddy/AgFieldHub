using System.Collections.Concurrent;
using System.Net;
using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace AgFieldHub.Host.Tests;

/// <summary>The queue of mails sent after the answer (ACC-05).</summary>
public sealed class BackgroundMailerTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <summary>Whatever goes wrong with one mail, the next is sent and the server keeps running.</summary>
    [Fact]
    public async Task An_unexpected_failure_of_one_mail_neither_stops_the_queue_nor_the_server()
    {
        var sender = new FailingFirstSender();
        await using var factory = new AgFieldHubFactory { TestServices = services => services.AddSingleton<IEmailSender>(sender) };
        var admin = await factory.AddUserAsync();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AccountAdministration>().SetAdminAsync(admin.Id, true, Cancellation);
        }

        using var browser = await factory.CreateLoggedInClientAsync(admin);
        using (var response = await browser.PutAsync("/app/api/admin/settings/email", new
        {
            host = "127.0.0.1",
            port = 25,
            security = "None",
            senderAddress = "hub@example.com",
        }))
        {
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        var mailer = factory.Services.GetRequiredService<IBackgroundMailer>();
        mailer.Enqueue(new EmailMessage("first@example.com", "First", "Fails."));
        mailer.Enqueue(new EmailMessage("second@example.com", "Second", "Arrives."));

        for (var attempt = 0; attempt < 100 && sender.Sent.IsEmpty; attempt++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50), Cancellation);
        }

        Assert.Equal(["second@example.com"], sender.Sent);
        Assert.False(factory.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping.IsCancellationRequested);
    }

    private sealed class FailingFirstSender : IEmailSender
    {
        private int _calls;

        public ConcurrentQueue<string> Sent { get; } = new();

        public Task SendAsync(SmtpConnection connection, EmailMessage message, CancellationToken cancellationToken)
        {
            if (Interlocked.Increment(ref _calls) == 1)
            {
                throw new InvalidOperationException("Something nobody expected.");
            }

            Sent.Enqueue(message.To);
            return Task.CompletedTask;
        }
    }
}
