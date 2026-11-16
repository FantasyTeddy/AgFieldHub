using System.Net;
using System.Text;
using System.Text.Json;
using AgFieldHub.Core.Domain;
using AgFieldHub.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Host.Tests.Simulation;

/// <summary>The real server, called over HTTP as AgOpenGPS calls it. Each instance uses its own user, devices and field.</summary>
public sealed class HttpSimServer : ISimServer
{
    private readonly AgFieldHubFactory _factory;
    private readonly List<HttpClient> _clients;
    private readonly Guid _userId;
    private readonly Guid _fieldId = Guid.NewGuid();
    // Identifiers are time-ordered, but not ordered within the same millisecond: remember which records were reported.
    private readonly HashSet<Guid> _seen = [];
    private readonly Random _random = new(1);

    private HttpSimServer(AgFieldHubFactory factory, Guid userId, List<HttpClient> clients)
    {
        _factory = factory;
        _userId = userId;
        _clients = clients;
    }

    public string Description => "current server (HTTP)";

    public static async Task<HttpSimServer> CreateAsync(AgFieldHubFactory factory, int devices)
    {
        var first = await factory.AddUserWithDeviceAsync();
        var clients = new List<HttpClient> { factory.CreateClient(first) };
        for (var i = 1; i < devices; i++)
        {
            clients.Add(factory.CreateClient(await factory.AddDeviceAsync(first.UserId, $"Device {i}")));
        }

        return new HttpSimServer(factory, first.UserId, clients);
    }

