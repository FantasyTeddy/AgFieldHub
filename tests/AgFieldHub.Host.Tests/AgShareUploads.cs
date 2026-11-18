using System.Net;
using System.Text;
using System.Text.Json;

namespace AgFieldHub.Host.Tests;

/// <summary>Complete fields in the AgShare upload format, for tests that need fields on the server.</summary>
public static class AgShareUploads
{
    private const double MetresPerDegree = 111_320;

    /// <summary>
    /// A field with a square boundary of the given side, whose south-west corner is <paramref name="east"/> metres east of a
    /// fixed point, and the given east-west guidance lines of 100 m (name, metres north of the corner).
    /// </summary>
    public static string Field(string name, double side = 100, double east = 0, params (string Name, double North)[] lines)
    {
        const double latitude = 47;
        var longitude = 8 + (east / (MetresPerDegree * Math.Cos(latitude * Math.PI / 180)));
        var dLat = side / MetresPerDegree;
        var dLon = side / (MetresPerDegree * Math.Cos(latitude * Math.PI / 180));
        // Guidance lines are 100 m long, whatever the size of the boundary, so that changing one does not change the other.
        var lineLength = 100 / (MetresPerDegree * Math.Cos(latitude * Math.PI / 180));
        static object Point(double lat, double lon) => new { Latitude = lat, Longitude = lon };
        return JsonSerializer.Serialize(new
        {
            Name = name,
            IsPublic = false,
            Origin = Point(latitude, longitude),
            Boundary = new
            {
                Outer = new[]
                {
                    Point(latitude, longitude),
                    Point(latitude, longitude + dLon),
                    Point(latitude + dLat, longitude + dLon),
                    Point(latitude + dLat, longitude),
                    Point(latitude, longitude),
                },
                Holes = Array.Empty<object>(),
            },
            AbLines = lines.Select(line => new
            {
                line.Name,
                Type = "AB",
                Coords = new[]
                {
                    Point(latitude + (line.North / MetresPerDegree), longitude),
                    Point(latitude + (line.North / MetresPerDegree), longitude + lineLength),
                },
            }),
        });
    }

    /// <summary>
    /// A complete upload as AgOpenGPS sends it: the field list, a read of the field for its public flag, then the upload
    /// (protocol document, section 11). The read counts as one of the device's possible bases (ADR-0032).
    /// </summary>
    public static async Task FullUploadAsync(HttpClient device, TestClock clock, Guid externalId, string json)
    {
        (await device.GetAsync("/api/fields", TestContext.Current.CancellationToken)).Dispose();
        (await device.GetAsync($"/api/fields/{externalId}", TestContext.Current.CancellationToken)).Dispose();
        clock.Advance(TimeSpan.FromSeconds(1));
        await UploadAsync(device, externalId, json);
    }

    /// <summary>
    /// A changed boundary as the AgOpenGPS development version sends it right after the change, without reading the field
    /// first: only the boundary of the given field (protocol document, section 12).
    /// </summary>
    public static Task PatchBoundaryAsync(HttpClient device, Guid externalId, string json) =>
        SendPartAsync(device, HttpMethod.Patch, $"/api/fields/{externalId}/boundary", JsonElement.Parse(json).GetProperty("Boundary"));

    /// <summary>
    /// A changed guidance line as the AgOpenGPS development version sends it right after the change, without reading the field
    /// first: the first guidance line of the given field (protocol document, section 12).
    /// </summary>
    public static Task PutLineAsync(HttpClient device, Guid externalId, string json) =>
        SendPartAsync(device, HttpMethod.Put, $"/api/fields/{externalId}/ablines", JsonElement.Parse(json).GetProperty("AbLines")[0]);

    /// <summary>
    /// A deleted guidance line as the AgOpenGPS development version sends it right after the deletion, without reading the
    /// field first (protocol document, section 12).
    /// </summary>
    public static async Task DeleteLineAsync(HttpClient device, Guid externalId, string name)
    {
        using var response = await device.DeleteAsync(
            $"/api/fields/{externalId}/ablines?name={Uri.EscapeDataString(name)}", TestContext.Current.CancellationToken);
        Assert.True(response.IsSuccessStatusCode, response.StatusCode.ToString());
    }

    /// <summary>The download dialog shows the field as a preview: the field list and a read, without opening the field.</summary>
    public static async Task PreviewAsync(HttpClient device, Guid externalId)
    {
        (await device.GetAsync("/api/fields", TestContext.Current.CancellationToken)).Dispose();
        (await device.GetAsync($"/api/fields/{externalId}", TestContext.Current.CancellationToken)).Dispose();
    }

    private static async Task SendPartAsync(HttpClient device, HttpMethod method, string path, JsonElement part)
    {
        using var request = new HttpRequestMessage(method, path)
        {
            Content = new StringContent(part.GetRawText(), Encoding.UTF8, "application/json"),
        };
        using var response = await device.SendAsync(request, TestContext.Current.CancellationToken);
        Assert.True(response.IsSuccessStatusCode, response.StatusCode.ToString());
    }

    /// <summary>Uploads a complete field as a device does, and checks that it was accepted.</summary>
    public static async Task UploadAsync(HttpClient device, Guid externalId, string json)
    {
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await device.PutAsync($"/api/fields/{externalId}", content, TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode is HttpStatusCode.OK or HttpStatusCode.Created or HttpStatusCode.NoContent, response.StatusCode.ToString());
    }
}
