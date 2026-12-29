using System.Collections.Concurrent;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace AgFieldHub.Host.Tests;

/// <summary>
/// A mail server for tests: speaks just enough SMTP for MailKit, and keeps every mail and login it received.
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

    /// <summary>While set, the server offers STARTTLS with this certificate.</summary>
    public X509Certificate2? Certificate { get; set; }

    /// <summary>Whether connections are encrypted from the start, with <see cref="Certificate"/>, instead of by STARTTLS.</summary>
    public bool EncryptFromStart { get; set; }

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

        try
        {
            Stream stream = client.GetStream();
            if (EncryptFromStart)
            {
                stream = await EncryptAsync(stream);
            }

            await TalkAsync(stream, greet: true);
        }
        catch (Exception exception) when (exception is AuthenticationException or IOException)
        {
            // The sender ended the connection, for example because it does not trust the certificate.
        }
    }

    private async Task<Stream> EncryptAsync(Stream stream)
    {
        var encrypted = new SslStream(stream);
        await encrypted.AuthenticateAsServerAsync(Certificate!);
        return encrypted;
    }

    private async Task TalkAsync(Stream stream, bool greet)
    {
        using var reader = new StreamReader(stream, Encoding.ASCII);
        await using var writer = new StreamWriter(stream, Encoding.ASCII) { NewLine = "\r\n", AutoFlush = true };
        if (greet)
        {
            await writer.WriteLineAsync("220 fake.example ESMTP");
        }

        var recipients = new List<string>();
        string? from = null;
        while (await reader.ReadLineAsync() is { } line)
        {
            var command = line.Length >= 4 ? line[..4].ToUpperInvariant() : line.ToUpperInvariant();
            switch (command)
            {
                case "EHLO":
                    await writer.WriteLineAsync("250-fake.example");
                    if (Certificate is not null && stream is not SslStream)
                    {
                        await writer.WriteLineAsync("250-STARTTLS");
                    }

                    if (OfferLogin)
                    {
                        await writer.WriteLineAsync("250-AUTH PLAIN");
                    }

                    await writer.WriteLineAsync("250 HELP");
                    break;
                case "STAR":
                    await writer.WriteLineAsync("220 Go ahead");
                    await TalkAsync(await EncryptAsync(stream), greet: false);
                    return;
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
