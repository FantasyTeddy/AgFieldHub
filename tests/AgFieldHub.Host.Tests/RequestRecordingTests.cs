using System.Text;
using System.Text.Json;

namespace AgFieldHub.Host.Tests;

public sealed class RequestRecordingTests
{
    private const string Upload = """{ "Name": "Recorded field", "Origin": { "Latitude": 47.1, "Longitude": 8.2 } }""";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Records_requests_and_responses_without_the_API_key()
    {
        await using var factory = new AgFieldHubFactory { Settings = { ["AgFieldHub:Recording:Enabled"] = "true" } };
        var device = await factory.AddUserWithDeviceAsync();
        using var client = factory.CreateClient(device);
        var id = Guid.NewGuid();

        await client.PutAsync($"/api/fields/{id}", new StringContent(Upload, Encoding.UTF8, "application/json"), Cancellation);
        await client.GetAsync($"/api/fields/{id}", Cancellation);

        var files = Directory.GetFiles(Path.Combine(factory.DataFolderPath, "recordings"), "*.json", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal)
            .ToList();
        Assert.Equal(2, files.Count);

        var put = await File.ReadAllTextAsync(files[0], Cancellation);
        Assert.DoesNotContain(device.ApiKey, put, StringComparison.Ordinal);
        using var json = JsonDocument.Parse(put);
        var request = json.RootElement.GetProperty("Request");
        Assert.Equal("PUT", request.GetProperty("Method").GetString());
        Assert.Equal(Upload, request.GetProperty("Body").GetString());
        Assert.Equal("ApiKey (removed)", request.GetProperty("Headers").GetProperty("Authorization").GetString());
        Assert.Equal(201, json.RootElement.GetProperty("Response").GetProperty("Status").GetInt32());

        var get = await File.ReadAllTextAsync(files[1], Cancellation);
        Assert.Contains("Recorded field", get, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cannot_be_switched_on_outside_the_Development_environment()
    {
        await using var factory = new AgFieldHubFactory
        {
            Environment = "Production",
            Settings = { ["AgFieldHub:Recording:Enabled"] = "true" },
        };
        var device = await factory.AddUserWithDeviceAsync();
        using var client = factory.CreateClient(device);

        await client.PutAsync($"/api/fields/{Guid.NewGuid()}", new StringContent(Upload, Encoding.UTF8, "application/json"), Cancellation);

        Assert.False(Directory.Exists(Path.Combine(factory.DataFolderPath, "recordings")));
    }

    [Fact]
    public async Task Is_off_by_default()
    {
        await using var factory = new AgFieldHubFactory();
        var device = await factory.AddUserWithDeviceAsync();
        using var client = factory.CreateClient(device);

        await client.GetAsync("/api/fields", Cancellation);

        Assert.False(Directory.Exists(Path.Combine(factory.DataFolderPath, "recordings")));
    }
}
