using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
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

    /// <summary>
    /// Writes the address and the data folder to the settings file and keeps all other settings. What is null stays as it is.
    /// </summary>
    public static void Save(string folder, string? address, string? dataFolder)
    {
        var file = Path.Combine(folder, FileName);
        var settings = File.Exists(file)
            ? JsonNode.Parse(
                File.ReadAllText(file),
                new JsonNodeOptions { PropertyNameCaseInsensitive = true },
                new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true })!.AsObject()
            : [];
        if (address is not null)
        {
            settings["Urls"] = address;
        }

        if (dataFolder is not null)
        {
            if (settings["AgFieldHub"] is not JsonObject section)
            {
                settings["AgFieldHub"] = section = [];
            }

            section["DataFolder"] = dataFolder;
        }

        // Written in place, so that the file keeps its access rights.
        File.WriteAllText(file, settings.ToJsonString(WriteOptions) + Environment.NewLine);
    }

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static bool HasAddress(IConfiguration configuration) =>
        AddressKeys.Any(key => configuration.GetSection(key).Exists());
}
