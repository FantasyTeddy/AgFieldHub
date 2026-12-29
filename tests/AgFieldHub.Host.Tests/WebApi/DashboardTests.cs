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

        // A field in the trash with a conflict, which must not count.
        var trashedConflict = Guid.NewGuid();
        await AgShareUploads.FullUploadAsync(first, factory.Clock, trashedConflict, AgShareUploads.Field("Trashed conflict", east: 30_000));
        (await second.GetAsync($"/api/fields/{trashedConflict}", Cancellation)).Dispose();
        factory.Clock.Advance(TimeSpan.FromHours(1));
        await AgShareUploads.FullUploadAsync(first, factory.Clock, trashedConflict, AgShareUploads.Field("Trashed conflict", side: 120, east: 30_000));
        await AgShareUploads.PatchBoundaryAsync(second, trashedConflict, AgShareUploads.Field("Trashed conflict", side: 150, east: 30_000));
        (await first.DeleteAsync($"/api/fields/{trashedConflict}", Cancellation)).Dispose();
        factory.Clock.Advance(TimeSpan.FromHours(1));

        // Another user with a conflict and a notice of their own.
        var stranger = await factory.AddUserAsync();
        await ConflictAndNoticeAsync(stranger.Id);

        var dashboard = await client.GetJsonAsync<DashboardDto>("/app/api/dashboard");

        Assert.Equal(4, dashboard.FieldCount);
        // The development version uploads the boundary again without knowing the first tractor's change.
        var conflict = Assert.Single(dashboard.Conflicts);
        Assert.Equal("North", conflict.FieldName);
        Assert.Equal(("Second tractor", "Tractor"), (conflict.Upload.DeviceName, conflict.Other.DeviceName));
        Assert.Equal([new PartDto("Boundary", null)], conflict.Parts);
        var duplicate = Assert.Single(dashboard.PossibleDuplicates);
        // In the order of their names, whichever has the smaller id.
        Assert.Equal(("East", "East copy"), (duplicate.Name, duplicate.OtherName));
        var entries = Assert.Single(dashboard.OpenEntries);
        Assert.Equal(("South", 1, 1), (entries.FieldName, entries.Notices, entries.AttentionEntries));
        Assert.Equal(["Second tractor", "Tractor"], dashboard.Devices.Select(device => device.Name));
        Assert.All(dashboard.Devices, device => Assert.NotNull(device.LastSeenAt));
        Assert.DoesNotContain(dashboard.Activity, activity => activity.FieldName == "Foreign");

        // The bell in the header lists the same (UI-03); a user who is not an admin sees no server problems.
        var attention = await client.GetJsonAsync<AttentionDto>("/app/api/attention");
        Assert.Equal(dashboard.Conflicts.Select(open => (open.FieldId, open.FieldName)), attention.Conflicts.Select(open => (open.FieldId, open.FieldName)));
        Assert.Equal(dashboard.PossibleDuplicates, attention.PossibleDuplicates);
        Assert.Equal(dashboard.OpenEntries, attention.OpenEntries);
        Assert.Null(attention.Backups);
    }

    /// <summary>
    /// A pair marked as not the same field is no longer shown, on the dashboard and in the field list, until one of the two
    /// changes its boundary (the user's decision).
    /// </summary>
    [Fact]
    [Requirement("VER-07")]
    public async Task A_pair_marked_as_different_fields_stays_hidden_until_one_changes()
    {
        var user = await factory.AddUserAsync();
        var device = factory.CreateClient(await factory.AddDeviceAsync(user.Id, "Tractor"));
        using var client = await factory.CreateLoggedInClientAsync(user);
        var east = Guid.NewGuid();
        await AgShareUploads.FullUploadAsync(device, factory.Clock, east, AgShareUploads.Field("East"));
        await AgShareUploads.FullUploadAsync(device, factory.Clock, Guid.NewGuid(), AgShareUploads.Field("East copy", east: 50));
        var pair = Assert.Single((await client.GetJsonAsync<DashboardDto>("/app/api/dashboard")).PossibleDuplicates);

        using var response = await client.PostAsync($"/app/api/fields/{pair.FieldId}/duplicates/{pair.OtherFieldId}/dismiss", null);

        Assert.Equal(System.Net.HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty((await client.GetJsonAsync<DashboardDto>("/app/api/dashboard")).PossibleDuplicates);
        Assert.All(await client.GetJsonAsync<FieldListDto[]>("/app/api/fields"), field => Assert.Empty(field.PossibleDuplicates));

        // A new line changes nothing about the pair; a changed boundary brings it back.
        factory.Clock.Advance(TimeSpan.FromHours(1));
        await AgShareUploads.FullUploadAsync(device, factory.Clock, east, AgShareUploads.Field("East", lines: ("AB 1", 10)));
        Assert.Empty((await client.GetJsonAsync<DashboardDto>("/app/api/dashboard")).PossibleDuplicates);
        await AgShareUploads.FullUploadAsync(device, factory.Clock, east, AgShareUploads.Field("East", side: 120, lines: ("AB 1", 10)));
        Assert.Single((await client.GetJsonAsync<DashboardDto>("/app/api/dashboard")).PossibleDuplicates);
    }

    [Fact]
    [Requirement("VER-07")]
    public async Task Only_the_users_own_fields_can_be_marked_as_different()
    {
        var user = await factory.AddUserAsync();
        var device = factory.CreateClient(await factory.AddDeviceAsync(user.Id, "Tractor"));
        using var client = await factory.CreateLoggedInClientAsync(user);
        await AgShareUploads.FullUploadAsync(device, factory.Clock, Guid.NewGuid(), AgShareUploads.Field("East"));
        await AgShareUploads.FullUploadAsync(device, factory.Clock, Guid.NewGuid(), AgShareUploads.Field("East copy", east: 50));
        var pair = Assert.Single((await client.GetJsonAsync<DashboardDto>("/app/api/dashboard")).PossibleDuplicates);
        using var stranger = await factory.CreateLoggedInClientAsync(await factory.AddUserAsync());

        using var response = await stranger.PostAsync($"/app/api/fields/{pair.FieldId}/duplicates/{pair.OtherFieldId}/dismiss", null);

        Assert.Equal(System.Net.HttpStatusCode.NotFound, response.StatusCode);
        Assert.Single((await client.GetJsonAsync<DashboardDto>("/app/api/dashboard")).PossibleDuplicates);
    }

    /// <summary>The cached duplicates follow new fields, and handled entries leave the summary.</summary>
    [Fact]
    [Requirement("CON-06")]
    public async Task The_summary_follows_new_fields_and_handled_entries()
    {
        var user = await factory.AddUserAsync();
        await ConflictAndNoticeAsync(user.Id);
        using var client = await factory.CreateLoggedInClientAsync(user);
        var before = await client.GetJsonAsync<DashboardDto>("/app/api/dashboard");
        Assert.Empty(before.PossibleDuplicates);
        Assert.Single(before.OpenEntries);

        var device = factory.CreateClient(await factory.AddDeviceAsync(user.Id, "Third tractor"));
        await AgShareUploads.FullUploadAsync(device, factory.Clock, Guid.NewGuid(), AgShareUploads.Field("Overlapping", east: 5_050));
        var fieldId = before.OpenEntries[0].FieldId;
        var entries = await client.GetJsonAsync<EntriesDto2>($"/app/api/fields/{fieldId}/entries");
        (await client.PostAsync(
            $"/app/api/fields/{fieldId}/entries/{entries.Entries[0].ReceiptId}/Notice/handle",
            new { action = "Confirmed", currentVersionId = entries.CurrentVersionId })).Dispose();

        var after = await client.GetJsonAsync<DashboardDto>("/app/api/dashboard");
        Assert.Single(after.PossibleDuplicates);
        Assert.Empty(after.OpenEntries);
        Assert.Equal(before.FieldCount + 1, after.FieldCount);
    }

    /// <summary>
    /// A conflicting upload records its upload and its conflict at the same time; their order is the same on every request,
    /// and a revoked device is still named.
    /// </summary>
    [Fact]
    public async Task Activity_of_the_same_time_keeps_its_order_and_names_revoked_devices()
    {
        var user = await factory.AddUserAsync();
        await ConflictAndNoticeAsync(user.Id);
        using var client = await factory.CreateLoggedInClientAsync(user);
        var devices = await client.GetJsonAsync<DeviceDto[]>("/app/api/devices");
        (await client.PostAsync($"/app/api/devices/{devices.Single(device => device.Name == "Second tractor").Id}/revoke", null)).Dispose();

        var first = (await client.GetJsonAsync<DashboardDto>("/app/api/dashboard")).Activity;
        var second = (await client.GetJsonAsync<DashboardDto>("/app/api/dashboard")).Activity;

        Assert.Equal(first.Select(entry => (entry.Kind, entry.Time)), second.Select(entry => (entry.Kind, entry.Time)));
        Assert.Contains(first, entry => entry.DeviceName == "Second tractor");
    }

    /// <summary>
    /// The field "Conflict" (east of the others) with a conflict, and the field "Notice" with an open notice, from two devices
    /// of the user.
    /// </summary>
    private async Task ConflictAndNoticeAsync(Guid userId)
    {
        var first = factory.CreateClient(await factory.AddDeviceAsync(userId, "Tractor"));
        var second = factory.CreateClient(await factory.AddDeviceAsync(userId, "Second tractor"));
        var conflict = Guid.NewGuid();
        await AgShareUploads.FullUploadAsync(first, factory.Clock, conflict, AgShareUploads.Field("Conflict", east: 40_000));
        (await second.GetAsync($"/api/fields/{conflict}", Cancellation)).Dispose();
        factory.Clock.Advance(TimeSpan.FromHours(1));
        await AgShareUploads.FullUploadAsync(first, factory.Clock, conflict, AgShareUploads.Field("Conflict", side: 120, east: 40_000));
        await AgShareUploads.PatchBoundaryAsync(second, conflict, AgShareUploads.Field("Conflict", side: 150, east: 40_000));
        factory.Clock.Advance(TimeSpan.FromHours(1));

        var notice = Guid.NewGuid();
        await AgShareUploads.FullUploadAsync(first, factory.Clock, notice, AgShareUploads.Field("Notice", east: 5_000));
        (await second.GetAsync($"/api/fields/{notice}", Cancellation)).Dispose();
        factory.Clock.Advance(TimeSpan.FromHours(1));
        await AgShareUploads.FullUploadAsync(first, factory.Clock, notice, AgShareUploads.Field("Notice", side: 120, east: 5_000));
        factory.Clock.Advance(TimeSpan.FromHours(1));
        await AgShareUploads.FullUploadAsync(second, factory.Clock, notice, AgShareUploads.Field("Notice", side: 150, east: 5_000));
        factory.Clock.Advance(TimeSpan.FromHours(1));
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

    private sealed record SourceDto(string? DeviceName);

    private sealed record PartDto(string Part, string? LineName);

    private sealed record DashboardConflictDto(Guid FieldId, string FieldName, SourceDto Upload, SourceDto Other, PartDto[] Parts);

    private sealed record DuplicateDto(Guid FieldId, string Name, Guid OtherFieldId, string OtherName);

    private sealed record FieldListDto(Guid Id, Guid[] PossibleDuplicates);

    private sealed record EntryDto2(Guid ReceiptId);

    private sealed record EntriesDto2(Guid CurrentVersionId, EntryDto2[] Entries);

    private sealed record EntriesDto(Guid FieldId, string FieldName, int Notices, int AttentionEntries);

    private sealed record DashboardDeviceDto(string Name, DateTimeOffset? LastSeenAt);

    private sealed record ActivityDto(DateTimeOffset Time, string Kind, string FieldName, Guid? DeviceId, string? DeviceName, int? VersionNumber);

    private sealed record AttentionDto(ConflictDto[] Conflicts, EntriesDto[] OpenEntries, DuplicateDto[] PossibleDuplicates, object? Backups);

    private sealed record DashboardDto(
        int FieldCount,
        DashboardConflictDto[] Conflicts,
        DuplicateDto[] PossibleDuplicates,
        EntriesDto[] OpenEntries,
        DashboardDeviceDto[] Devices,
        ActivityDto[] Activity);
}
