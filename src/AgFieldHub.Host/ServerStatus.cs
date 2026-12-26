using System.Text.Json;

namespace AgFieldHub.Host;

/// <summary>Asks the running server whether it answers, at the address it is configured to listen on.</summary>
internal static class ServerStatus
{
    /// <summary>The addresses at which the server can be reached from this computer.</summary>
    public static IReadOnlyList<Uri> LocalAddresses(IConfiguration configuration)
    {
        var urls = StartSettings.Addresses(configuration);
        return [.. (urls.Length > 0 ? urls : [StartSettings.DefaultAddress]).Select(ToLocal)];
    }

    /// <summary>A name that the server accepts in requests, if the operator has limited them (AllowedHosts).</summary>
    public static string? AllowedHost(IConfiguration configuration) =>
        configuration["AllowedHosts"]?.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) is { Length: > 0 } hosts
            && !hosts.Contains("*")
                ? hosts[0].Replace("*.", "status.", StringComparison.Ordinal)
                : null;

    /// <summary>Tries until AgFieldHub answers or the time is over, and returns the address at which it answered.</summary>
    public static async Task<Uri?> WaitAsync(IReadOnlyList<Uri> addresses, string? host, TimeSpan wait, CancellationToken cancellationToken)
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
                if (await AnswersAsync(client, address, host, cancellationToken))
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
    private static async Task<bool> AnswersAsync(HttpClient client, Uri address, string? host, CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(address, "/app/api/session"));
            request.Headers.Host = host;
            using var response = await client.SendAsync(request, cancellationToken);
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

    /// <summary>An address for all networks, such as <c>http://*:5080</c>, is reached at <c>localhost</c>.</summary>
    private static Uri ToLocal(string url)
    {
        var address = BindingAddress.Parse(url);
        var host = address.Host is "*" or "+" or "0.0.0.0" or "[::]" ? "localhost" : address.Host;
        return new Uri($"{address.Scheme}://{host}:{address.Port}");
    }
}
