using System.Globalization;
using AgFieldHub.Core.Ports;
using AgFieldHub.Storage;
using Serilog;
using Serilog.Extensions.Logging;

namespace AgFieldHub.Host;

/// <summary>
/// The log files in the data folder (architecture 6.5): one file per day of the server's time zone, written with Serilog
/// (Apache-2.0, ADR-0019), and deleted after the period the admin sets (NFR-12).
/// </summary>
internal sealed partial class LogFiles(DataFolder dataFolder, TimeProvider time, ILogger<LogFiles> logger) : ILogFiles
{
    /// <summary>The start of every log file's name; Serilog adds the day, and a number when a day's file grows large.</summary>
    public const string Prefix = "agfieldhub-";

    public static string Folder(DataFolder dataFolder) => Path.Combine(dataFolder.Path, "logs");

    /// <summary>The logging provider that writes the files. Older files are deleted by <see cref="DeleteOlderThan"/>.</summary>
    public static ILoggerProvider CreateProvider(DataFolder dataFolder) => new LogFileProvider(dataFolder);

    internal static SerilogLoggerProvider CreateSerilogProvider(DataFolder dataFolder) =>
        new SerilogLoggerProvider(
            new LoggerConfiguration()
                // What is logged is decided by the "Logging" settings, as for the console.
                .MinimumLevel.Verbose()
                .WriteTo.File(
                    Path.Combine(Folder(dataFolder), Prefix + ".log"),
                    rollingInterval: RollingInterval.Day,
                    rollOnFileSizeLimit: true,
                    retainedFileCountLimit: null,
                    formatProvider: CultureInfo.InvariantCulture,
                    outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}")
                .CreateLogger(),
            dispose: true);

    public int DeleteOlderThan(int days)
    {
        var folder = Folder(dataFolder);
        if (!Directory.Exists(folder))
        {
            return 0;
        }

        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time.GetUtcNow(), time.LocalTimeZone).DateTime);
        var first = today.AddDays(1 - days);
        var deleted = 0;
        foreach (var path in Directory.EnumerateFiles(folder, Prefix + "*.log"))
        {
            // agfieldhub-20261122.log, or agfieldhub-20261122_001.log for a further file of the same day.
            var name = Path.GetFileNameWithoutExtension(path)[Prefix.Length..];
            if (name.Length >= 8
                && DateOnly.TryParseExact(name[..8], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
                && day < first)
            {
                try
                {
                    File.Delete(path);
                    deleted++;
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    LogNotDeleted(logger, exception, path);
                }
            }
        }

        return deleted;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The old log file {Path} could not be deleted; it is tried again tomorrow.")]
    private static partial void LogNotDeleted(Microsoft.Extensions.Logging.ILogger logger, Exception exception, string path);
}

/// <summary>Writes the log files (architecture 6.5); a type of its own among the logging providers.</summary>
internal sealed class LogFileProvider(DataFolder dataFolder) : ILoggerProvider
{
    private readonly SerilogLoggerProvider _inner = LogFiles.CreateSerilogProvider(dataFolder);

    public Microsoft.Extensions.Logging.ILogger CreateLogger(string categoryName) => _inner.CreateLogger(categoryName);

    public void Dispose() => _inner.Dispose();
}
