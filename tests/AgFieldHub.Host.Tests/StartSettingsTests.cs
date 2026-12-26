using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;

namespace AgFieldHub.Host.Tests;

/// <summary>The settings file next to the program and the default address (ADR-0019).</summary>
public sealed class StartSettingsTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("agfieldhub-settings-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void The_settings_file_overrides_the_program_and_is_overridden_by_the_environment()
    {
        File.WriteAllText(Path.Combine(_folder, "program.json"), """{ "A": "program", "B": "program", "C": "program" }""");
        File.WriteAllText(Path.Combine(_folder, StartSettings.FileName), """{ "B": "file", "C": "file" }""");
        var configuration = new ConfigurationManager();
        configuration.AddJsonFile(Path.Combine(_folder, "program.json"));
        configuration.AddInMemoryCollection([new("C", "environment")]);

        configuration.AddSettingsFile(_folder);

        Assert.Equal(["program", "file", "environment"], [configuration["A"], configuration["B"], configuration["C"]]);
    }

    [Fact]
    public void The_settings_file_is_optional()
    {
        var configuration = new ConfigurationManager();
        configuration.AddSettingsFile(_folder);

        Assert.Null(configuration["Urls"]);
    }

    [Fact]
    public void Saving_changes_only_the_given_settings()
    {
        var file = Path.Combine(_folder, StartSettings.FileName);
        File.WriteAllText(file, """
            {
              // The operator's own certificate
              "Kestrel": { "Certificates": { "Default": { "Path": "farm.pfx" } } },
              "urls": "http://localhost:5080",
              "AgFieldHub": { "TrustedProxies": ["10.0.0.1"], "DataFolder": "D:\\Höfe & Felder" },
            }
            """);

        StartSettings.Save(_folder, "http://*:5090", dataFolder: null);

        var saved = new ConfigurationManager();
        saved.AddSettingsFile(_folder);
        Assert.Equal("http://*:5090", saved["Urls"]);
        Assert.Equal(@"D:\Höfe & Felder", saved["AgFieldHub:DataFolder"]);
        Assert.Equal("10.0.0.1", saved["AgFieldHub:TrustedProxies:0"]);
        Assert.Equal("farm.pfx", saved["Kestrel:Certificates:Default:Path"]);

        StartSettings.Save(_folder, address: null, @"E:\Data");

        saved = new ConfigurationManager();
        saved.AddSettingsFile(_folder);
        Assert.Equal(
            ["http://*:5090", @"E:\Data", "10.0.0.1"],
            [saved["Urls"], saved["AgFieldHub:DataFolder"], saved["AgFieldHub:TrustedProxies:0"]]);
    }

    [Fact]
    public void Saving_a_certificate_replaces_the_previous_one_completely()
    {
        File.WriteAllText(
            Path.Combine(_folder, StartSettings.FileName),
            """{ "Urls": "https://*:443", "kestrel": { "Certificates": { "Default": { "Path": "farm.pfx", "Password": "x" } }, "Limits": { "MaxConcurrentConnections": 5 } } }""");

        StartSettings.Save(_folder, certificate: ("/etc/farm/chain.pem", "/etc/farm/key.pem"));

        var saved = new ConfigurationManager();
        saved.AddSettingsFile(_folder);
        Assert.Equal(
            ["https://*:443", "/etc/farm/chain.pem", "/etc/farm/key.pem", null, "5"],
            [
                saved["Urls"], saved["Kestrel:Certificates:Default:Path"], saved["Kestrel:Certificates:Default:KeyPath"],
                saved["Kestrel:Certificates:Default:Password"], saved["Kestrel:Limits:MaxConcurrentConnections"],
            ]);
    }

    [Fact]
    public void Saving_creates_the_file()
    {
        StartSettings.Save(_folder, "http://localhost:5080", @"C:\Data");

        var saved = new ConfigurationManager();
        saved.AddSettingsFile(_folder);
        Assert.Equal(["http://localhost:5080", @"C:\Data"], [saved["Urls"], saved["AgFieldHub:DataFolder"]]);
    }

    [Theory]
    [InlineData("", "", "", null, "http://localhost:5080/")]
    [InlineData("http://*:5090", "", "", null, "http://localhost:5090/")]
    [InlineData("http://0.0.0.0:81;https://192.168.1.20", "", "", null, "http://localhost:81/ https://192.168.1.20/")]
    [InlineData("http://[::]:5090", "", "", null, "http://localhost:5090/")]
    [InlineData("", "8080", "8443", null, "http://localhost:8080/ https://localhost:8443/")]
    [InlineData("http://*:5090", "8080", "", null, "http://localhost:5090/")]
    [InlineData("http://*:5090", "", "", "https://*:443", "https://localhost/")]
    public void The_status_asks_where_the_server_listens(string urls, string http, string https, string? endpoint, string expected)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Urls"] = urls,
            ["HTTP_PORTS"] = http,
            ["HTTPS_PORTS"] = https,
            ["Kestrel:Endpoints:Web:Url"] = endpoint,
        }).Build();

        Assert.Equal(expected, string.Join(" ", ServerStatus.LocalAddresses(configuration)));
    }

    [Theory]
    [InlineData("""{"setupRequired":true}""", true)]
    [InlineData("<html>Another program</html>", false)]
    [InlineData("{}", false)]
    public async Task Another_program_on_the_port_is_not_AgFieldHub(string answer, bool expected)
    {
        await using var server = WebApplication.CreateSlimBuilder().Build();
        server.Urls.Add("http://127.0.0.1:0");
        server.MapGet("/{**path}", () => answer);
        await server.StartAsync(TestContext.Current.CancellationToken);

        var answered = await ServerStatus.WaitAsync(
            [new Uri(server.Urls.Single())], host: null, TimeSpan.Zero, TestContext.Current.CancellationToken);

        Assert.Equal(expected, answered is not null);
    }

    [Theory]
    [InlineData("""{ "AgFieldHub:DataFolder": "D:\\Old" }""")]
    [InlineData("""{ "agfieldhub:datafolder": "D:\\Old", "AgFieldHub": { "TrustedProxies": ["10.0.0.1"] } }""")]
    public void Saving_replaces_a_setting_however_it_is_written(string content)
    {
        File.WriteAllText(Path.Combine(_folder, StartSettings.FileName), content);

        StartSettings.Save(_folder, dataFolder: @"E:\Data");

        var saved = new ConfigurationManager();
        saved.AddSettingsFile(_folder);
        Assert.Equal(@"E:\Data", saved["AgFieldHub:DataFolder"]);
    }

    [Fact]
    public void Saving_a_certificate_replaces_one_that_is_written_differently()
    {
        File.WriteAllText(
            Path.Combine(_folder, StartSettings.FileName),
            """{ "Kestrel:Certificates:Default:Path": "a.pfx", "Kestrel": { "Certificates:Default": { "Password": "x" } } }""");

        StartSettings.Save(_folder, certificate: ("chain.pem", "key.pem"));

        var saved = new ConfigurationManager();
        saved.AddSettingsFile(_folder);
        Assert.Equal(["chain.pem", null], [saved["Kestrel:Certificates:Default:Path"], saved["Kestrel:Certificates:Default:Password"]]);
    }

    [Theory]
    [InlineData("""{ "Kestrel": { "Endpoints": { "Web": { "Url": "http://*:80" } } } }""")]
    [InlineData("""{ "Kestrel:Endpoints:Web:Url": "http://*:80" }""")]
    public void An_address_that_would_have_no_effect_is_not_saved(string content)
    {
        var file = Path.Combine(_folder, StartSettings.FileName);
        File.WriteAllText(file, content);

        Assert.Throws<SettingsException>(() => StartSettings.Save(_folder, "http://*:5090"));

        Assert.Equal(content, File.ReadAllText(file));
    }

    [Theory]
    [InlineData("http://*:5080", true)]
    [InlineData("http://+:5080", true)]
    [InlineData("http://localhost:5080", true)]
    [InlineData("http://192.168.1.10:5080;https://[::1]:443", true)]
    [InlineData("http://*:5080/fields", false)]
    [InlineData("http://*:abc", false)]
    [InlineData("http://192.168.1.300:5080", false)]
    [InlineData("http://farm:5080", false)]
    [InlineData("http://*:70000", false)]
    [InlineData("ftp://*:5080", false)]
    [InlineData("*:5080", false)]
    [InlineData("", false)]
    public void Only_addresses_to_listen_on_are_accepted(string value, bool expected) =>
        Assert.Equal(expected, StartSettings.AreAddresses(value));

    [Theory]
    [InlineData("fields.example.com;localhost")]
    [InlineData("*.example.com")]
    [InlineData("*")]
    public async Task The_status_is_answered_although_only_certain_names_are_allowed(string allowed)
    {
        await using (var app = AgFieldHubApplication.Build(
            ["--urls", "http://127.0.0.1:0", "--AllowedHosts", allowed, "--AgFieldHub:DataFolder", Path.Combine(_folder, "data")]))
        {
            await app.StartAsync(TestContext.Current.CancellationToken);

            var answered = await ServerStatus.WaitAsync(
                [new Uri(app.Urls.Single())], ServerStatus.AllowedHost(app.Configuration), TimeSpan.Zero, TestContext.Current.CancellationToken);

            Assert.NotNull(answered);
            await app.StopAsync(TestContext.Current.CancellationToken);
        }

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
    }

    [Theory]
    [InlineData("Urls", true)]
    [InlineData("HTTP_PORTS", true)]
    [InlineData("HTTPS_PORTS", true)]
    [InlineData("Kestrel:Endpoints:Web:Url", true)]
    [InlineData("Kestrel:Certificates:Default:Path", false)]
    [InlineData("AgFieldHub:DataFolder", false)]
    public void Only_settings_that_choose_an_address_replace_the_default_one(string key, bool expected)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection([new(key, "x")]).Build();

        Assert.Equal(expected, StartSettings.HasAddress(configuration));
    }
}
