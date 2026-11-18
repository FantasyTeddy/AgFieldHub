using System.Net;
using System.Text.Json;
using AgFieldHub.Core.Comparison;
using AgFieldHub.Core.Operations;
using AgFieldHub.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Host.Tests.WebApi;

/// <summary>Restoring an earlier version in the web interface (VER-06).</summary>
[Requirement("VER-06")]
public sealed class RestoreTests(AgFieldHubFactory factory) : IClassFixture<AgFieldHubFactory>
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_restore_creates_a_new_version_with_the_old_content_and_keeps_all_versions()
    {
        var scenario = await TwoVersionsAsync();

        using var response = await scenario.Client.PostAsync(scenario.RestorePath(1), null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var restored = (await response.Content.ReadFromJsonAsync<RestoredDto>(WebClient.Json, Cancellation))!;
        Assert.Equal(3, restored.Number);

        var detail = await scenario.DetailAsync();
        Assert.Equal(restored.VersionId, detail.CurrentVersionId);
        Assert.Equal([3, 2, 1], detail.History.SelectMany(group => group.Versions).Select(version => version.Number));
        var restore = detail.History[0].Versions[0];
        Assert.Equal("Restore", restore.Kind);
        Assert.Equal(1, restore.RestoredVersionNumber);
        Assert.Null(restore.DeviceName);
        Assert.Equal([new PartDifferenceDto("Boundary", null, "Changed")], restore.Changes);

        // A device that downloads the field gets the restored content.
        using var download = await scenario.Device.GetAsync($"/api/fields/{scenario.ExternalId}", Cancellation);
        var outer = JsonElement.Parse(await download.Content.ReadAsStringAsync(Cancellation)).GetProperty("Boundaries")[0];
        var east = outer.EnumerateArray().Max(point => point.GetProperty("Longitude").GetDouble());

        // Version 1's boundary is 100 m wide, version 2's 120 m.
        var hundredMetres = 100 / (111_320 * Math.Cos(47 * Math.PI / 180));
        Assert.Equal(8 + hundredMetres, east, 7);
    }

    /// <summary>
    /// The device still holds version 2 and uploads it again, for example when the field is closed. Its read before the
    /// upload shows it the restore, so the device may have changed the boundary back: the restore stays, with an attention
    /// entry (CON-02, ADR-0032).
    /// </summary>
    [Fact]
    [Requirement("CON-06")]
    public async Task A_device_that_uploads_its_older_state_unchanged_keeps_the_restore_with_an_attention_entry()
    {
        var scenario = await TwoVersionsAsync();
        await scenario.Client.PostAsync(scenario.RestorePath(1), null);
        factory.Clock.Advance(TimeSpan.FromHours(1));

        await AgShareUploads.FullUploadAsync(
            scenario.Device, factory.Clock, scenario.ExternalId, AgShareUploads.Field("North", side: 120));

        var detail = await scenario.DetailAsync();
        Assert.Equal(3, detail.History[0].Versions[0].Number);
        Assert.Equal(0, detail.OpenConflicts);
        var receipt = await LastReceiptAsync(scenario);
        Assert.Null(receipt.VersionId);
        Assert.Equal([FieldParts.Boundary], receipt.AttentionParts);
        Assert.Empty(receipt.NoticeParts);
    }

    /// <summary>
    /// Meanwhile, the device changed the boundary once more. Its read before the upload showed it the restore, so its change
    /// becomes current with a notice, as for a change of any other party (ADR-0032). The restored version stays in the
    /// history.
    /// </summary>
    [Fact]
    [Requirement("CON-06")]
    public async Task A_device_that_changed_what_the_restore_changed_replaces_it_with_a_notice()
    {
        var scenario = await TwoVersionsAsync();
        await scenario.Client.PostAsync(scenario.RestorePath(1), null);
        factory.Clock.Advance(TimeSpan.FromHours(1));

        await AgShareUploads.FullUploadAsync(
            scenario.Device, factory.Clock, scenario.ExternalId, AgShareUploads.Field("North", side: 150));

        var detail = await scenario.DetailAsync();
        Assert.Equal([4, 3, 2, 1], detail.History.SelectMany(group => group.Versions).Select(version => version.Number));
        Assert.Equal(0, detail.OpenConflicts);
        var receipt = await LastReceiptAsync(scenario);
        Assert.Equal([FieldParts.Boundary], receipt.NoticeParts);
        Assert.Empty(receipt.AttentionParts);
    }

    [Fact]
    [Requirement("VER-04")]
    public async Task A_restore_of_a_restore_is_rebuilt_too()
    {
        var scenario = await TwoVersionsAsync();
        await scenario.Client.PostAsync(scenario.RestorePath(1), null);
        var versions = (await scenario.DetailAsync()).History.SelectMany(group => group.Versions).ToList();
        var restore = versions.Single(version => version.Number == 3).Id;
        await scenario.Client.PostAsync(scenario.RestorePath(2), null);
        using (var again = await scenario.Client.PostAsync($"/app/api/fields/{scenario.FieldId}/versions/{restore}/restore", null))
        {
            Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        }

        await using var scope = factory.Services.CreateAsyncScope();
        var report = await scope.ServiceProvider.GetRequiredService<StateRebuild>().CheckAsync(Cancellation);

        Assert.Empty(report.Differences);
    }

    private async Task<Core.Domain.Receipt> LastReceiptAsync(Scenario scenario)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<Storage.AgFieldHubDbContext>();
        var receipts = await db.Receipts.Where(receipt => receipt.FieldId == scenario.FieldId).ToListAsync(Cancellation);
        return receipts.OrderBy(receipt => receipt.ReceivedAt).Last();
    }

    [Fact]
    public async Task The_current_version_and_versions_with_the_same_content_are_not_restored()
    {
        var scenario = await TwoVersionsAsync();

        using var current = await scenario.Client.PostAsync(scenario.RestorePath(2), null);
        await scenario.Client.PostAsync(scenario.RestorePath(1), null);
        using var sameContent = await scenario.Client.PostAsync(scenario.RestorePath(1), null);

        Assert.Equal(HttpStatusCode.Conflict, current.StatusCode);
        Assert.Equal("AlreadyCurrent", (await current.Content.ReadFromJsonAsync<ApiErrorDto>(WebClient.Json, Cancellation))!.Code);
        Assert.Equal(HttpStatusCode.Conflict, sameContent.StatusCode);
        Assert.Equal(3, (await scenario.DetailAsync()).History[0].Versions[0].Number);
    }

    [Fact]
    public async Task A_field_in_the_trash_is_not_restored_to_a_version()
    {
        var scenario = await TwoVersionsAsync();
        (await scenario.Device.DeleteAsync($"/api/fields/{scenario.ExternalId}", Cancellation)).Dispose();

        using var response = await scenario.Client.PostAsync(scenario.RestorePath(1), null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("FieldInTrash", (await response.Content.ReadFromJsonAsync<ApiErrorDto>(WebClient.Json, Cancellation))!.Code);
    }

    [Fact]
    public async Task Other_users_cannot_restore_and_versions_of_other_fields_are_not_found()
    {
        var scenario = await TwoVersionsAsync();
        var other = await TwoVersionsAsync();
        using var stranger = await factory.CreateLoggedInClientAsync(await factory.AddUserAsync());
        var otherFieldVersion = other.Versions[1];

        using var byStranger = await stranger.PostAsync(scenario.RestorePath(1), null);
        using var foreignVersion = await scenario.Client.PostAsync(
            $"/app/api/fields/{scenario.FieldId}/versions/{otherFieldVersion}/restore", null);

        Assert.Equal(HttpStatusCode.NotFound, byStranger.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, foreignVersion.StatusCode);
        Assert.Equal(2, (await scenario.DetailAsync()).History.SelectMany(group => group.Versions).Count());
    }

    [Fact]
    [Requirement("VER-04")]
    public async Task The_state_of_a_restore_is_rebuilt_from_the_restored_version()
    {
        var scenario = await TwoVersionsAsync();
        await scenario.Client.PostAsync(scenario.RestorePath(1), null);

        await using var scope = factory.Services.CreateAsyncScope();
        var report = await scope.ServiceProvider.GetRequiredService<StateRebuild>().CheckAsync(Cancellation);

        Assert.Empty(report.Differences);
        Assert.True(report.CheckedVersions >= 3);
    }

    /// <summary>A field with two versions from one device: version 1 with a 100 m boundary, version 2 with a 120 m one.</summary>
    private async Task<Scenario> TwoVersionsAsync()
    {
        var user = await factory.AddUserAsync();
        var device = await factory.AddDeviceAsync(user.Id, "Tractor");
        var client = await factory.CreateLoggedInClientAsync(user);
        var deviceClient = factory.CreateClient(device);
        var externalId = Guid.NewGuid();
        await AgShareUploads.UploadAsync(deviceClient, externalId, AgShareUploads.Field("North", side: 100));
        factory.Clock.Advance(TimeSpan.FromHours(1));
        await AgShareUploads.UploadAsync(deviceClient, externalId, AgShareUploads.Field("North", side: 120));
        factory.Clock.Advance(TimeSpan.FromHours(1));

        var fieldId = (await client.GetJsonAsync<FieldIdDto[]>("/app/api/fields")).Single().Id;
        var scenario = new Scenario(client, deviceClient, externalId, fieldId, []);
        var detail = await scenario.DetailAsync();
        var versions = detail.History.SelectMany(group => group.Versions).OrderBy(version => version.Number).Select(version => version.Id);
        return scenario with { Versions = [.. versions] };
    }

    private sealed record Scenario(WebClient Client, HttpClient Device, Guid ExternalId, Guid FieldId, Guid[] Versions)
    {
        public string RestorePath(int number) => $"/app/api/fields/{FieldId}/versions/{Versions[number - 1]}/restore";

        public Task<FieldDetailDto> DetailAsync() => Client.GetJsonAsync<FieldDetailDto>($"/app/api/fields/{FieldId}");
    }

    private sealed record FieldIdDto(Guid Id);

    private sealed record RestoredDto(Guid VersionId, int Number);

    private sealed record PartDifferenceDto(string Part, string? LineName, string Change);

    private sealed record VersionDto(
        Guid Id, int Number, string? DeviceName, string Kind, int? RestoredVersionNumber, PartDifferenceDto[] Changes);

    private sealed record UploadGroupDto(VersionDto[] Versions);

    private sealed record FieldDetailDto(Guid CurrentVersionId, int OpenConflicts, UploadGroupDto[] History);
}
