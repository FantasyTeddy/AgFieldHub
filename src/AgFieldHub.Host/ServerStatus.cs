using System.Text.Json;

namespace AgFieldHub.Host;

/// <summary>Asks the running server whether it answers, at the address it is configured to listen on.</summary>
internal static class ServerStatus
{
    /// <summary>The addresses at which the server can be reached from this computer.</summary>
    public static IReadOnlyList<Uri> LocalAddresses(IConfiguration configuration)
    {
        // The same order of precedence as the web server's.
        var endpoints = configuration.GetSection("Kestrel:Endpoints").GetChildren().Select(endpoint => endpoint["Url"]).OfType<string>().ToArray();
        var urls = endpoints.Length > 0
            ? endpoints
            : Split(configuration["urls"]) is { Length: > 0 } configured
                ? configured
                : [
                    .. Split(configuration["http_ports"]).Select(port => $"http://*:{port}"),
                    .. Split(configuration["https_ports"]).Select(port => $"https://*:{port}"),
                ];
        return [.. (urls.Length > 0 ? urls : [StartSettings.DefaultAddress]).Select(ToLocal)];
    }

    /// <summary>Tries until AgFieldHub answers or the time is over, and returns the address at which it answered.</summary>
    public static async Task<Uri?> WaitAsync(IReadOnlyList<Uri> addresses, TimeSpan wait, CancellationToken cancellationToken)
    {
        // The request does not leave this computer, and the certificate is issued for another name than "localhost".
        using var handler = new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator,
            AllowAutoRedirect = false,
            UseProxy = false,
        };
        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(5) };
        var end = DateTime.UtcNow + wait;
        while (true)
        {
            foreach (var address in addresses)
            {
                if (await AnswersAsync(client, address, cancellationToken))
                {
                    return address;
                }
            }

            if (DateTime.UtcNow >= end)
            {
                return null;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken);
        }
    }

    /// <summary>Another program on the same port does not count: only AgFieldHub answers with a session.</summary>
    private static async Task<bool> AnswersAsync(HttpClient client, Uri address, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await client.GetAsync(new Uri(address, "/app/api/session"), cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return false;
            }

            using var session = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            return session.RootElement.ValueKind == JsonValueKind.Object && session.RootElement.TryGetProperty("setupRequired", out _);
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return false;
        }
    }

    private static string[] Split(string? value) =>
        value?.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];

    /// <summary>An address for all networks, such as <c>http://*:5080</c>, is reached at <c>localhost</c>.</summary>
    private static Uri ToLocal(string url)
    {
        var address = BindingAddress.Parse(url);
        var host = address.Host is "*" or "+" or "0.0.0.0" or "[::]" ? "localhost" : address.Host;
        return new Uri($"{address.Scheme}://{host}:{address.Port}");
    }
}
