using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using AgFieldHub.Storage;
using AgFieldHub.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Host.Tests;

/// <summary>The AgShare-compatible API, called over HTTP as AgOpenGPS calls it.</summary>
public sealed class AgShareApiTests(AgFieldHubFactory factory) : IClassFixture<AgFieldHubFactory>
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    [Requirement("API-01")]
    public async Task Requests_without_a_valid_API_key_are_rejected()
    {
        var device = await factory.AddUserWithDeviceAsync();
        using var withoutKey = factory.CreateClient();
        using var withUnknownKey = factory.CreateClient(device with { ApiKey = "AgFieldHub-00000000-0000-4000-8000-000000000000" });
        using var withKey = factory.CreateClient(device);

        Assert.Equal(HttpStatusCode.Unauthorized, (await withoutKey.GetAsync("/api/fields", Cancellation)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await withUnknownKey.GetAsync("/api/fields", Cancellation)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await withKey.GetAsync("/api/fields", Cancellation)).StatusCode);
    }

    [Fact]
    [Requirement("API-01")]
    public async Task Requests_with_a_revoked_API_key_are_rejected()
    {
        var device = await factory.AddUserWithDeviceAsync();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
            var stored = await db.Devices.SingleAsync(d => d.Id == device.DeviceId, Cancellation);
            stored.RevokedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(Cancellation);
        }

        using var client = factory.CreateClient(device);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/fields", Cancellation)).StatusCode);
    }

    [Fact]
    [Requirement("API-04")]
    [Requirement("VER-02")]
    public async Task A_full_upload_creates_the_field_and_later_uploads_create_versions()
    {
        var device = await factory.AddUserWithDeviceAsync();
        using var client = factory.CreateClient(device);
        var id = Guid.NewGuid();

        var first = await PutAsync(client, id, UploadJson("North field"));
        var second = await PutAsync(client, id, UploadJson("North field, extended"));

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
        var field = await db.Fields.SingleAsync(f => f.UserId == device.UserId, Cancellation);
        var versions = await db.Versions.Where(v => v.FieldId == field.Id).ToListAsync(Cancellation);
        Assert.Equal(2, versions.Count);
        Assert.All(versions, version =>
        {
            Assert.Equal(device.DeviceId, version.DeviceId);
            Assert.Equal("agshare", version.Connector);
        });
    }

    [Fact]
    [Requirement("API-02")]
    public async Task The_field_list_contains_exactly_the_users_fields()
    {
        var device = await factory.AddUserWithDeviceAsync();
        var otherDevice = await factory.AddUserWithDeviceAsync();
        using var client = factory.CreateClient(device);
        using var otherClient = factory.CreateClient(otherDevice);
        var id = Guid.NewGuid();
        await PutAsync(client, id, UploadJson("Own field"));
        await PutAsync(otherClient, Guid.NewGuid(), UploadJson("Field of another user"));

        using var list = await GetJsonAsync(client, "/api/fields");

        var field = Assert.Single(list.RootElement.EnumerateArray());
        Assert.Equal(id, field.GetProperty("Id").GetGuid());
        Assert.Equal("Own field", field.GetProperty("Name").GetString());
        Assert.Equal(47.1, field.GetProperty("Latitude").GetDouble());
        Assert.Equal(8.2, field.GetProperty("Longitude").GetDouble());
        Assert.False(field.GetProperty("IsPublic").GetBoolean());
        Assert.Equal(JsonValueKind.String, field.GetProperty("CreatedAt").ValueKind);
    }

    [Fact]
    [Requirement("API-03")]
    public async Task A_download_returns_the_current_version()
    {
        var device = await factory.AddUserWithDeviceAsync();
        using var client = factory.CreateClient(device);
        var id = Guid.NewGuid();
        await PutAsync(client, id, UploadJson("First name"));
        await PutAsync(client, id, UploadJson("Current name"));

        using var field = await GetJsonAsync(client, $"/api/fields/{id}");
        var root = field.RootElement;

        Assert.Equal(id, root.GetProperty("Id").GetGuid());
        Assert.Equal("Current name", root.GetProperty("Name").GetString());
        Assert.Equal(47.1, root.GetProperty("Latitude").GetDouble());
        var outer = Assert.Single(root.GetProperty("Boundaries").EnumerateArray());
        Assert.Equal(4, outer.GetArrayLength());
        var line = Assert.Single(root.GetProperty("AbLines").EnumerateArray());
        Assert.Equal("AB 1", line.GetProperty("Name").GetString());
        Assert.Equal("AB", line.GetProperty("Type").GetString());
    }

    [Fact]
    [Requirement("API-03")]
    [Requirement("VER-01")]
    public async Task Unknown_fields_and_fields_of_other_users_are_not_found()
    {
        var device = await factory.AddUserWithDeviceAsync();
        var otherDevice = await factory.AddUserWithDeviceAsync();
        using var client = factory.CreateClient(device);
        using var otherClient = factory.CreateClient(otherDevice);
        var id = Guid.NewGuid();
        await PutAsync(client, id, UploadJson("Own field"));

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/fields/{Guid.NewGuid()}", Cancellation)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.GetAsync($"/api/fields/{id}", Cancellation)).StatusCode);

        // The same id uploaded by the other user creates that user's own field.
        Assert.Equal(HttpStatusCode.Created, (await PutAsync(otherClient, id, UploadJson("Other user's field"))).StatusCode);
        using var own = await GetJsonAsync(client, $"/api/fields/{id}");
        Assert.Equal("Own field", own.RootElement.GetProperty("Name").GetString());
    }

    [Fact]
    [Requirement("API-08")]
    public async Task The_public_flag_is_stored_and_returned_unchanged()
    {
        var device = await factory.AddUserWithDeviceAsync();
        using var client = factory.CreateClient(device);
        var id = Guid.NewGuid();

        await PutAsync(client, id, UploadJson("Field", isPublic: true));
        using var afterTrue = await GetJsonAsync(client, $"/api/fields/{id}");
        await PutAsync(client, id, UploadJson("Field", isPublic: false));
        using var afterFalse = await GetJsonAsync(client, $"/api/fields/{id}");

        Assert.True(afterTrue.RootElement.GetProperty("IsPublic").GetBoolean());
        Assert.False(afterFalse.RootElement.GetProperty("IsPublic").GetBoolean());
    }

    [Fact]
    [Requirement("ACC-08")]
    public async Task A_new_field_without_public_flag_is_private()
    {
        var device = await factory.AddUserWithDeviceAsync();
        using var client = factory.CreateClient(device);
        var id = Guid.NewGuid();

        await PutAsync(client, id, """{ "Name": "Field", "Origin": { "Latitude": 47.1, "Longitude": 8.2 } }""");
        using var field = await GetJsonAsync(client, $"/api/fields/{id}");

        Assert.False(field.RootElement.GetProperty("IsPublic").GetBoolean());
    }

    [Fact]
    [Requirement("API-10")]
    public async Task Property_names_are_accepted_in_any_capitalisation()
    {
        var device = await factory.AddUserWithDeviceAsync();
        using var client = factory.CreateClient(device);
        var id = Guid.NewGuid();

        var response = await PutAsync(client, id, """
            { "name": "camelCase field", "isPublic": false, "origin": { "latitude": 47.1, "longitude": 8.2 },
              "boundary": { "outer": [ { "latitude": 47, "longitude": 8 }, { "latitude": 47, "longitude": 8.1 }, { "latitude": 47.1, "longitude": 8 } ], "holes": [] },
              "abLines": [] }
            """);
        using var field = await GetJsonAsync(client, $"/api/fields/{id}");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("camelCase field", field.RootElement.GetProperty("Name").GetString());
        Assert.Equal(3, field.RootElement.GetProperty("Boundaries")[0].GetArrayLength());
    }

    [Fact]
    [Requirement("VER-04")]
    public async Task The_original_is_stored_byte_for_byte()
    {
        var device = await factory.AddUserWithDeviceAsync();
        using var client = factory.CreateClient(device);
        var body = Encoding.UTF8.GetBytes(UploadJson("Original field") + "\n  ");

        using var content = new ByteArrayContent(body);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        await client.PutAsync($"/api/fields/{Guid.NewGuid()}", content, Cancellation);

        var hash = ContentHash.Compute(body);
        var file = Path.Combine(factory.DataFolderPath, "originals", hash[..2], hash[2..4], hash);
        Assert.Equal(body, await File.ReadAllBytesAsync(file, Cancellation));
    }

    [Fact]
    public async Task An_invalid_upload_is_rejected_and_stores_nothing()
    {
        var device = await factory.AddUserWithDeviceAsync();
        using var client = factory.CreateClient(device);
        var id = Guid.NewGuid();

        var response = await PutAsync(client, id, "not json");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/fields/{id}", Cancellation)).StatusCode);
    }

    [Theory]
    [InlineData("PATCH", "/boundary")]
    [InlineData("PUT", "/ablines")]
    [InlineData("DELETE", "/ablines?name=AB%201")]
    [InlineData("DELETE", "")]
    public async Task Requests_of_the_develop_client_that_M1_does_not_handle_return_404(string method, string suffix)
    {
        // The develop client falls back to a full upload when a change-only request returns 404. Any other status
        // would make it believe the change was stored (protocol document, section 3).
        var device = await factory.AddUserWithDeviceAsync();
        using var client = factory.CreateClient(device);
        var id = Guid.NewGuid();
        await PutAsync(client, id, UploadJson("Field"));

        using var request = new HttpRequestMessage(new HttpMethod(method), $"/api/fields/{id}{suffix}")
        {
            Content = new StringContent("{}", Encoding.UTF8, "application/json"),
        };
        using var response = await client.SendAsync(request, Cancellation);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    [Requirement("API-01")]
    public async Task API_keys_are_accepted_regardless_of_letter_case()
    {
        var device = await factory.AddUserWithDeviceAsync();
        using var client = factory.CreateClient(device with { ApiKey = device.ApiKey.ToUpperInvariant() });

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/fields", Cancellation)).StatusCode);
    }

    [Fact]
    [Requirement("API-10")]
    public async Task An_upload_with_a_byte_order_mark_is_accepted_and_stored_unchanged()
    {
        var device = await factory.AddUserWithDeviceAsync();
        using var client = factory.CreateClient(device);
        byte[] body = [.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(UploadJson("Field with BOM"))];

        using var content = new ByteArrayContent(body);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        var response = await client.PutAsync($"/api/fields/{Guid.NewGuid()}", content, Cancellation);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var hash = ContentHash.Compute(body);
        Assert.Equal(body, await File.ReadAllBytesAsync(Path.Combine(factory.DataFolderPath, "originals", hash[..2], hash[2..4], hash), Cancellation));
    }

    [Fact]
    [Requirement("API-10")]
    public async Task Responses_use_the_property_names_and_date_format_of_the_client_models()
    {
        var device = await factory.AddUserWithDeviceAsync();
        using var client = factory.CreateClient(device);
        var id = Guid.NewGuid();
        await PutAsync(client, id, UploadJson("Field"));

        using var list = await GetJsonAsync(client, "/api/fields");
        using var field = await GetJsonAsync(client, $"/api/fields/{id}");

        Assert.Equal(
            ["Id", "Name", "Latitude", "Longitude", "CreatedAt", "IsPublic"],
            list.RootElement[0].EnumerateObject().Select(property => property.Name));
        Assert.Equal(
            ["Id", "Name", "IsPublic", "CreatedAt", "Latitude", "Longitude", "Boundaries", "AbLines"],
            field.RootElement.EnumerateObject().Select(property => property.Name));
        Assert.Equal(["Name", "Type", "Coords"], field.RootElement.GetProperty("AbLines")[0].EnumerateObject().Select(property => property.Name));
        Assert.Equal(["Latitude", "Longitude"], field.RootElement.GetProperty("Boundaries")[0][0].EnumerateObject().Select(property => property.Name));

        // ISO 8601 with an offset, which the client reads as DateTimeOffset (confirmed with AgOpenGPS 6.8.6).
        Assert.Matches(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(\.\d+)?\+00:00$", field.RootElement.GetProperty("CreatedAt").GetString());
    }

    [Fact]
    [Requirement("VER-04")]
    public async Task All_derived_states_can_be_rebuilt_from_the_originals()
    {
        var device = await factory.AddUserWithDeviceAsync();
        using var client = factory.CreateClient(device);
        var id = Guid.NewGuid();
        await PutAsync(client, id, UploadJson("First"));
        await PutAsync(client, id, UploadJson("Second", isPublic: true));
        await PutAsync(client, Guid.NewGuid(), """{ "name": "camelCase", "origin": { "latitude": 1, "longitude": 2 } }""");

        await using var scope = factory.Services.CreateAsyncScope();
        var report = await scope.ServiceProvider.GetRequiredService<StateRebuild>().CheckAsync(Cancellation);

        Assert.True(report.CheckedVersions >= 3);
        Assert.Empty(report.Differences);
    }

    private static Task<HttpResponseMessage> PutAsync(HttpClient client, Guid id, string json) =>
        client.PutAsync($"/api/fields/{id}", new StringContent(json, Encoding.UTF8, "application/json"), Cancellation);

    private static async Task<JsonDocument> GetJsonAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, Cancellation);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(Cancellation));
    }

    private static string UploadJson(string name, bool isPublic = false) => $$"""
        {
          "Name": "{{name}}",
          "IsPublic": {{(isPublic ? "true" : "false")}},
          "Origin": { "Latitude": 47.1, "Longitude": 8.2 },
          "Boundary": {
            "Outer": [
              { "Latitude": 47.0, "Longitude": 8.0 },
              { "Latitude": 47.0, "Longitude": 8.1 },
              { "Latitude": 47.1, "Longitude": 8.1 },
              { "Latitude": 47.0, "Longitude": 8.0 }
            ],
            "Holes": []
          },
          "AbLines": [
            { "Name": "AB 1", "Type": "AB", "Coords": [ { "Latitude": 47.0, "Longitude": 8.0 }, { "Latitude": 47.1, "Longitude": 8.0 } ] }
          ]
        }
        """;
}
