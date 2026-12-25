using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.FileProviders;

namespace AgFieldHub.Host;

/// <summary>The settings needed to start the program (ADR-0019, architecture section 6.2).</summary>
internal static class StartSettings
{
    /// <summary>
    /// The operator's settings file next to the program. No download contains it, so that a new version keeps it. The
    /// server and the management commands both read it. Environment variables and arguments take precedence.
    /// </summary>
    public const string FileName = "agfieldhub.json";

    /// <summary>Reachable from this computer only: other addresses are the operator's choice.</summary>
    public const string DefaultAddress = "http://localhost:5080";

    /// <summary>Every setting with which an operator can choose the address or port.</summary>
    private static readonly string[] AddressKeys = ["urls", "http_ports", "https_ports", "Kestrel:Endpoints"];

    /// <summary>Reads the settings file of a folder, if there is one, directly after the program's own settings.</summary>
    public static void AddSettingsFile(this IConfigurationBuilder configuration, string folder)
    {
        var last = configuration.Sources.LastOrDefault(source => source is JsonConfigurationSource);
        configuration.Sources.Insert(
            last is null ? 0 : configuration.Sources.IndexOf(last) + 1,
            new JsonConfigurationSource
            {
                FileProvider = new PhysicalFileProvider(folder),
                Path = FileName,
                Optional = true,
            });
    }

    public static bool HasAddress(IConfiguration configuration) =>
        AddressKeys.Any(key => configuration.GetSection(key).Exists());
}
