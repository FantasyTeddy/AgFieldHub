using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace AgFieldHub.Host.Tests;

/// <summary>
/// A mail server for tests: speaks just enough unencrypted SMTP for MailKit, and keeps every mail and login it received.
/// </summary>
public sealed class FakeSmtpServer : IAsyncDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _accepting;

    public FakeSmtpServer()
    {
        _listener.Start();
        _accepting = AcceptAsync();
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    /// <summary>The mails received, with their recipients.</summary>
    public ConcurrentQueue<ReceivedMail> Mails { get; } = new();

    /// <summary>The user names and passwords of logins (AUTH PLAIN).</summary>
    public ConcurrentQueue<(string User, string Password)> Logins { get; } = new();

    private TaskCompletionSource _greeting = Completed();

    /// <summary>
    /// Holds back the greeting of new connections until <see cref="Release"/>, like a mail server that is slow to answer:
    /// a sender that waits for it stays stuck until then.
    /// </summary>
    public void Hold() => _greeting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Lets held connections and all later ones go on.</summary>
    public void Release() => _greeting.TrySetResult();

    /// <summary>Whether the server offers a login (AUTH PLAIN). A relay that only accepts mail from its network offers none.</summary>
    public bool OfferLogin { get; set; } = true;

    /// <summary>While set, recipients are refused with this reply, as a mail server does for an unknown mailbox.</summary>
    public string? RefuseRecipients { get; set; }

    private async Task AcceptAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(_stop.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            _ = Task.Run(() => ServeAsync(client));
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        using var _ = client;
        try
        {
            await _greeting.Task.WaitAsync(_stop.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        var stream = client.GetStream();
        using var reader = new StreamReader(stream, Encoding.ASCII);
        await using var writer = new StreamWriter(stream, Encoding.ASCII) { NewLine = "\r\n", AutoFlush = true };
        await writer.WriteLineAsync("220 fake.example ESMTP");
        var recipients = new List<string>();
        string? from = null;
        while (await reader.ReadLineAsync() is { } line)
        {
            var command = line.Length >= 4 ? line[..4].ToUpperInvariant() : line.ToUpperInvariant();
            switch (command)
            {
                case "EHLO":
                    if (OfferLogin)
                    {
                        await writer.WriteLineAsync("250-fake.example");
                        await writer.WriteLineAsync("250 AUTH PLAIN");
                    }
                    else
                    {
                        await writer.WriteLineAsync("250 fake.example");
                    }

                    break;
                case "HELO":
                    await writer.WriteLineAsync("250 fake.example");
                    break;
                case "AUTH":
                    var parts = Encoding.UTF8.GetString(Convert.FromBase64String(line.Split(' ')[2])).Split('\0');
                    Logins.Enqueue((parts[1], parts[2]));
                    await writer.WriteLineAsync("235 Authenticated");
                    break;
                case "MAIL":
                    from = line[(line.IndexOf(':', StringComparison.Ordinal) + 1)..].Trim().Trim('<', '>');
                    await writer.WriteLineAsync("250 OK");
                    break;
                case "RCPT":
                    if (RefuseRecipients is { } refusal)
                    {
                        await writer.WriteLineAsync(refusal);
                        break;
                    }

                    recipients.Add(line[(line.IndexOf(':', StringComparison.Ordinal) + 1)..].Trim().Trim('<', '>'));
                    await writer.WriteLineAsync("250 OK");
                    break;
                case "DATA":
                    await writer.WriteLineAsync("354 Go ahead");
                    var data = new StringBuilder();
                    while (await reader.ReadLineAsync() is { } dataLine && dataLine != ".")
                    {
                        data.AppendLine(dataLine.StartsWith("..", StringComparison.Ordinal) ? dataLine[1..] : dataLine);
                    }

                    Mails.Enqueue(new ReceivedMail(from ?? "", [.. recipients], data.ToString()));
                    recipients.Clear();
                    await writer.WriteLineAsync("250 Queued");
                    break;
                case "QUIT":
                    await writer.WriteLineAsync("221 Bye");
                    return;
                default:
                    await writer.WriteLineAsync("250 OK");
                    break;
            }
        }
    }

    private static TaskCompletionSource Completed()
    {
        var completed = new TaskCompletionSource();
        completed.SetResult();
        return completed;
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        _listener.Stop();
        try
        {
            await _accepting;
        }
        catch (ObjectDisposedException)
        {
        }

        _stop.Dispose();
    }
}

/// <summary>A received mail: sender, recipients and the raw message with headers.</summary>
public sealed record ReceivedMail(string From, IReadOnlyList<string> To, string Raw)
{
    /// <summary>The subject, decoded if MimeKit encoded it.</summary>
    public string Subject
    {
        get
        {
            var message = MimeKit.MimeMessage.Load(new MemoryStream(Encoding.UTF8.GetBytes(Raw)));
            return message.Subject ?? string.Empty;
        }
    }

    /// <summary>The plain text of the mail.</summary>
    public string Text => MimeKit.MimeMessage.Load(new MemoryStream(Encoding.UTF8.GetBytes(Raw))).TextBody ?? string.Empty;
}
