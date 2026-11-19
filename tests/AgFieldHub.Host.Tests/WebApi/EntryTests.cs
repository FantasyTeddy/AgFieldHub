using System.Net;
using System.Text.Json;
using AgFieldHub.Core.Operations;
using AgFieldHub.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Host.Tests.WebApi;

/// <summary>
/// Notices and attention entries in the web interface (CON-06). The entries come from uploads as AgOpenGPS 6.8.6 sends them:
/// the field list, a read of the field, then the upload (ADR-0032).
/// </summary>
[Requirement("CON-06")]
public sealed class EntryTests(AgFieldHubFactory factory) : IClassFixture<AgFieldHubFactory>
{
    private const double HundredMetres = 100 / (111_320 * 0.6819983600624985);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_notice_is_listed_with_the_variant_it_replaced()
    {
        var scenario = await NoticeAsync();

        var entries = await scenario.EntriesAsync();

        var entry = Assert.Single(entries.Entries);
        Assert.Equal("Notice", entry.Kind);
        Assert.Equal("Second tractor", entry.DeviceName);
        Assert.Equal([new EntryPartDto("Boundary", null, false, "Changed")], entry.Parts);
        Assert.Equal(3, entry.VersionNumber);
        Assert.Equal(2, entry.OtherVersionNumber);
        Assert.True(entry.CanRestoreVariant);
        Assert.False(entry.CanApply);
        Assert.Equal((await scenario.DetailAsync()).CurrentVersionId, entries.CurrentVersionId);

        // The replaced variant, for the map: the first device's 120 m boundary.
        var state = await scenario.Client.GetJsonAsync<StateDto>(scenario.EntryPath(entry, "state"));
        Assert.Equal(1.2, East(state) / HundredMetres, 3);
    }

