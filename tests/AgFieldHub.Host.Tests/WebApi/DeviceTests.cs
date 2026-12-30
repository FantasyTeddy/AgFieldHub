using System.Net;
using System.Net.Http.Headers;
using System.Text;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using AgFieldHub.Testing;
using Microsoft.Extensions.DependencyInjection;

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

    /// <summary>The key is checked before a request waits for other writes, and the device can disappear meanwhile.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Requirement("DEV-01")]
    public async Task An_upload_that_waited_while_its_device_was_removed_is_refused(bool deleted)
    {
        var user = await factory.AddUserAsync();
        using var client = await factory.CreateLoggedInClientAsync(user);
        var created = await CreateAsync(client, "Tractor");
        await using var scope = factory.Services.CreateAsyncScope();
        var device = (await scope.ServiceProvider.GetRequiredService<DeviceOperations>().AuthenticateAsync(created.ApiKey, Cancellation)).Device!;
        using (var removal = deleted
            ? await client.DeleteAsync($"/app/api/devices/{device.Id}")
            : await client.PostAsync($"/app/api/devices/{device.Id}/revoke", null))
        {
            Assert.True(removal.IsSuccessStatusCode);
        }

        var result = await scope.ServiceProvider.GetRequiredService<FieldOperations>().StoreUploadAsync(
            device, Guid.NewGuid(), Encoding.UTF8.GetBytes(AgShareUploads.Field("North")), FormatNames.AgShareUpload, "agshare", Cancellation);

        Assert.Equal(WriteResult.DeviceRemoved, result);
        Assert.Empty(await client.GetJsonAsync<DeviceDto[]>("/app/api/fields"));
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

    /// <summary>A device that only tested the connection and downloaded a field sent nothing, so nothing refers to it.</summary>
    [Fact]
    [Requirement("DEV-01")]
    public async Task A_device_that_never_sent_anything_can_be_deleted()
    {
        var user = await factory.AddUserAsync();
        var tractor = factory.CreateClient(await factory.AddDeviceAsync(user.Id, "Tractor"));
        using var client = await factory.CreateLoggedInClientAsync(user);
        var id = Guid.NewGuid();
        await AgShareUploads.FullUploadAsync(tractor, factory.Clock, id, AgShareUploads.Field("North"));
        var created = await CreateAsync(client, "Mistake");
        var mistake = factory.CreateClient(new TestDevice(user.Id, await factory.FarmOfAsync(user.Id), created.Device.Id, created.ApiKey));
        // The way AgOpenGPS downloads a field: the list, the preview, and the field itself.
        foreach (var path in new[] { "/api/fields", $"/api/fields/{id}", $"/api/fields/{id}" })
        {
            using var read = await mistake.GetAsync(path, Cancellation);
            Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        }

        Assert.True((await client.GetJsonAsync<DeviceDto>($"/app/api/devices/{created.Device.Id}")).CanDelete);
        using var response = await client.DeleteAsync($"/app/api/devices/{created.Device.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal("Tractor", Assert.Single(await client.GetJsonAsync<DeviceDto[]>("/app/api/devices")).Name);
        Assert.Equal(HttpStatusCode.Unauthorized, await ConnectionTestAsync(created.ApiKey));
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"/app/api/devices/{created.Device.Id}")).StatusCode);
        Assert.Equal("North", Assert.Single(await client.GetJsonAsync<FieldDto[]>("/app/api/fields")).Name);
    }

    /// <summary>Also a device whose only upload changed nothing, or whose field is in the trash, stays.</summary>
    [Fact]
    [Requirement("DEV-01")]
    public async Task A_device_in_the_history_cannot_be_deleted()
    {
        var user = await factory.AddUserAsync();
        var first = factory.CreateClient(await factory.AddDeviceAsync(user.Id, "Tractor"));
        var second = factory.CreateClient(await factory.AddDeviceAsync(user.Id, "Second tractor"));
        using var client = await factory.CreateLoggedInClientAsync(user);
        var id = Guid.NewGuid();
        await AgShareUploads.FullUploadAsync(first, factory.Clock, id, AgShareUploads.Field("North"));
        factory.Clock.Advance(TimeSpan.FromMinutes(5));
        (await second.GetAsync("/api/fields", Cancellation)).Dispose();
        (await second.GetAsync($"/api/fields/{id}", Cancellation)).Dispose();
        await AgShareUploads.FullUploadAsync(second, factory.Clock, id, AgShareUploads.Field("North"));
        var fieldId = Assert.Single(await client.GetJsonAsync<FieldDto[]>("/app/api/fields")).Id;
        (await client.PostAsync($"/app/api/fields/{fieldId}/trash", null)).Dispose();

        var devices = await client.GetJsonAsync<DeviceDto[]>("/app/api/devices");

        Assert.Equal(2, devices.Length);
        foreach (var device in devices)
        {
            Assert.False(device.CanDelete);
            using var response = await client.DeleteAsync($"/app/api/devices/{device.Id}");
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Contains("DeviceInHistory", await response.Content.ReadAsStringAsync(Cancellation), StringComparison.Ordinal);
        }

        Assert.Equal(2, (await client.GetJsonAsync<DeviceDto[]>("/app/api/devices")).Length);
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

    /// <summary>Each field is listed once, with the last thing the device did to it, and the ten changed last are listed.</summary>
    [Fact]
    [Requirement("DEV-06")]
    public async Task A_device_lists_each_field_once()
    {
        var user = await factory.AddUserAsync();
        var device = factory.CreateClient(await factory.AddDeviceAsync(user.Id, "Tractor"));
        using var client = await factory.CreateLoggedInClientAsync(user);
        var ids = Enumerable.Range(0, 12).Select(_ => Guid.NewGuid()).ToArray();
        async Task UploadAsync(int index, int side)
        {
            await AgShareUploads.FullUploadAsync(device, factory.Clock, ids[index], AgShareUploads.Field($"Field {index}", side: side, east: index * 1_000));
            factory.Clock.Advance(TimeSpan.FromMinutes(5));
        }

        for (var index = 0; index < ids.Length; index++)
        {
            await UploadAsync(index, side: 100);
        }

        await UploadAsync(0, side: 120);
        await UploadAsync(0, side: 140);
        (await device.DeleteAsync($"/api/fields/{ids[5]}", Cancellation)).Dispose();

        var deviceId = Assert.Single(await client.GetJsonAsync<DeviceDto[]>("/app/api/devices")).Id;
        var changes = await client.GetJsonAsync<ActivityDto[]>($"/app/api/devices/{deviceId}/activity");

        Assert.Equal(
            ["Field 5", "Field 0", "Field 11", "Field 10", "Field 9", "Field 8", "Field 7", "Field 6", "Field 4", "Field 3"],
            changes.Select(change => change.FieldName));
        Assert.Equal(("Deletion", null), (changes[0].Kind, changes[0].VersionNumber));
        Assert.Equal(("Upload", 3), (changes[1].Kind, changes[1].VersionNumber));
    }

    /// <summary>An upload and the conflict it causes have the same time. Several fields, since their order is random.</summary>
    [Fact]
    [Requirement("DEV-06")]
    public async Task An_upload_that_caused_a_conflict_is_listed_as_the_conflict()
    {
        var user = await factory.AddUserAsync();
        var first = factory.CreateClient(await factory.AddDeviceAsync(user.Id, "Tractor"));
        var secondDevice = await factory.AddDeviceAsync(user.Id, "Second tractor");
        var second = factory.CreateClient(secondDevice);
        using var client = await factory.CreateLoggedInClientAsync(user);
        for (var index = 0; index < 6; index++)
        {
            var id = Guid.NewGuid();
            var name = $"Field {index}";
            foreach (var (device, side) in new[] { (first, 100), (second, 100), (first, 120) })
            {
                await AgShareUploads.FullUploadAsync(device, factory.Clock, id, AgShareUploads.Field(name, side: side, east: index * 1_000));
                factory.Clock.Advance(TimeSpan.FromMinutes(5));
            }

            await AgShareUploads.PatchBoundaryAsync(second, id, AgShareUploads.Field(name, side: 150, east: index * 1_000));
            factory.Clock.Advance(TimeSpan.FromMinutes(5));
        }

        var changes = await client.GetJsonAsync<ActivityDto[]>($"/app/api/devices/{secondDevice.DeviceId}/activity");

        Assert.Equal(6, changes.Length);
        Assert.All(changes, change => Assert.Equal(("Conflict", 3), (change.Kind, change.VersionNumber)));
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
        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.DeleteAsync(path)).StatusCode);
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

    private sealed record DeviceDto(Guid Id, string Name, DateTimeOffset CreatedAt, DateTimeOffset? LastSeenAt, DateTimeOffset? RevokedAt, bool CanDelete);

    private sealed record FieldDto(Guid Id, string Name);

    private sealed record ActivityDto(string Kind, string FieldName, string? DeviceName, int? VersionNumber);

    private sealed record NewDeviceDto(DeviceDto Device, string ApiKey);
}
