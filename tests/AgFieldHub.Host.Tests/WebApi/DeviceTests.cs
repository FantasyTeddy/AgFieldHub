using System.Net;
using System.Net.Http.Headers;
using AgFieldHub.Testing;

namespace AgFieldHub.Host.Tests.WebApi;

/// <summary>Devices and their API keys in the web API.</summary>
public sealed class DeviceTests(AgFieldHubFactory factory) : IClassFixture<AgFieldHubFactory>
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    [Requirement("DEV-01")]
    [Requirement("DEV-05")]
    public async Task A_new_device_gets_a_key_that_works_with_the_AgShare_API()
    {
        var user = await factory.AddUserAsync();
        using var client = await factory.CreateLoggedInClientAsync(user);

        var created = await CreateAsync(client, "  Fendt 724  ");

        Assert.Equal("Fendt 724", created.Device.Name);
        Assert.Matches("^AgFieldHub-[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$", created.ApiKey);
        Assert.Null(created.Device.LastSeenAt);
        Assert.Equal(HttpStatusCode.OK, await ConnectionTestAsync(created.ApiKey));
    }

    [Fact]
    [Requirement("DEV-02")]
    [Requirement("DEV-03")]
    public async Task The_device_shows_its_first_contact_and_when_it_was_last_seen()
    {
        var user = await factory.AddUserAsync();
        using var client = await factory.CreateLoggedInClientAsync(user);
        var created = await CreateAsync(client, "Tractor");

        await ConnectionTestAsync(created.ApiKey);
        var first = await client.GetJsonAsync<DeviceDto>($"/app/api/devices/{created.Device.Id}");
        Assert.Equal(factory.Clock.GetUtcNow(), first.LastSeenAt);

        factory.Clock.Advance(TimeSpan.FromMinutes(3));
        await ConnectionTestAsync(created.ApiKey);
        var second = await client.GetJsonAsync<DeviceDto>($"/app/api/devices/{created.Device.Id}");
        Assert.Equal(first.LastSeenAt + TimeSpan.FromMinutes(3), second.LastSeenAt);
    }

    [Fact]
    [Requirement("DEV-05")]
    public async Task The_key_is_shown_only_when_it_is_created()
    {
        var user = await factory.AddUserAsync();
        using var client = await factory.CreateLoggedInClientAsync(user);
        var created = await CreateAsync(client, "Tractor");

        foreach (var path in new[] { "/app/api/devices", $"/app/api/devices/{created.Device.Id}" })
        {
            using var response = await client.GetAsync(path);
            var json = await response.Content.ReadAsStringAsync(Cancellation);
            Assert.DoesNotContain(created.ApiKey["AgFieldHub-".Length..], json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("apiKey", json, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    [Requirement("DEV-01")]
    public async Task Devices_are_renamed()
    {
        var user = await factory.AddUserAsync();
        using var client = await factory.CreateLoggedInClientAsync(user);
        var created = await CreateAsync(client, "Tractor");

        using var response = await client.PutAsync($"/app/api/devices/{created.Device.Id}/name", new { name = "Office PC" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var devices = await client.GetJsonAsync<DeviceDto[]>("/app/api/devices");
        Assert.Equal("Office PC", Assert.Single(devices).Name);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public async Task Empty_device_names_are_rejected(string? name)
    {
        var user = await factory.AddUserAsync();
        using var client = await factory.CreateLoggedInClientAsync(user);

        using var response = await client.PostAsync("/app/api/devices", new { name });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(await client.GetJsonAsync<DeviceDto[]>("/app/api/devices"));
    }

    [Fact]
    public async Task Names_longer_than_100_characters_are_rejected()
    {
        var user = await factory.AddUserAsync();
        using var client = await factory.CreateLoggedInClientAsync(user);
        var created = await CreateAsync(client, new string('a', 100));

        using var response = await client.PutAsync($"/app/api/devices/{created.Device.Id}/name", new { name = new string('b', 101) });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("InvalidDeviceName", (await response.Content.ReadFromJsonAsync<ApiErrorDto>(WebClient.Json, Cancellation))!.Code);
    }

    [Fact]
    [Requirement("DEV-01")]
    [Requirement("API-01")]
    public async Task A_revoked_key_is_rejected()
    {
        var user = await factory.AddUserAsync();
        using var client = await factory.CreateLoggedInClientAsync(user);
        var created = await CreateAsync(client, "Tractor");

        using var response = await client.PostAsync($"/app/api/devices/{created.Device.Id}/revoke", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull((await client.GetJsonAsync<DeviceDto>($"/app/api/devices/{created.Device.Id}")).RevokedAt);
        Assert.Equal(HttpStatusCode.Unauthorized, await ConnectionTestAsync(created.ApiKey));
    }

    [Fact]
    [Requirement("DEV-05")]
    public async Task A_new_key_replaces_the_old_one()
    {
        var user = await factory.AddUserAsync();
        using var client = await factory.CreateLoggedInClientAsync(user);
        var created = await CreateAsync(client, "Tractor");
        await client.PostAsync($"/app/api/devices/{created.Device.Id}/revoke", null);

        using var response = await client.PostAsync($"/app/api/devices/{created.Device.Id}/key", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var replaced = (await response.Content.ReadFromJsonAsync<NewDeviceDto>(WebClient.Json, Cancellation))!;
        Assert.Equal(created.Device.Id, replaced.Device.Id);
        Assert.NotEqual(created.ApiKey, replaced.ApiKey);
        Assert.Null(replaced.Device.RevokedAt);
        Assert.Equal(HttpStatusCode.Unauthorized, await ConnectionTestAsync(created.ApiKey));
        Assert.Equal(HttpStatusCode.OK, await ConnectionTestAsync(replaced.ApiKey));
    }

    /// <summary>A device shows only what it did itself, not what another device or the user did with the same field.</summary>
    [Fact]
    [Requirement("DEV-06")]
    public async Task A_device_shows_its_own_last_changes()
    {
        var user = await factory.AddUserAsync();
        var first = factory.CreateClient(await factory.AddDeviceAsync(user.Id, "Tractor"));
        var second = factory.CreateClient(await factory.AddDeviceAsync(user.Id, "Second tractor"));
        await factory.AddDeviceAsync(user.Id, "New tablet");
        using var client = await factory.CreateLoggedInClientAsync(user);
        var id = Guid.NewGuid();
        await AgShareUploads.FullUploadAsync(first, factory.Clock, id, AgShareUploads.Field("North"));
        factory.Clock.Advance(TimeSpan.FromMinutes(5));
        (await second.GetAsync($"/api/fields/{id}", Cancellation)).Dispose();
        await AgShareUploads.FullUploadAsync(second, factory.Clock, id, AgShareUploads.Field("North", side: 120));
        factory.Clock.Advance(TimeSpan.FromMinutes(5));
        await AgShareUploads.FullUploadAsync(first, factory.Clock, Guid.NewGuid(), AgShareUploads.Field("South", east: 5_000));
        var fieldId = (await client.GetJsonAsync<FieldDto[]>("/app/api/fields")).Single(field => field.Name == "South").Id;
        (await client.PostAsync($"/app/api/fields/{fieldId}/trash", null)).Dispose();
        var devices = (await client.GetJsonAsync<DeviceDto[]>("/app/api/devices")).ToDictionary(device => device.Name, device => device.Id);

        var ofFirst = await client.GetJsonAsync<ActivityDto[]>($"/app/api/devices/{devices["Tractor"]}/activity");
        var ofSecond = await client.GetJsonAsync<ActivityDto[]>($"/app/api/devices/{devices["Second tractor"]}/activity");

        Assert.Equal([("Upload", "South", 1), ("Upload", "North", 1)], ofFirst.Select(entry => (entry.Kind, entry.FieldName, entry.VersionNumber)));
        Assert.All(ofFirst, entry => Assert.Equal("Tractor", entry.DeviceName));
        Assert.Equal(("Upload", "North", 2), Assert.Single(ofSecond.Select(entry => (entry.Kind, entry.FieldName, entry.VersionNumber))));
        Assert.Empty(await client.GetJsonAsync<ActivityDto[]>($"/app/api/devices/{devices["New tablet"]}/activity"));
    }

    [Fact]
    [Requirement("DEV-06")]
    public async Task The_last_changes_of_a_device_are_limited()
    {
        var user = await factory.AddUserAsync();
        var device = factory.CreateClient(await factory.AddDeviceAsync(user.Id, "Tractor"));
        using var client = await factory.CreateLoggedInClientAsync(user);
        var id = Guid.NewGuid();
        for (var side = 100; side < 112; side++)
        {
            await AgShareUploads.FullUploadAsync(device, factory.Clock, id, AgShareUploads.Field("North", side: side));
            factory.Clock.Advance(TimeSpan.FromMinutes(5));
        }

        var deviceId = Assert.Single(await client.GetJsonAsync<DeviceDto[]>("/app/api/devices")).Id;
        var activity = await client.GetJsonAsync<ActivityDto[]>($"/app/api/devices/{deviceId}/activity");

        Assert.Equal(Enumerable.Range(3, 10).Reverse(), activity.Select(entry => entry.VersionNumber));
    }

    [Fact]
    public async Task Users_see_and_change_only_their_own_devices()
    {
        var owner = await factory.AddUserAsync();
        var other = await factory.AddUserAsync();
        using var ownerClient = await factory.CreateLoggedInClientAsync(owner);
        using var otherClient = await factory.CreateLoggedInClientAsync(other);
        var created = await CreateAsync(ownerClient, "Tractor");
        var path = $"/app/api/devices/{created.Device.Id}";

        Assert.Empty(await otherClient.GetJsonAsync<DeviceDto[]>("/app/api/devices"));
        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.GetAsync($"{path}/activity")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.PutAsync($"{path}/name", new { name = "Mine" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.PostAsync($"{path}/revoke", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.PostAsync($"{path}/key", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, await ConnectionTestAsync(created.ApiKey));
        Assert.Equal("Tractor", (await ownerClient.GetJsonAsync<DeviceDto>(path)).Name);
    }

    [Fact]
    public async Task Devices_require_a_login()
    {
        using var client = factory.CreateWebClient();
        await client.OpenAsync();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/app/api/devices")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync("/app/api/devices", new { name = "Tractor" })).StatusCode);
    }

    private static async Task<NewDeviceDto> CreateAsync(WebClient client, string name)
    {
        using var response = await client.PostAsync("/app/api/devices", new { name });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<NewDeviceDto>(WebClient.Json, Cancellation))!;
    }

    /// <summary>The connection test of AgOpenGPS: the field list with the key.</summary>
    private async Task<HttpStatusCode> ConnectionTestAsync(string apiKey)
    {
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("ApiKey", apiKey);
        using var response = await client.GetAsync("/api/fields", Cancellation);
        return response.StatusCode;
    }

    private sealed record DeviceDto(Guid Id, string Name, DateTimeOffset CreatedAt, DateTimeOffset? LastSeenAt, DateTimeOffset? RevokedAt);

    private sealed record FieldDto(Guid Id, string Name);

    private sealed record ActivityDto(string Kind, string FieldName, string? DeviceName, int VersionNumber);

    private sealed record NewDeviceDto(DeviceDto Device, string ApiKey);
}