    [Fact]
    [Requirement("UI-04")]
    public async Task The_field_list_counts_the_open_entries_of_each_field()
    {
        // A notice and, from the first device's next upload, an attention entry (as in the Confirm all test).
        var scenario = await NoticeAsync();
        factory.Clock.Advance(TimeSpan.FromHours(1));
        await AgShareUploads.FullUploadAsync(scenario.First, factory.Clock, scenario.ExternalId, Field(side: 120, line: 20));
        Assert.Equal(2, Assert.Single(await scenario.Client.GetJsonAsync<FieldEntriesDto[]>("/app/api/fields")).OpenEntries);

        foreach (var entry in (await scenario.EntriesAsync()).Entries)
        {
            using var response = await scenario.HandleAsync(entry, entry.Kind == "Notice" ? "Confirmed" : "Dismissed");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        Assert.Equal(0, Assert.Single(await scenario.Client.GetJsonAsync<FieldEntriesDto[]>("/app/api/fields")).OpenEntries);
    }

    [Fact]
    public async Task Confirming_a_notice_closes_it_and_changes_nothing()
    {
        var scenario = await NoticeAsync();
        var entry = Assert.Single((await scenario.EntriesAsync()).Entries);
        var before = (await scenario.DetailAsync()).CurrentVersionId;

        using var response = await scenario.HandleAsync(entry, "Confirmed");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Null((await response.Content.ReadFromJsonAsync<ResolvedDto>(WebClient.Json, Cancellation))!.VersionId);
        Assert.Empty((await scenario.EntriesAsync()).Entries);
        Assert.Equal(before, (await scenario.DetailAsync()).CurrentVersionId);
    }

    [Fact]
    public async Task Restoring_the_replaced_variant_creates_a_version_that_devices_download()
    {
        var scenario = await NoticeAsync();
        var entry = Assert.Single((await scenario.EntriesAsync()).Entries);

        using var response = await scenario.HandleAsync(entry, "VariantRestored");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(4, (await response.Content.ReadFromJsonAsync<ResolvedDto>(WebClient.Json, Cancellation))!.Number);
        var detail = await scenario.DetailAsync();
        Assert.Equal("VariantRestored", detail.History[0].Versions[0].Kind);
        Assert.Equal(1.2, East(detail.State) / HundredMetres, 3);
        Assert.Equal(1.2, await DownloadEastAsync(scenario.Second, scenario.ExternalId) / HundredMetres, 3);
        Assert.Empty((await scenario.EntriesAsync()).Entries);

        // Handled entries are not handled again.
        using var again = await scenario.HandleAsync(entry, "Confirmed");
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("AlreadyHandled", (await again.Content.ReadFromJsonAsync<ApiErrorDto>(WebClient.Json, Cancellation))!.Code);
    }

    [Fact]
    public async Task An_attention_entry_is_listed_with_the_value_that_was_not_applied()
    {
        var scenario = await AttentionAsync();

        var entry = Assert.Single((await scenario.EntriesAsync()).Entries);

        Assert.Equal("Attention", entry.Kind);
        Assert.Equal([new EntryPartDto("Boundary", null, false, "Changed")], entry.Parts);
        Assert.Equal(2, entry.VersionNumber);
        Assert.Null(entry.OtherVersionNumber);
        Assert.True(entry.CanApply);
        Assert.False(entry.CanRestoreVariant);
        var state = await scenario.Client.GetJsonAsync<StateDto>(scenario.EntryPath(entry, "state"));
        Assert.Equal(1.0, East(state) / HundredMetres, 3);
    }

    [Fact]
    public async Task Applying_an_attention_entry_creates_a_version_with_the_uploaded_value_and_keeps_all_versions()
    {
        var scenario = await AttentionAsync();
        var entry = Assert.Single((await scenario.EntriesAsync()).Entries);

        using var response = await scenario.HandleAsync(entry, "Applied");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var detail = await scenario.DetailAsync();
        Assert.Equal([3, 2, 1], detail.History.SelectMany(group => group.Versions).Select(version => version.Number));
        Assert.Equal("AttentionApplied", detail.History[0].Versions[0].Kind);
        Assert.Equal(1.0, East(detail.State) / HundredMetres, 3);
        Assert.Equal(1.0, await DownloadEastAsync(scenario.First, scenario.ExternalId) / HundredMetres, 3);
        Assert.Empty((await scenario.EntriesAsync()).Entries);
    }

    [Fact]
    public async Task Dismissing_an_attention_entry_closes_it_and_changes_nothing()
    {
        var scenario = await AttentionAsync();
        var entry = Assert.Single((await scenario.EntriesAsync()).Entries);

        using var response = await scenario.HandleAsync(entry, "Dismissed");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty((await scenario.EntriesAsync()).Entries);
        Assert.Equal(1.2, East((await scenario.DetailAsync()).State) / HundredMetres, 3);
    }

    /// <summary>The user's decision: an entry whose parts were all changed again later is moot and closes by itself.</summary>
    [Fact]
    public async Task An_entry_whose_parts_were_changed_again_closes_by_itself()
    {
        var scenario = await AttentionAsync();
        var entry = Assert.Single((await scenario.EntriesAsync()).Entries);
        factory.Clock.Advance(TimeSpan.FromHours(1));

        await AgShareUploads.FullUploadAsync(scenario.First, factory.Clock, scenario.ExternalId, Field(side: 170));

        Assert.Empty((await scenario.EntriesAsync()).Entries);
        using var response = await scenario.HandleAsync(entry, "Applied");
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("AlreadyHandled", (await response.Content.ReadFromJsonAsync<ApiErrorDto>(WebClient.Json, Cancellation))!.Code);
        using var all = await scenario.Client.PostAsync(
            $"/app/api/fields/{scenario.FieldId}/entries/confirm-all",
            new { entries = new[] { new { receiptId = entry.ReceiptId, kind = "Attention" } } });
        Assert.Equal(0, (await all.Content.ReadFromJsonAsync<ConfirmedAllDto>(WebClient.Json, Cancellation))!.Handled);
    }

    /// <summary>Of a notice on two parts, one was changed again: only the other is restored.</summary>
    [Fact]
    public async Task Only_the_parts_not_changed_again_are_restored()
    {
        var scenario = await TwoDevicesAsync();
        await AgShareUploads.FullUploadAsync(scenario.Second, factory.Clock, scenario.ExternalId, Field(side: 150, line: 30));
        factory.Clock.Advance(TimeSpan.FromHours(1));
        await AgShareUploads.FullUploadAsync(scenario.Second, factory.Clock, scenario.ExternalId, Field(side: 170, line: 30));
        factory.Clock.Advance(TimeSpan.FromHours(1));
        var entry = Assert.Single((await scenario.EntriesAsync()).Entries);
        Assert.Equal(
            [new EntryPartDto("Boundary", null, true, "Changed"), new EntryPartDto("GuidanceLine", "AB 1", false, "Changed")],
            entry.Parts.OrderBy(part => part.Part, StringComparer.Ordinal));

        (await scenario.HandleAsync(entry, "VariantRestored")).Dispose();

        var state = (await scenario.DetailAsync()).State;
        Assert.Equal(1.7, East(state) / HundredMetres, 3);
        Assert.Equal(20, North(state.GuidanceLines.Single()), 1);
    }

    /// <summary>A field restored from the trash by an upload has a notice for the field as a whole; it can only be confirmed.</summary>
    [Fact]
    [Requirement("DEL-02")]
    public async Task A_field_restored_from_the_trash_by_an_upload_has_a_notice_that_can_be_confirmed()
    {
        var scenario = await TwoDevicesAsync();
        (await scenario.First.DeleteAsync($"/api/fields/{scenario.ExternalId}", Cancellation)).Dispose();
        factory.Clock.Advance(TimeSpan.FromHours(1));
        await AgShareUploads.FullUploadAsync(scenario.Second, factory.Clock, scenario.ExternalId, Field(side: 100));

        var entry = Assert.Single((await scenario.EntriesAsync()).Entries);
        Assert.Contains(new EntryPartDto("Field", null, false), entry.Parts);
        Assert.False(entry.CanRestoreVariant);

        using var restore = await scenario.HandleAsync(entry, "VariantRestored");
        Assert.Equal(HttpStatusCode.BadRequest, restore.StatusCode);
        using var confirm = await scenario.HandleAsync(entry, "Confirmed");
        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);
        Assert.Empty((await scenario.EntriesAsync()).Entries);
    }

