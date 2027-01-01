using System.Runtime.InteropServices;
using AgFieldHub.Testing;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AgFieldHub.Host.Tests;

/// <summary>What the log says at a start (NFR-14).</summary>
[Requirement("NFR-14")]
public sealed class StartLogTests
{
    private static readonly string KeyManager = typeof(XmlKeyManager).FullName!;

    [Fact]
    public async Task The_first_entry_says_what_runs_where()
    {
        var log = new CapturedLog();
        await using var server = new AgFieldHubFactory { TestServices = log.AddTo };
        _ = server.Services;

        var first = log.Entries[0];
        Assert.Equal(LogLevel.Information, first.Level);
        Assert.Contains(RuntimeInformation.OSDescription, first.Text, StringComparison.Ordinal);
        Assert.Matches(@"^AgFieldHub \d+\.\d+\.\d+\S* starts\. System: .+, (X64|Arm64).*\. Installation: without installing\.$", first.Text);
    }

    /// <summary>An operator who reads the log for the first time finds one warning, and it is meant for them.</summary>
    [Fact]
    public async Task A_first_start_warns_only_that_the_set_up_is_missing()
    {
        var log = new CapturedLog();
        await using var server = new AgFieldHubFactory { CreateDatabase = true, Environment = "Production", TestServices = log.AddTo };
        _ = server.Services;

        // A key was created, so its message would be there. The build output has no web interface, of which ASP.NET Core warns.
        Assert.NotEmpty(Directory.GetFiles(Path.Combine(server.DataFolderPath, "keys")));
        var warning = Assert.Single(log.Entries, entry =>
            entry.Level >= LogLevel.Warning && !entry.Category.StartsWith("Microsoft.AspNetCore.StaticFiles", StringComparison.Ordinal));
        Assert.Contains("is not set up yet", warning.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Other_warnings_about_keys_and_migrations_stay_visible()
    {
        var log = new CapturedLog();
        await using var server = new AgFieldHubFactory { TestServices = log.AddTo };
        using var loggers = new KeyManagerLoggers(server.Services.GetRequiredService<ILoggerFactory>());

#pragma warning disable CA1848, CA2254 // Messages as the libraries write them.
        loggers.CreateLogger(KeyManager).Log(LogLevel.Warning, new EventId(KeyManagerLoggers.NoEncryptorEventId), "silenced");
        loggers.CreateLogger(KeyManager).Log(LogLevel.Warning, new EventId(KeyManagerLoggers.NoEncryptorEventId + 1), "another problem");
        server.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Microsoft.EntityFrameworkCore.Migrations").LogWarning("a migration problem");
#pragma warning restore CA1848, CA2254

        Assert.DoesNotContain(log.Entries, entry => entry.Text == "silenced");
        Assert.Contains(log.Entries, entry => entry.Text == "another problem");
        Assert.Contains(log.Entries, entry => entry.Text == "a migration problem");
    }

    [Fact]
    public void The_kind_of_installation_is_recognised()
    {
        var folder = Directory.CreateTempSubdirectory("agfieldhub-tests");
        try
        {
            Assert.Equal("without installing", StartLog.Installation(null, folder.FullName));
            Assert.Equal("Docker", StartLog.Installation("Docker", folder.FullName));
            Assert.Equal("Debian package", StartLog.Installation(null, "/usr/lib/agfieldhub/"));
            File.WriteAllText(Path.Combine(folder.FullName, "unins000.exe"), string.Empty);
            Assert.Equal("Windows installer", StartLog.Installation(null, folder.FullName));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void A_program_for_another_architecture_is_named()
    {
        Assert.Equal("X64", StartLog.Architecture(Architecture.X64, Architecture.X64));
        Assert.Equal("Arm64, program for X64", StartLog.Architecture(Architecture.Arm64, Architecture.X64));
    }
}
