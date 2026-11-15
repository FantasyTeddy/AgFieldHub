using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AgFieldHub.Testing;

namespace AgFieldHub.Host.Tests;

/// <summary>
/// Replays request sequences recorded from real AgOpenGPS installations (ADR-0020) and compares every response with
/// the recorded one. The files are in RequestSequences/ and are created with the request recording developer tool.
/// </summary>
public sealed class RequestSequenceTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static readonly string SequenceFolder = Path.Combine(AppContext.BaseDirectory, "RequestSequences");

    public static TheoryData<string> Sequences =>
        new(Directory.GetFiles(SequenceFolder, "*.json").Select(Path.GetFileName).Order(StringComparer.Ordinal)!);

    [Theory]
    [MemberData(nameof(Sequences))]
    [Requirement("API-09")]
    public async Task Replays_a_recorded_sequence(string file)
    {
        var sequence = JsonSerializer.Deserialize<RequestSequence>(
            await File.ReadAllTextAsync(Path.Combine(SequenceFolder, file), TestContext.Current.CancellationToken),
            JsonOptions)!;

        await using var factory = new AgFieldHubFactory();
        var clients = new Dictionary<string, HttpClient>();
        var user = await factory.AddUserWithDeviceAsync();
        foreach (var name in sequence.Steps.Select(step => step.Device).Distinct())
        {
            var device = clients.Count == 0 ? user : await factory.AddDeviceAsync(user.UserId, name);
            clients[name] = factory.CreateClient(device);
        }

        for (var index = 0; index < sequence.Steps.Count; index++)
        {
            var step = sequence.Steps[index];
            using var request = new HttpRequestMessage(new HttpMethod(step.Method), step.Path);
            if (step.RequestBody is not null)
            {
                request.Content = new StringContent(step.RequestBody, Encoding.UTF8);
                request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };
            }

            using var response = await clients[step.Device].SendAsync(request, TestContext.Current.CancellationToken);
            var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            var where = $"step {index + 1} ({step.Device}: {step.Method} {step.Path})";

            Assert.True((int)response.StatusCode == step.Status, $"{where}: expected status {step.Status}, got {(int)response.StatusCode}.");
            if (!string.IsNullOrEmpty(step.ResponseBody))
            {
                Assert.True(
                    JsonNode.DeepEquals(WithoutVolatileValues(step.ResponseBody), WithoutVolatileValues(body)),
                    $"{where}: the response differs from the recording.\nRecorded: {step.ResponseBody}\nActual:   {body}");
            }
        }

        foreach (var client in clients.Values)
        {
            client.Dispose();
        }
    }

    /// <summary>Removes values that differ on every run, such as the creation time of a field.</summary>
    private static JsonNode? WithoutVolatileValues(string json)
    {
        var node = JsonNode.Parse(json);
        foreach (var field in node is JsonArray array ? array.OfType<JsonObject>() : node is JsonObject single ? [single] : [])
        {
            field.Remove("CreatedAt");
        }

        return node;
    }

    private sealed record RequestSequence(string Description, string Client, List<RequestStep> Steps);

    private sealed record RequestStep(string Device, string Method, string Path, string? RequestBody, int Status, string? ResponseBody);
}