    [Fact]
    public async Task Actions_that_do_not_fit_the_entry_are_refused()
    {
        var scenario = await NoticeAsync();
        var entry = Assert.Single((await scenario.EntriesAsync()).Entries);

        using var apply = await scenario.HandleAsync(entry, "Applied");
        using var dismiss = await scenario.HandleAsync(entry, "Dismissed");
        using var unknown = await scenario.HandleAsync(entry, "Deleted");
        using var otherKind = await scenario.Client.PostAsync(
            $"/app/api/fields/{scenario.FieldId}/entries/{entry.ReceiptId}/Attention/handle",
            new { action = "Dismissed", currentVersionId = entry.ReceiptId });

        Assert.Equal(HttpStatusCode.BadRequest, apply.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, dismiss.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, otherKind.StatusCode);
        Assert.Single((await scenario.EntriesAsync()).Entries);
    }

    [Fact]
    public async Task A_restore_based_on_an_outdated_page_is_refused()
    {
        var scenario = await NoticeAsync();
        var entries = await scenario.EntriesAsync();
        factory.Clock.Advance(TimeSpan.FromHours(1));
        // Another device changes something else meanwhile.
        await AgShareUploads.FullUploadAsync(scenario.Second, factory.Clock, scenario.ExternalId, Field(side: 150, line: 40));

        using var response = await scenario.HandleAsync(Assert.Single(entries.Entries), "VariantRestored", entries.CurrentVersionId);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("FieldChanged", (await response.Content.ReadFromJsonAsync<ApiErrorDto>(WebClient.Json, Cancellation))!.Code);
        Assert.Equal(1.5, East((await scenario.DetailAsync()).State) / HundredMetres, 3);
    }

