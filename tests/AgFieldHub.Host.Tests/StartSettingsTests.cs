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
