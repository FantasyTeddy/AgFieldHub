using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AgFieldHub.Core.Operations;
using AgFieldHub.Storage;
using AgFieldHub.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Host.Tests;

/// <summary>
/// Replays request sequences recorded from real AgOpenGPS installations (ADR-0020). Every response is compared with the
/// recorded one, and the resulting history of each field with the expected one. The files are in RequestSequences/ and are
/// created with the request recording developer tool.
/// </summary>
/// <remarks>
/// The server's clock follows the recorded times, so that reads are recognised as downloads (CON-01, ADR-0030) as they
/// would have been when the sequence was recorded. A step without a time follows its predecessor after one second.
/// </remarks>
public sealed class RequestSequenceTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static readonly string SequenceFolder = Path.Combine(AppContext.BaseDirectory, "RequestSequences");

    public static TheoryData<string> Sequences =>
        new(Directory.GetFiles(SequenceFolder, "*.json").Select(Path.GetFileName).Order(StringComparer.Ordinal)!);

    [Theory]
    [MemberData(nameof(Sequences))]
    [Requirement("API-09")]
    [Requirement("CON-01")]
    [Requirement("CON-04")]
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

        DateTimeOffset? previousTime = null;
        for (var index = 0; index < sequence.Steps.Count; index++)
        {
            var step = sequence.Steps[index];
            factory.Clock.Advance(step.Time is { } time && previousTime is { } previous ? time - previous : TimeSpan.FromSeconds(1));
            previousTime = step.Time ?? previousTime + TimeSpan.FromSeconds(1);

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

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
        foreach (var expected in sequence.Expected)
        {
            var field = await db.Fields.SingleAsync(f => f.UserId == user.UserId && f.ExternalId == expected.Id, TestContext.Current.CancellationToken);
            var versions = await db.Versions.CountAsync(v => v.FieldId == field.Id, TestContext.Current.CancellationToken);
            var conflicts = await db.Conflicts.CountAsync(c => c.FieldId == field.Id, TestContext.Current.CancellationToken);

            Assert.True(expected.Versions == versions, $"Field {expected.Id}: expected {expected.Versions} versions, got {versions}.");
            Assert.True(expected.Conflicts == conflicts, $"Field {expected.Id}: expected {expected.Conflicts} conflicts, got {conflicts}.");
            Assert.True(expected.Trashed == field.TrashedAt is not null, $"Field {expected.Id}: expected trashed {expected.Trashed}.");
        }

        var report = await scope.ServiceProvider.GetRequiredService<StateRebuild>().CheckAsync(TestContext.Current.CancellationToken);
        Assert.Empty(report.Differences);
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

    // Expected: the history each field must have after the sequence. Every sequence states it for all its fields.
    private sealed record RequestSequence(string Description, string Client, List<RequestStep> Steps, List<ExpectedField> Expected);

    // Time: when the request was received, if recorded.
    private sealed record RequestStep(
        string Device, string Method, string Path, string? RequestBody, int Status, string? ResponseBody, DateTimeOffset? Time);

    private sealed record ExpectedField(Guid Id, int Versions, int Conflicts, bool Trashed);
}
