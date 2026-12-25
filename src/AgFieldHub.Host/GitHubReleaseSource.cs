using System.Net;
using System.Text.Json;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Host;

/// <summary>
/// Asks GitHub for the newest release (OPS-06). The request says only that an AgFieldHub is asking: no version, no address
/// and nothing else about the server. GitHub sees the IP address it comes from.
/// </summary>
internal sealed class GitHubReleaseSource : IReleaseSource, IDisposable
{
    /// <summary>The configuration key of the address that is asked; only tests change it.</summary>
    public const string AddressKey = "AgFieldHub:ReleaseSource";

    private const string DefaultAddress = "https://api.github.com/repos/FantasyTeddy/AgFieldHub/releases/latest";

    private readonly HttpClient _client = new() { Timeout = TimeSpan.FromSeconds(30), MaxResponseContentBufferSize = 1024 * 1024 };
    private readonly Uri _address;

    public GitHubReleaseSource(IConfiguration configuration)
    {
        _address = new Uri(configuration[AddressKey] ?? DefaultAddress);
        // GitHub refuses requests without a user agent.
        _client.DefaultRequestHeaders.UserAgent.ParseAdd("AgFieldHub");
        _client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    }

    public async Task<string?> GetLatestTagAsync(CancellationToken cancellationToken)
    {
        using var response = await _client.GetAsync(_address, cancellationToken);
        // GitHub's answer while there is no release, or while the repository is not public.
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        return json.RootElement.GetProperty("tag_name").GetString();
    }

    public void Dispose() => _client.Dispose();
}