    [Fact]
    public async Task Confirm_all_handles_only_the_entries_the_user_saw()
    {
        var scenario = await NoticeAsync();
        factory.Clock.Advance(TimeSpan.FromHours(1));
        // The first device, which has not seen the second one's boundary, uploads its own line again: an attention entry.
        await AgShareUploads.FullUploadAsync(scenario.First, factory.Clock, scenario.ExternalId, Field(side: 120, line: 20));
        var seen = (await scenario.EntriesAsync()).Entries;
        Assert.Equal(2, seen.Length);
        Assert.Equal(["Attention", "Notice"], seen.Select(entry => entry.Kind));

        using var response = await scenario.Client.PostAsync(
            $"/app/api/fields/{scenario.FieldId}/entries/confirm-all",
            new { entries = new[] { new { receiptId = seen[1].ReceiptId, kind = "Notice" } } });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, (await response.Content.ReadFromJsonAsync<ConfirmedAllDto>(WebClient.Json, Cancellation))!.Handled);
        Assert.Equal("Attention", Assert.Single((await scenario.EntriesAsync()).Entries).Kind);

        // Entries handled meanwhile are left out.
        using var again = await scenario.Client.PostAsync(
            $"/app/api/fields/{scenario.FieldId}/entries/confirm-all",
            new { entries = new[] { new { receiptId = seen[1].ReceiptId, kind = "Notice" } } });
        Assert.Equal(0, (await again.Content.ReadFromJsonAsync<ConfirmedAllDto>(WebClient.Json, Cancellation))!.Handled);
    }

    /// <summary>
    /// The development version sends a changed boundary without a read. Its preview of the field showed it the first device's
    /// boundary, so it may have known it: a notice, not a conflict. The variant is restored without an original.
    /// </summary>
    [Fact]
    public async Task A_change_only_request_gets_a_notice_whose_variant_is_restored()
    {
        var scenario = await TwoDevicesAsync();
        await AgShareUploads.PreviewAsync(scenario.Second, scenario.ExternalId);
        factory.Clock.Advance(TimeSpan.FromMinutes(1));
        await AgShareUploads.PatchBoundaryAsync(scenario.Second, scenario.ExternalId, Field(side: 150));
        var entry = Assert.Single((await scenario.EntriesAsync()).Entries);
        Assert.Equal([new EntryPartDto("Boundary", null, false, "Changed")], entry.Parts);
        Assert.True(entry.CanRestoreVariant);

        (await scenario.HandleAsync(entry, "VariantRestored")).Dispose();

        Assert.Equal(1.2, East((await scenario.DetailAsync()).State) / HundredMetres, 3);
    }

    /// <summary>
    /// The development version deletes a line that the first device moved; its preview showed it the move: a notice. Restoring
    /// the variant brings the line back.
    /// </summary>
    [Fact]
    public async Task A_deleted_line_comes_back_when_its_variant_is_restored()
    {
        var scenario = await TwoDevicesAsync();
        await AgShareUploads.PreviewAsync(scenario.Second, scenario.ExternalId);
        factory.Clock.Advance(TimeSpan.FromMinutes(1));
        await AgShareUploads.DeleteLineAsync(scenario.Second, scenario.ExternalId, "AB 1");
        var entry = Assert.Single((await scenario.EntriesAsync()).Entries);
        Assert.Equal([new EntryPartDto("GuidanceLine", "AB 1", false, "Removed")], entry.Parts);

        (await scenario.HandleAsync(entry, "VariantRestored")).Dispose();

        Assert.Equal(20, North(Assert.Single((await scenario.DetailAsync()).State.GuidanceLines)), 1);
    }

    /// <summary>
    /// The name "AB" has two lines. The development version sends its two lines of that name in a row (ADR-0033): both are
    /// added, each with a notice. Nothing was replaced, so the row shows as one notice that can only be confirmed (the user's
    /// decision).
    /// </summary>
    [Fact]
    [Requirement("CON-02")]
    public async Task Lines_added_under_a_shared_name_show_as_one_notice_that_can_only_be_confirmed()
    {
        var user = await factory.AddUserAsync();
        var first = factory.CreateClient(await factory.AddDeviceAsync(user.Id, "Tractor"));
        var second = factory.CreateClient(await factory.AddDeviceAsync(user.Id, "Second tractor"));
        var externalId = Guid.NewGuid();
        await AgShareUploads.FullUploadAsync(first, factory.Clock, externalId, AgShareUploads.Field("North", lines: [("AB", 10), ("AB", 20)]));
        factory.Clock.Advance(TimeSpan.FromHours(1));
        await AgShareUploads.PreviewAsync(second, externalId);
        factory.Clock.Advance(TimeSpan.FromMinutes(1));

        await AgShareUploads.PutLineAsync(second, externalId, AgShareUploads.Field("North", lines: ("AB", 60)));
        await AgShareUploads.PutLineAsync(second, externalId, AgShareUploads.Field("North", lines: ("AB", 70)));

        var client = await factory.CreateLoggedInClientAsync(user);
        var fieldId = (await client.GetJsonAsync<FieldIdDto[]>("/app/api/fields")).Single().Id;
        var scenario = new Scenario(client, first, second, externalId, fieldId);
        Assert.Equal(4, (await scenario.DetailAsync()).State.GuidanceLines.Length);
        var entry = Assert.Single((await scenario.EntriesAsync()).Entries);
        Assert.True(entry.LinesAdded);
        Assert.False(entry.CanRestoreVariant);
        using var restore = await scenario.HandleAsync(entry, "VariantRestored");
        Assert.Equal(HttpStatusCode.BadRequest, restore.StatusCode);
        using var confirm = await scenario.HandleAsync(entry, "Confirmed");
        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);
    }

    /// <summary>
    /// A new device that never read the field uploads it without the line: the line stays, with an attention entry (ADR-0032).
    /// Applying it removes the line.
    /// </summary>
    [Fact]
    public async Task Applying_an_entry_whose_upload_lacks_a_part_removes_the_part()
    {
        var scenario = await TwoDevicesAsync();
        var third = factory.CreateClient(await factory.AddDeviceAsync(scenario.UserId, "New tractor"));
        (await third.GetAsync("/api/fields", Cancellation)).Dispose();
        await AgShareUploads.UploadAsync(third, scenario.ExternalId, AgShareUploads.Field("North", 120));
        factory.Clock.Advance(TimeSpan.FromHours(1));
        var entry = Assert.Single((await scenario.EntriesAsync()).Entries);
        Assert.Equal([new EntryPartDto("GuidanceLine", "AB 1", false, "Removed")], entry.Parts);

        (await scenario.HandleAsync(entry, "Applied")).Dispose();

        Assert.Empty((await scenario.DetailAsync()).State.GuidanceLines);
    }

    /// <summary>Restoring an earlier version in the web interface changes the notice's part, so the notice closes.</summary>
    [Fact]
    public async Task A_restore_in_the_web_interface_closes_the_entries_of_the_parts_it_changes()
    {
        var scenario = await NoticeAsync();
        var version2 = (await scenario.DetailAsync()).History.SelectMany(group => group.Versions).Single(version => version.Number == 2);

        (await scenario.Client.PostAsync($"/app/api/fields/{scenario.FieldId}/versions/{version2.Id}/restore", null)).Dispose();

        Assert.Empty((await scenario.EntriesAsync()).Entries);
    }

    /// <summary>A closed entry stays closed, even if its value comes back later, for example by a restore.</summary>
    [Fact]
    public async Task A_closed_entry_stays_closed_when_its_value_comes_back()
    {
        var scenario = await NoticeAsync();
        await AgShareUploads.FullUploadAsync(scenario.Second, factory.Clock, scenario.ExternalId, Field(side: 170, line: 20));
        factory.Clock.Advance(TimeSpan.FromHours(1));
        Assert.Empty((await scenario.EntriesAsync()).Entries);

        var versions = (await scenario.DetailAsync()).History.SelectMany(group => group.Versions).ToList();
        var noticeVersion = versions.Single(version => version.Number == 3);
        (await scenario.Client.PostAsync($"/app/api/fields/{scenario.FieldId}/versions/{noticeVersion.Id}/restore", null)).Dispose();

        Assert.Equal(1.5, East((await scenario.DetailAsync()).State) / HundredMetres, 3);
        Assert.Empty((await scenario.EntriesAsync()).Entries);
    }

    [Fact]
    public async Task Other_users_neither_see_nor_handle_entries()
    {
        var scenario = await NoticeAsync();
        var entry = Assert.Single((await scenario.EntriesAsync()).Entries);
        using var stranger = await factory.CreateLoggedInClientAsync(await factory.AddUserAsync());

        using var list = await stranger.GetAsync($"/app/api/fields/{scenario.FieldId}/entries");
        using var state = await stranger.GetAsync(scenario.EntryPath(entry, "state"));
        using var handle = await stranger.PostAsync(
            scenario.EntryPath(entry, "handle"), new { action = "Confirmed", currentVersionId = entry.ReceiptId });
        using var all = await stranger.PostAsync(
            $"/app/api/fields/{scenario.FieldId}/entries/confirm-all",
            new { entries = new[] { new { receiptId = entry.ReceiptId, kind = "Notice" } } });

        Assert.Equal(HttpStatusCode.NotFound, list.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, state.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, handle.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, all.StatusCode);
        Assert.Single((await scenario.EntriesAsync()).Entries);
    }

    [Fact]
    [Requirement("VER-04")]
    public async Task Restored_variants_and_applied_entries_are_rebuilt()
    {
        var notice = await NoticeAsync();
        (await notice.HandleAsync(Assert.Single((await notice.EntriesAsync()).Entries), "VariantRestored")).Dispose();
        var attention = await AttentionAsync();
        // A later change of the line, which the entry does not concern: the applied version must take only the boundary from
        // the original, or its rebuilt state would have the uploaded line.
        await AgShareUploads.FullUploadAsync(attention.First, factory.Clock, attention.ExternalId, Field(side: 120, line: 40));
        factory.Clock.Advance(TimeSpan.FromHours(1));
        (await attention.HandleAsync(Assert.Single((await attention.EntriesAsync()).Entries), "Applied")).Dispose();
        Assert.Equal(40, North((await attention.DetailAsync()).State.GuidanceLines.Single()), 1);

        await using var scope = factory.Services.CreateAsyncScope();
        var report = await scope.ServiceProvider.GetRequiredService<StateRebuild>().CheckAsync(Cancellation);

        Assert.Empty(report.Differences);
    }

    [Fact]
    public async Task Only_receipts_with_open_entries_are_read()
    {
        var scenario = await NoticeAsync();
        await using var scope = factory.Services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<Core.Ports.IFieldReadStore>();

        // Three uploads, one of them with a notice.
        Assert.Single(await store.GetReceiptsWithOpenEntriesAsync(scenario.FieldId, Cancellation));
        (await scenario.HandleAsync(Assert.Single((await scenario.EntriesAsync()).Entries), "Confirmed")).Dispose();
        Assert.Empty(await store.GetReceiptsWithOpenEntriesAsync(scenario.FieldId, Cancellation));
    }

    /// <summary>
    /// The field "North" with a 100 m boundary and the line "AB 1" 10 m north, from the first device; the second device opens
    /// it from the download dialog. Then the first device widens the boundary to 120 m and moves the line to 20 m: version 2.
    /// </summary>
    private async Task<Scenario> TwoDevicesAsync()
    {
        var user = await factory.AddUserAsync();
        var first = factory.CreateClient(await factory.AddDeviceAsync(user.Id, "Tractor"));
        var second = factory.CreateClient(await factory.AddDeviceAsync(user.Id, "Second tractor"));
        var externalId = Guid.NewGuid();
        await AgShareUploads.FullUploadAsync(first, factory.Clock, externalId, Field(side: 100, line: 10));
        factory.Clock.Advance(TimeSpan.FromHours(1));
        (await second.GetAsync("/api/fields", Cancellation)).Dispose();
        (await second.GetAsync($"/api/fields/{externalId}", Cancellation)).Dispose();
        factory.Clock.Advance(TimeSpan.FromSeconds(5));
        (await second.GetAsync($"/api/fields/{externalId}", Cancellation)).Dispose();
        factory.Clock.Advance(TimeSpan.FromHours(1));
        await AgShareUploads.FullUploadAsync(first, factory.Clock, externalId, Field(side: 120, line: 20));
        factory.Clock.Advance(TimeSpan.FromHours(1));

        var client = await factory.CreateLoggedInClientAsync(user);
        var fieldId = (await client.GetJsonAsync<FieldIdDto[]>("/app/api/fields")).Single().Id;
        return new Scenario(client, first, second, externalId, fieldId) { UserId = user.Id };
    }

    /// <summary>
    /// The second device changes the boundary to 150 m and uploads; its read before the upload showed it version 2, so it may
    /// have known the first device's change: version 3 with a notice.
    /// </summary>
    private async Task<Scenario> NoticeAsync()
    {
        var scenario = await TwoDevicesAsync();
        await AgShareUploads.FullUploadAsync(scenario.Second, factory.Clock, scenario.ExternalId, Field(side: 150, line: 20));
        factory.Clock.Advance(TimeSpan.FromHours(1));
        return scenario;
    }

    /// <summary>
    /// The second device uploads its unchanged 100 m boundary; it may have changed it back, or not know the first device's
    /// change: the current 120 m boundary stays, with an attention entry, and no version is created.
    /// </summary>
    private async Task<Scenario> AttentionAsync()
    {
        var scenario = await TwoDevicesAsync();
        await AgShareUploads.FullUploadAsync(scenario.Second, factory.Clock, scenario.ExternalId, Field(side: 100, line: 20));
        factory.Clock.Advance(TimeSpan.FromHours(1));
        return scenario;
    }

    private static string Field(double side, double line = 10) => AgShareUploads.Field("North", side, lines: ("AB 1", line));

    private static async Task<double> DownloadEastAsync(HttpClient device, Guid externalId)
    {
        using var response = await device.GetAsync($"/api/fields/{externalId}", Cancellation);
        var outer = JsonElement.Parse(await response.Content.ReadAsStringAsync(Cancellation)).GetProperty("Boundaries")[0];
        return outer.EnumerateArray().Max(point => point.GetProperty("Longitude").GetDouble()) - 8;
    }

    private static double East(StateDto state) => state.Boundary!.Outer.Max(point => point.Lon) - 8;

    private static double North(LineDto line) => (line.Points[0].Lat - 47) * 111_320;

    private sealed record Scenario(WebClient Client, HttpClient First, HttpClient Second, Guid ExternalId, Guid FieldId)
    {
        public Guid UserId { get; init; }

        public Task<FieldDetailDto> DetailAsync() => Client.GetJsonAsync<FieldDetailDto>($"/app/api/fields/{FieldId}");

        public Task<EntriesDto> EntriesAsync() => Client.GetJsonAsync<EntriesDto>($"/app/api/fields/{FieldId}/entries");

        public string EntryPath(EntryDto entry, string action) =>
            $"/app/api/fields/{FieldId}/entries/{entry.ReceiptId}/{entry.Kind}/{action}";

        public async Task<HttpResponseMessage> HandleAsync(EntryDto entry, string action, Guid? currentVersionId = null) =>
            await Client.PostAsync(
                EntryPath(entry, "handle"),
                new { action, currentVersionId = currentVersionId ?? (await DetailAsync()).CurrentVersionId });
    }

    private sealed record FieldIdDto(Guid Id);

    private sealed record FieldEntriesDto(Guid Id, int OpenEntries);

    private sealed record PointDto(double Lat, double Lon);

    private sealed record BoundaryDto(PointDto[] Outer);

    private sealed record LineDto(string Name, PointDto[] Points);

    private sealed record StateDto(BoundaryDto? Boundary, LineDto[] GuidanceLines);

    private sealed record EntryPartDto(string Part, string? LineName, bool Outdated, string? Change = null);

    private sealed record EntryDto(
        Guid ReceiptId,
        string Kind,
        string? DeviceName,
        EntryPartDto[] Parts,
        int VersionNumber,
        int? OtherVersionNumber,
        bool CanRestoreVariant,
        bool CanApply,
        bool LinesAdded = false);

    private sealed record EntriesDto(Guid CurrentVersionId, EntryDto[] Entries);

    private sealed record ResolvedDto(Guid? VersionId, int? Number);

    private sealed record ConfirmedAllDto(int Handled);

    private sealed record VersionDto(Guid Id, int Number, string Kind);

    private sealed record UploadGroupDto(VersionDto[] Versions);

    private sealed record FieldDetailDto(Guid CurrentVersionId, StateDto State, UploadGroupDto[] History);
}
