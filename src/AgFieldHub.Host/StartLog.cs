using System.Runtime.InteropServices;
using AgFieldHub.Core.Domain;

namespace AgFieldHub.Host;

/// <summary>Logs at each start, before anything can fail, what runs where (NFR-14).</summary>
internal sealed partial class StartLog(ServerInfo server, IConfiguration configuration, ILogger<StartLog> logger) : IHostedService
{
    /// <summary>The kind of installation, set by the Docker image.</summary>
    public const string InstallationKey = "AgFieldHub:Installation";

    private const string DebianFolder = "/usr/lib/agfieldhub";

    public Task StartAsync(CancellationToken cancellationToken)
    {
        var architecture = Architecture(RuntimeInformation.OSArchitecture, RuntimeInformation.ProcessArchitecture);
        var installation = Installation(configuration[InstallationKey], AppContext.BaseDirectory);
        LogStart(logger, server.Version, RuntimeInformation.OSDescription, architecture, installation);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>The architecture of the computer, and that of the program if it is another one.</summary>
    internal static string Architecture(Architecture system, Architecture program) =>
        system == program ? $"{system}" : $"{system}, program for {program}";

    /// <summary>
    /// The kind of installation, by what only that kind has: the setting of the Docker image, the folder of the Debian
    /// package, or the uninstaller of the Windows installer.
    /// </summary>
    internal static string Installation(string? configured, string programFolder) =>
        configured == "Docker" ? "Docker"
        : Path.TrimEndingDirectorySeparator(programFolder) == DebianFolder ? "Debian package"
        : File.Exists(Path.Combine(programFolder, "unins000.exe")) ? "Windows installer"
        : "without installing";

    [LoggerMessage(Level = LogLevel.Information, Message = "AgFieldHub {Version} starts. System: {System}, {Architecture}. Installation: {Installation}.")]
    private static partial void LogStart(ILogger logger, string version, string system, string architecture, string installation);
}