    public async Task ListAsync(int device)
    {
        using var response = await _clients[device].GetAsync("/api/fields", Cancellation);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    public async Task<SimState?> GetAsync(int device)
    {
        using var response = await _clients[device].GetAsync($"/api/fields/{_fieldId}", Cancellation);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));
        var root = json.RootElement;
        var rings = root.GetProperty("Boundaries").EnumerateArray().Select(ToPoints).ToList();
        var field = new FieldState(
            root.GetProperty("Name").GetString()!,
            new GeoPoint(root.GetProperty("Latitude").GetDouble(), root.GetProperty("Longitude").GetDouble()),
            rings.Count == 0 ? null : new Boundary(rings[0], [.. rings.Skip(1)]),
            [.. root.GetProperty("AbLines").EnumerateArray().Select(line =>
                new GuidanceLine(line.GetProperty("Name").GetString()!, GuidanceLineType.AB, ToPoints(line.GetProperty("Coords"))))]);
        return SimGeometry.FromFieldState(field);
    }

    public Task<int> PutAsync(int device, SimState state)
    {
        var field = Jitter(SimGeometry.ToFieldState(state));
        var json = JsonSerializer.Serialize(new
        {
            field.Name,
            IsPublic = false,
            Origin = Coordinate(field.Origin),
            Boundary = new { Outer = field.Boundary?.Outer.Select(Coordinate) ?? [], Holes = Holes(field.Boundary) },
            AbLines = field.GuidanceLines.Select(Line),
        });
        return SendAsync(device, HttpMethod.Put, string.Empty, json);
    }

    public Task<int> PatchBoundaryAsync(int device, string? boundary)
    {
        var field = SimGeometry.ToFieldState(SimState.Empty.With(SimState.Boundary, boundary));
        return SendAsync(device, HttpMethod.Patch, "/boundary", JsonSerializer.Serialize(new
        {
            Outer = field.Boundary?.Outer.Select(Coordinate) ?? [],
            Holes = Holes(field.Boundary),
        }));
    }

    public Task<int> PutLineAsync(int device, string name, string line)
    {
        var field = Jitter(SimGeometry.ToFieldState(SimState.Empty.With(SimState.LinePrefix + name, line)));
        return SendAsync(device, HttpMethod.Put, "/ablines", JsonSerializer.Serialize(Line(Assert.Single(field.GuidanceLines))));
    }

    public Task<int> DeleteLineAsync(int device, string name) =>
        SendAsync(device, HttpMethod.Delete, $"/ablines?name={Uri.EscapeDataString(name)}", null);

    public Task<int> DeleteFieldAsync(int device) => SendAsync(device, HttpMethod.Delete, string.Empty, null);

    public async Task<(int Versions, int Receipts)> CountsAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
        var field = await db.Fields.AsNoTracking().SingleOrDefaultAsync(f => f.UserId == _userId && f.ExternalId == _fieldId, Cancellation);
        if (field is null)
        {
            return (0, 0);
        }

        return (await db.Versions.CountAsync(v => v.FieldId == field.Id, Cancellation), await db.Receipts.CountAsync(r => r.FieldId == field.Id, Cancellation));
    }

    public Task AdvanceAsync(TimeSpan time)
    {
        _factory.Clock.Advance(time);
        return Task.CompletedTask;
    }

    public async Task<SimState?> CurrentAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
        var field = await db.Fields.AsNoTracking().SingleOrDefaultAsync(f => f.UserId == _userId && f.ExternalId == _fieldId, Cancellation);
        if (field is null || field.TrashedAt is not null)
        {
            return null;
        }

        var version = await db.Versions.AsNoTracking().SingleAsync(v => v.Id == field.CurrentVersionId, Cancellation);
        return SimGeometry.FromFieldState(version.State);
    }

    public async Task<IReadOnlyList<SimFlag>> TakeFlagsAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
        var field = await db.Fields.AsNoTracking().SingleOrDefaultAsync(f => f.UserId == _userId && f.ExternalId == _fieldId, Cancellation);
        if (field is null)
        {
            return [];
        }

        var conflicts = await db.Conflicts.AsNoTracking().Where(c => c.FieldId == field.Id).ToListAsync(Cancellation);
        var receipts = await db.Receipts.AsNoTracking().Where(r => r.FieldId == field.Id).ToListAsync(Cancellation);
        var flags = conflicts.Where(c => _seen.Add(c.Id)).SelectMany(c => c.Parts).Select(part => new SimFlag(part, FlagKind.Conflict))
            .Concat(receipts.Where(r => _seen.Add(r.Id)).SelectMany(r =>
                r.NoticeParts.Select(part => new SimFlag(part, FlagKind.Notice))
                    .Concat(r.AttentionParts.Select(part => new SimFlag(part, FlagKind.Attention)))))
            .Select(flag => flag with { Part = ToSimPart(flag.Part) })
            .ToList();
        return flags;
    }

    public ValueTask DisposeAsync()
    {
        foreach (var client in _clients)
        {
            client.Dispose();
        }

        return ValueTask.CompletedTask;
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <summary>The server's part keys ("line:N1") are the simulation's part keys; the boundary and name have the same keys too.</summary>
    private static string ToSimPart(string part) => part;

    private async Task<int> SendAsync(int device, HttpMethod method, string suffix, string? json)
    {
        using var request = new HttpRequestMessage(method, $"/api/fields/{_fieldId}{suffix}");
        if (json is not null)
        {
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        using var response = await _clients[device].SendAsync(request, Cancellation);
        return (int)response.StatusCode;
    }

    /// <summary>
    /// Moves every point by a few millimetres, as a download and upload round trip can (CON-03): the server must treat the values
    /// as unchanged.
    /// </summary>
    private FieldState Jitter(FieldState field)
    {
        GeoPoint Move(GeoPoint point)
        {
            // About 0 to 4 mm in each direction.
            const double degrees = 0.004 / 111_000;
            return new GeoPoint(point.Latitude + (_random.NextDouble() * degrees), point.Longitude + (_random.NextDouble() * degrees));
        }

        List<GeoPoint> MoveAll(IReadOnlyList<GeoPoint> points) => [.. points.Select(Move)];

        return field with
        {
            Origin = Move(field.Origin),
            Boundary = field.Boundary is { } boundary ? new Boundary(MoveAll(boundary.Outer), [.. boundary.Holes.Select(MoveAll)]) : null,
            GuidanceLines = [.. field.GuidanceLines.Select(line => line with { Points = MoveAll(line.Points) })],
        };
    }

    private static List<GeoPoint> ToPoints(JsonElement points) =>
        [.. points.EnumerateArray().Select(point => new GeoPoint(point.GetProperty("Latitude").GetDouble(), point.GetProperty("Longitude").GetDouble()))];

    private static object Coordinate(GeoPoint point) => new { point.Latitude, point.Longitude };

    private static IEnumerable<object> Holes(Boundary? boundary) => boundary?.Holes.Select(hole => hole.Select(Coordinate)) ?? [];

    private static object Line(GuidanceLine line) => new { line.Name, Type = "AB", Coords = line.Points.Select(Coordinate) };
}
