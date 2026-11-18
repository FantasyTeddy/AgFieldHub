using System.Net;
using AgFieldHub.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Host.Tests.WebApi;

/// <summary>The trash in the web interface: moving fields to it, restoring them, and removing them permanently.</summary>
[Requirement("DEL-01")]
public sealed class TrashTests(AgFieldHubFactory factory) : IClassFixture<AgFieldHubFactory>
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_field_moved_to_the_trash_leaves_the_list_and_devices_no_longer_get_it()
    {
        var scenario = await FieldAsync();

        using var response = await scenario.Client.PostAsync($"/app/api/fields/{scenario.FieldId}/trash", null);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(await scenario.Client.GetJsonAsync<FieldDto[]>("/app/api/fields"));
        var item = Assert.Single(await scenario.TrashAsync());
        Assert.Equal("North", item.Name);
        Assert.Null(item.TrashedByDeviceId);
        using var download = await scenario.Device.GetAsync($"/api/fields/{scenario.ExternalId}", Cancellation);
        Assert.Equal(HttpStatusCode.NotFound, download.StatusCode);

        using var again = await scenario.Client.PostAsync($"/app/api/fields/{scenario.FieldId}/trash", null);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("FieldInTrash", (await again.Content.ReadFromJsonAsync<ApiErrorDto>(WebClient.Json, Cancellation))!.Code);
    }

    [Fact]
    public async Task A_field_a_device_deleted_shows_the_device_in_the_trash()
    {
        var scenario = await FieldAsync();

        (await scenario.Device.DeleteAsync($"/api/fields/{scenario.ExternalId}", Cancellation)).Dispose();

        var item = Assert.Single(await scenario.TrashAsync());
        Assert.Equal("Tractor", item.TrashedByDeviceName);
        var detail = await scenario.DetailAsync();
        Assert.NotNull(detail.TrashedAt);
        Assert.Equal("Tractor", detail.TrashedByDeviceName);
    }

    [Fact]
    public async Task A_field_restored_from_the_trash_comes_back_with_its_full_history()
    {
        var scenario = await FieldAsync();
        (await scenario.Device.DeleteAsync($"/api/fields/{scenario.ExternalId}", Cancellation)).Dispose();

        using var response = await scenario.Client.PostAsync($"/app/api/fields/{scenario.FieldId}/restore-from-trash", null);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(await scenario.TrashAsync());
        Assert.Single(await scenario.Client.GetJsonAsync<FieldDto[]>("/app/api/fields"));
        var detail = await scenario.DetailAsync();
        Assert.Null(detail.TrashedAt);
        Assert.Equal([2, 1], detail.History.SelectMany(group => group.Versions).Select(version => version.Number));
        using var download = await scenario.Device.GetAsync($"/api/fields/{scenario.ExternalId}", Cancellation);
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);

        using var again = await scenario.Client.PostAsync($"/app/api/fields/{scenario.FieldId}/restore-from-trash", null);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("NotInTrash", (await again.Content.ReadFromJsonAsync<ApiErrorDto>(WebClient.Json, Cancellation))!.Code);
    }

    /// <summary>
    /// The first device deletes the field; the second, which still holds it, uploads it again: the field comes back as a new
    /// version, the history says which device deleted it, and the notice can move it back to the trash.
    /// </summary>
    [Fact]
    [Requirement("DEL-02")]
    [Requirement("CON-06")]
    public async Task A_field_an_upload_restored_shows_who_deleted_it_and_can_go_back_to_the_trash()
    {
        var scenario = await FieldAsync();
        var second = factory.CreateClient(await factory.AddDeviceAsync(scenario.UserId, "Second tractor"));
        (await second.GetAsync($"/api/fields/{scenario.ExternalId}", Cancellation)).Dispose();
        factory.Clock.Advance(TimeSpan.FromHours(1));
        (await scenario.Device.DeleteAsync($"/api/fields/{scenario.ExternalId}", Cancellation)).Dispose();
        factory.Clock.Advance(TimeSpan.FromHours(1));

        await AgShareUploads.FullUploadAsync(second, factory.Clock, scenario.ExternalId, AgShareUploads.Field("North", side: 130));

        var restoring = (await scenario.DetailAsync()).History[0].Versions[0];
        Assert.Equal(3, restoring.Number);
        Assert.Equal("Tractor", restoring.RestoredFromTrash!.DeviceName);
        var entries = await scenario.Client.GetJsonAsync<EntriesDto>($"/app/api/fields/{scenario.FieldId}/entries");
        var entry = Assert.Single(entries.Entries);
        Assert.True(entry.CanMoveToTrash);

        using var response = await scenario.Client.PostAsync(
            $"/app/api/fields/{scenario.FieldId}/entries/{entry.ReceiptId}/Notice/handle",
            new { action = "MovedToTrash", currentVersionId = entries.CurrentVersionId });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Null(Assert.Single(await scenario.TrashAsync()).TrashedByDeviceId);
        Assert.Empty((await scenario.Client.GetJsonAsync<EntriesDto>($"/app/api/fields/{scenario.FieldId}/entries")).Entries);
    }

    [Fact]
    public async Task Moving_to_the_trash_is_offered_only_for_a_field_an_upload_restored()
    {
        var scenario = await FieldAsync();
        // A plain notice: the second device has version 2, the first changes the boundary, the second replaces that change.
        var second = factory.CreateClient(await factory.AddDeviceAsync(scenario.UserId, "Second tractor"));
        (await second.GetAsync($"/api/fields/{scenario.ExternalId}", Cancellation)).Dispose();
        factory.Clock.Advance(TimeSpan.FromHours(1));
        await AgShareUploads.FullUploadAsync(scenario.Device, factory.Clock, scenario.ExternalId, AgShareUploads.Field("North", side: 130));
        factory.Clock.Advance(TimeSpan.FromHours(1));
        await AgShareUploads.FullUploadAsync(second, factory.Clock, scenario.ExternalId, AgShareUploads.Field("North", side: 140));
        var entries = await scenario.Client.GetJsonAsync<EntriesDto>($"/app/api/fields/{scenario.FieldId}/entries");
        var entry = Assert.Single(entries.Entries);
        Assert.False(entry.CanMoveToTrash);

        using var response = await scenario.Client.PostAsync(
            $"/app/api/fields/{scenario.FieldId}/entries/{entry.ReceiptId}/Notice/handle",
            new { action = "MovedToTrash", currentVersionId = entries.CurrentVersionId });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(await scenario.TrashAsync());
    }

    /// <summary>
    /// A field with a conflict, a notice and several devices is removed with everything that belongs to it. A device that
    /// uploads it later creates a new field.
    /// </summary>
    [Fact]
    [Requirement("DEL-03")]
    public async Task A_field_in_the_trash_is_removed_permanently_with_everything_that_belongs_to_it()
    {
        var scenario = await FieldAsync();
        var second = factory.CreateClient(await factory.AddDeviceAsync(scenario.UserId, "Second tractor"));
        (await second.GetAsync($"/api/fields/{scenario.ExternalId}", Cancellation)).Dispose();
        factory.Clock.Advance(TimeSpan.FromHours(1));
        await AgShareUploads.FullUploadAsync(scenario.Device, factory.Clock, scenario.ExternalId, AgShareUploads.Field("North", side: 140));
        await AgShareUploads.PatchBoundaryAsync(second, scenario.ExternalId, AgShareUploads.Field("North", side: 160));
        Assert.Equal(1, (await scenario.DetailAsync()).OpenConflicts);
        (await scenario.Client.PostAsync($"/app/api/fields/{scenario.FieldId}/trash", null)).Dispose();

        using var response = await scenario.Client.DeleteAsync($"/app/api/fields/{scenario.FieldId}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(await scenario.TrashAsync());
        using var detail = await scenario.Client.GetAsync($"/app/api/fields/{scenario.FieldId}");
        Assert.Equal(HttpStatusCode.NotFound, detail.StatusCode);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<Storage.AgFieldHubDbContext>();
            Assert.False(await db.Versions.AnyAsync(row => row.FieldId == scenario.FieldId, Cancellation));
            Assert.False(await db.Receipts.AnyAsync(row => row.FieldId == scenario.FieldId, Cancellation));
            Assert.False(await db.Conflicts.AnyAsync(row => row.FieldId == scenario.FieldId, Cancellation));
            Assert.False(await db.DeviceBases.AnyAsync(row => row.FieldId == scenario.FieldId, Cancellation));
            Assert.False(await db.Activities.AnyAsync(row => row.FieldId == scenario.FieldId, Cancellation));
        }

        await AgShareUploads.FullUploadAsync(scenario.Device, factory.Clock, scenario.ExternalId, AgShareUploads.Field("North"));
        var recreated = Assert.Single(await scenario.Client.GetJsonAsync<FieldDto[]>("/app/api/fields"));
        Assert.NotEqual(scenario.FieldId, recreated.Id);
        Assert.Equal(
            [1],
            (await scenario.Client.GetJsonAsync<DetailDto>($"/app/api/fields/{recreated.Id}")).History
                .SelectMany(group => group.Versions).Select(version => version.Number));
    }

    [Fact]
    [Requirement("DEL-03")]
    public async Task Only_fields_in_the_trash_are_removed_permanently()
    {
        var scenario = await FieldAsync();

        using var response = await scenario.Client.DeleteAsync($"/app/api/fields/{scenario.FieldId}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("NotInTrash", (await response.Content.ReadFromJsonAsync<ApiErrorDto>(WebClient.Json, Cancellation))!.Code);
        Assert.Single(await scenario.Client.GetJsonAsync<FieldDto[]>("/app/api/fields"));
    }

    [Fact]
    [Requirement("DEL-03")]
    public async Task Emptying_the_trash_removes_only_the_fields_the_user_saw()
    {
        var scenario = await FieldAsync();
        var otherId = Guid.NewGuid();
        await AgShareUploads.UploadAsync(scenario.Device, otherId, AgShareUploads.Field("South", east: 5_000));
        (await scenario.Device.DeleteAsync($"/api/fields/{scenario.ExternalId}", Cancellation)).Dispose();
        var seen = await scenario.TrashAsync();
        // A device deletes another field while the user looks at the trash.
        (await scenario.Device.DeleteAsync($"/api/fields/{otherId}", Cancellation)).Dispose();

        using var response = await scenario.Client.PostAsync("/app/api/trash/empty", new { fieldIds = seen.Select(item => item.Id) });

        Assert.Equal(1, (await response.Content.ReadFromJsonAsync<EmptiedDto>(WebClient.Json, Cancellation))!.Removed);
        Assert.Equal("South", Assert.Single(await scenario.TrashAsync()).Name);
    }

    [Fact]
    public async Task Other_users_neither_see_nor_change_the_trash()
    {
        var scenario = await FieldAsync();
        (await scenario.Device.DeleteAsync($"/api/fields/{scenario.ExternalId}", Cancellation)).Dispose();
        using var stranger = await factory.CreateLoggedInClientAsync(await factory.AddUserAsync());

        Assert.Empty(await stranger.GetJsonAsync<TrashItemDto[]>("/app/api/trash"));
        using var restore = await stranger.PostAsync($"/app/api/fields/{scenario.FieldId}/restore-from-trash", null);
        using var remove = await stranger.DeleteAsync($"/app/api/fields/{scenario.FieldId}");
        using var empty = await stranger.PostAsync("/app/api/trash/empty", new { fieldIds = new[] { scenario.FieldId } });
        using var trash = await stranger.PostAsync($"/app/api/fields/{scenario.FieldId}/trash", null);

        Assert.Equal(HttpStatusCode.NotFound, restore.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, remove.StatusCode);
        Assert.Equal(0, (await empty.Content.ReadFromJsonAsync<EmptiedDto>(WebClient.Json, Cancellation))!.Removed);
        Assert.Equal(HttpStatusCode.NotFound, trash.StatusCode);
        Assert.Single(await scenario.TrashAsync());
    }

    /// <summary>The field "North" with two versions from one device.</summary>
    private async Task<Scenario> FieldAsync()
    {
        var user = await factory.AddUserAsync();
        var device = factory.CreateClient(await factory.AddDeviceAsync(user.Id, "Tractor"));
        var externalId = Guid.NewGuid();
        await AgShareUploads.FullUploadAsync(device, factory.Clock, externalId, AgShareUploads.Field("North"));
        factory.Clock.Advance(TimeSpan.FromHours(1));
        await AgShareUploads.FullUploadAsync(device, factory.Clock, externalId, AgShareUploads.Field("North", side: 120));
        factory.Clock.Advance(TimeSpan.FromHours(1));
        var client = await factory.CreateLoggedInClientAsync(user);
        var fieldId = (await client.GetJsonAsync<FieldDto[]>("/app/api/fields")).Single().Id;
        return new Scenario(client, device, user.Id, externalId, fieldId);
    }

    private sealed record Scenario(WebClient Client, HttpClient Device, Guid UserId, Guid ExternalId, Guid FieldId)
    {
        public Task<TrashItemDto[]> TrashAsync() => Client.GetJsonAsync<TrashItemDto[]>("/app/api/trash");

        public Task<DetailDto> DetailAsync() => Client.GetJsonAsync<DetailDto>($"/app/api/fields/{FieldId}");
    }

    private sealed record FieldDto(Guid Id, string Name);

    private sealed record TrashItemDto(Guid Id, string Name, DateTimeOffset TrashedAt, Guid? TrashedByDeviceId, string? TrashedByDeviceName);

    private sealed record DeletionDto(DateTimeOffset? DeletedAt, Guid? DeviceId, string? DeviceName);

    private sealed record VersionDto(int Number, DeletionDto? RestoredFromTrash);

    private sealed record GroupDto(VersionDto[] Versions);

    private sealed record DetailDto(DateTimeOffset? TrashedAt, string? TrashedByDeviceName, int OpenConflicts, GroupDto[] History);

    private sealed record EntryDto(Guid ReceiptId, bool CanMoveToTrash);

    private sealed record EntriesDto(Guid CurrentVersionId, EntryDto[] Entries);

    private sealed record EmptiedDto(int Removed);
}
