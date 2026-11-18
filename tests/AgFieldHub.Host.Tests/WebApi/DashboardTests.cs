using AgFieldHub.Testing;

namespace AgFieldHub.Host.Tests.WebApi;

/// <summary>The dashboard: what needs attention, recent activity, the devices and the number of fields (UI-02).</summary>
[Requirement("UI-02")]
public sealed class DashboardTests(AgFieldHubFactory factory) : IClassFixture<AgFieldHubFactory>
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_new_account_has_an_empty_dashboard()
    {
        using var client = await factory.CreateLoggedInClientAsync(await factory.AddUserAsync());

        var dashboard = await client.GetJsonAsync<DashboardDto>("/app/api/dashboard");

        Assert.Equal(0, dashboard.FieldCount);
        Assert.Empty(dashboard.Devices);
        Assert.Empty(dashboard.Conflicts);
        Assert.Empty(dashboard.PossibleDuplicates);
        Assert.Empty(dashboard.OpenEntries);
        Assert.Empty(dashboard.Activity);
    }

    /// <summary>
    /// Two devices, fields with a conflict, a notice, an attention entry, a pair of possible duplicates and a field in the
    /// trash; and another user's fields, which never show.
    /// </summary>
    [Fact]
    [Requirement("CON-06")]
    [Requirement("VER-07")]
    public async Task The_dashboard_shows_what_needs_attention_and_leaves_out_the_trash_and_other_users()
    {
        var user = await factory.AddUserAsync();
        var first = factory.CreateClient(await factory.AddDeviceAsync(user.Id, "Tractor"));
        var second = factory.CreateClient(await factory.AddDeviceAsync(user.Id, "Second tractor"));
        await factory.AddDeviceAsync(user.Id, "Old tablet");
        using var client = await factory.CreateLoggedInClientAsync(user);
        var revoke = (await client.GetJsonAsync<DeviceDto[]>("/app/api/devices")).Single(device => device.Name == "Old tablet");
        (await client.PostAsync($"/app/api/devices/{revoke.Id}/revoke", null)).Dispose();

        // North: a conflict (the development version sends its boundary without a read).
        var north = Guid.NewGuid();
        await AgShareUploads.FullUploadAsync(first, factory.Clock, north, AgShareUploads.Field("North"));
        (await second.GetAsync($"/api/fields/{north}", Cancellation)).Dispose();
        factory.Clock.Advance(TimeSpan.FromHours(1));
        await AgShareUploads.FullUploadAsync(first, factory.Clock, north, AgShareUploads.Field("North", side: 120));
        await AgShareUploads.PatchBoundaryAsync(second, north, AgShareUploads.Field("North", side: 150));
        factory.Clock.Advance(TimeSpan.FromHours(1));

        // South: a notice and an attention entry (complete uploads with a read before them).
        var south = Guid.NewGuid();
        await AgShareUploads.FullUploadAsync(first, factory.Clock, south, AgShareUploads.Field("South", east: 5_000));
        (await second.GetAsync($"/api/fields/{south}", Cancellation)).Dispose();
        factory.Clock.Advance(TimeSpan.FromHours(1));
        await AgShareUploads.FullUploadAsync(first, factory.Clock, south, AgShareUploads.Field("South", side: 120, east: 5_000));
        factory.Clock.Advance(TimeSpan.FromHours(1));
        await AgShareUploads.FullUploadAsync(second, factory.Clock, south, AgShareUploads.Field("South", side: 150, east: 5_000));
        factory.Clock.Advance(TimeSpan.FromHours(1));
        await AgShareUploads.FullUploadAsync(first, factory.Clock, south, AgShareUploads.Field("South", side: 120, east: 5_000));
        factory.Clock.Advance(TimeSpan.FromHours(1));

        // East and East copy overlap; Gone is in the trash, with an open notice of its own that must not count.
        await AgShareUploads.FullUploadAsync(first, factory.Clock, Guid.NewGuid(), AgShareUploads.Field("East", east: 10_000));
        await AgShareUploads.FullUploadAsync(first, factory.Clock, Guid.NewGuid(), AgShareUploads.Field("East copy", east: 10_050));
        var gone = Guid.NewGuid();
        await AgShareUploads.FullUploadAsync(first, factory.Clock, gone, AgShareUploads.Field("Gone", east: 20_000));
        (await second.GetAsync($"/api/fields/{gone}", Cancellation)).Dispose();
        factory.Clock.Advance(TimeSpan.FromHours(1));
        await AgShareUploads.FullUploadAsync(first, factory.Clock, gone, AgShareUploads.Field("Gone", side: 120, east: 20_000));
        factory.Clock.Advance(TimeSpan.FromHours(1));
        await AgShareUploads.FullUploadAsync(second, factory.Clock, gone, AgShareUploads.Field("Gone", side: 150, east: 20_000));
        (await first.DeleteAsync($"/api/fields/{gone}", Cancellation)).Dispose();

        // Another user's field.
        var stranger = await factory.AddUserAsync();
        await AgShareUploads.FullUploadAsync(
            factory.CreateClient(await factory.AddDeviceAsync(stranger.Id, "Stranger")), factory.Clock, Guid.NewGuid(), AgShareUploads.Field("Foreign"));

        var dashboard = await client.GetJsonAsync<DashboardDto>("/app/api/dashboard");

        Assert.Equal(4, dashboard.FieldCount);
        Assert.Equal("North", Assert.Single(dashboard.Conflicts).FieldName);
        var duplicate = Assert.Single(dashboard.PossibleDuplicates);
        Assert.Equal(["East", "East copy"], new[] { duplicate.Name, duplicate.OtherName }.Order(StringComparer.Ordinal));
        var entries = Assert.Single(dashboard.OpenEntries);
        Assert.Equal(("South", 1, 1), (entries.FieldName, entries.Notices, entries.AttentionEntries));
        Assert.Equal(["Second tractor", "Tractor"], dashboard.Devices.Select(device => device.Name));
        Assert.All(dashboard.Devices, device => Assert.NotNull(device.LastSeenAt));
        Assert.DoesNotContain(dashboard.Activity, activity => activity.FieldName == "Foreign");
    }

    /// <summary>Recent activity, newest first and limited, with devices and the user's own actions.</summary>
    [Fact]
    public async Task Recent_activity_is_newest_first_and_names_devices_and_the_web_interface()
    {
        var user = await factory.AddUserAsync();
        var device = factory.CreateClient(await factory.AddDeviceAsync(user.Id, "Tractor"));
        using var client = await factory.CreateLoggedInClientAsync(user);
        var id = Guid.NewGuid();
        for (var side = 100; side < 120; side++)
        {
            await AgShareUploads.FullUploadAsync(device, factory.Clock, id, AgShareUploads.Field("North", side: side));
            factory.Clock.Advance(TimeSpan.FromMinutes(5));
        }

        var fieldId = (await client.GetJsonAsync<FieldDto[]>("/app/api/fields")).Single().Id;
        (await client.PostAsync($"/app/api/fields/{fieldId}/trash", null)).Dispose();

        var activity = (await client.GetJsonAsync<DashboardDto>("/app/api/dashboard")).Activity;

        Assert.Equal(15, activity.Length);
        Assert.Equal(("Deletion", (string?)null, (Guid?)null), (activity[0].Kind, activity[0].DeviceName, activity[0].DeviceId));
        Assert.Equal(("Upload", "Tractor", 20), (activity[1].Kind, activity[1].DeviceName, activity[1].VersionNumber!.Value));
        Assert.Equal(activity.OrderByDescending(entry => entry.Time).Select(entry => entry.Time), activity.Select(entry => entry.Time));
    }

    private sealed record FieldDto(Guid Id);

    private sealed record DeviceDto(Guid Id, string Name);

    private sealed record ConflictDto(Guid FieldId, string FieldName);

    private sealed record DuplicateDto(string Name, string OtherName);

    private sealed record EntriesDto(string FieldName, int Notices, int AttentionEntries);

    private sealed record DashboardDeviceDto(string Name, DateTimeOffset? LastSeenAt);

    private sealed record ActivityDto(DateTimeOffset Time, string Kind, string FieldName, Guid? DeviceId, string? DeviceName, int? VersionNumber);

    private sealed record DashboardDto(
        int FieldCount,
        ConflictDto[] Conflicts,
        DuplicateDto[] PossibleDuplicates,
        EntriesDto[] OpenEntries,
        DashboardDeviceDto[] Devices,
        ActivityDto[] Activity);
}
