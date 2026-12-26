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

    /// <summary>The name in the Windows event log, which the installer registers.</summary>
    public const string EventSource = "AgFieldHub.Host";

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
    /// Writes the address, the data folder and the certificate to the settings file and keeps all other settings. What is
    /// null stays as it is; a certificate replaces the previous one completely.
    /// </summary>
    /// <exception cref="SettingsException">The new address would have no effect.</exception>
    public static void Save(
        string folder, string? address = null, string? dataFolder = null, (string Path, string KeyPath)? certificate = null)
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
            if (Remove(settings, "Kestrel:Endpoints", dryRun: true))
            {
                throw new SettingsException(
                    $"{file} contains Kestrel:Endpoints, which takes precedence over the address. Change the address there, or remove that section first.");
            }

            settings["Urls"] = address;
        }

        if (dataFolder is not null)
        {
            Remove(settings, "AgFieldHub:DataFolder");
            Section(settings, "AgFieldHub")["DataFolder"] = dataFolder;
        }

        if (certificate is { } files)
        {
            Remove(settings, "Kestrel:Certificates:Default");
            Section(Section(settings, "Kestrel"), "Certificates")["Default"] = new JsonObject
            {
                ["Path"] = files.Path,
                ["KeyPath"] = files.KeyPath,
            };
        }

        // Written in place, so that the file keeps its access rights.
        File.WriteAllText(file, settings.ToJsonString(WriteOptions) + Environment.NewLine);
    }

    /// <summary>
    /// Removes a setting with everything below it, in each way of writing it: nested, as "A:B", or mixed. Two of them
    /// together would make the file invalid. Returns whether there was one.
    /// </summary>
    private static bool Remove(JsonObject parent, string path, bool dryRun = false)
    {
        var found = false;
        foreach (var (name, value) in parent.ToList())
        {
            if (name.Equals(path, StringComparison.OrdinalIgnoreCase) || name.StartsWith(path + ":", StringComparison.OrdinalIgnoreCase))
            {
                found = true;
                if (!dryRun)
                {
                    parent.Remove(name);
                }
            }
            else if (value is JsonObject section && path.StartsWith(name + ":", StringComparison.OrdinalIgnoreCase))
            {
                found |= Remove(section, path[(name.Length + 1)..], dryRun);
            }
        }

        return found;
    }

    private static JsonObject Section(JsonObject parent, string name)
    {
        if (parent[name] is not JsonObject section)
        {
            parent[name] = section = [];
        }

        return section;
    }

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// Whether the value contains only addresses at which the server can listen. The web server itself treats a mistyped IP
    /// address like a name, and listens on all networks for it.
    /// </summary>
    public static bool AreAddresses(string value)
    {
        var addresses = Split(value);
        return addresses.Length > 0 && addresses.All(each =>
        {
            try
            {
                var address = BindingAddress.Parse(each);
                return address.Scheme is "http" or "https" && address.PathBase.Length == 0 && address.Port is > 0 and <= 65535
                    && (address.Host is "*" or "+" || address.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
                        || System.Net.IPAddress.TryParse(address.Host, out _));
            }
            catch (FormatException)
            {
                return false;
            }
        });
    }

    public static bool HasAddress(IConfiguration configuration) =>
        AddressKeys.Any(key => configuration.GetSection(key).Exists());

    /// <summary>The configured addresses, in the web server's order of precedence.</summary>
    public static string[] Addresses(IConfiguration configuration)
    {
        var endpoints = configuration.GetSection("Kestrel:Endpoints").GetChildren().Select(endpoint => endpoint["Url"]).OfType<string>().ToArray();
        return endpoints.Length > 0
            ? endpoints
            : Split(configuration["urls"]) is { Length: > 0 } configured
                ? configured
                : [
                    .. Split(configuration["http_ports"]).Select(port => $"http://*:{port}"),
                    .. Split(configuration["https_ports"]).Select(port => $"https://*:{port}"),
                ];
    }

    /// <summary>
    /// Passes addresses with HTTPS to the web server as endpoints: only for these does it use a renewed certificate without a
    /// restart (OPS-07). Without HTTPS, the certificate is ignored; the web server would not start if its file is gone.
    /// </summary>
    public static void PrepareHttps(this ConfigurationManager configuration)
    {
        var addresses = Addresses(configuration);
        if (!addresses.Any(address => address.StartsWith("https:", StringComparison.OrdinalIgnoreCase)))
        {
            configuration.AddInMemoryCollection([new("Kestrel:Certificates:Default:Path", "")]);
            return;
        }

        if (configuration.GetSection("Kestrel:Endpoints").Exists())
        {
            return;
        }

        configuration.AddInMemoryCollection(
        [
            .. addresses.Select((address, index) => KeyValuePair.Create($"Kestrel:Endpoints:Address{index + 1}:Url", (string?)address)),
            // An empty list; otherwise, the web server warns that the endpoints override the addresses. For an empty text, it
            // would look them up again in the environment and the arguments.
            new("urls", ";"),
            new("http_ports", ""),
            new("https_ports", ""),
        ]);
    }

    private static string[] Split(string? value) =>
        value?.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];
}

/// <summary>A setting cannot be used; the message says why.</summary>
internal sealed class SettingsException(string message) : Exception(message);
