using System.Net;
using System.Text.Json;
using AgFieldHub.Core.Operations;
using AgFieldHub.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Host.Tests.WebApi;

/// <summary>Viewing and resolving conflicts in the web interface (CON-04, CON-05, UI-03).</summary>
[Requirement("CON-05")]
public sealed class ConflictTests(AgFieldHubFactory factory) : IClassFixture<AgFieldHubFactory>
{
    private const double HundredMetres = 100 / (111_320 * 0.6819983600624985);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    [Requirement("CON-04")]
    [Requirement("UI-03")]
    public async Task An_open_conflict_is_listed_with_both_variants()
    {
        var scenario = await BoundaryConflictAsync();

        var open = Assert.Single(await scenario.Client.GetJsonAsync<OpenConflictDto[]>("/app/api/conflicts"));
        Assert.Equal(scenario.FieldId, open.FieldId);
        Assert.Equal("North", open.FieldName);

        var conflict = Assert.Single(await scenario.ConflictsAsync());
        Assert.Equal(open.ConflictId, conflict.Id);
        Assert.Equal(3, conflict.Upload.Number);
        Assert.Equal("Second tractor", conflict.Upload.DeviceName);
        Assert.Equal(2, conflict.Other.Number);
        Assert.Equal("Tractor", conflict.Other.DeviceName);
        Assert.Equal([new ConflictPartDto("Boundary", null, "Upload")], conflict.Parts);
        Assert.Equal(1.5, East(conflict.Upload.State) / HundredMetres, 3);
        Assert.Equal(1.2, East(conflict.Other.State) / HundredMetres, 3);
    }

    [Fact]
    public async Task Choosing_the_other_variant_creates_a_resolution_that_devices_download()
    {
        var scenario = await BoundaryConflictAsync();
        var conflict = Assert.Single(await scenario.ConflictsAsync());

        using var response = await scenario.ResolveAsync(conflict, ("Boundary", null, "Other"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var resolved = (await response.Content.ReadFromJsonAsync<ResolvedDto>(WebClient.Json, Cancellation))!;
        Assert.Equal(4, resolved.Number);

        var detail = await scenario.DetailAsync();
        Assert.Equal(resolved.VersionId, detail.CurrentVersionId);
        Assert.Equal(0, detail.OpenConflicts);
        var resolution = detail.History[0].Versions[0];
        Assert.Equal("Resolution", resolution.Kind);
        Assert.Null(resolution.DeviceName);
        Assert.Empty(await scenario.ConflictsAsync());
        Assert.Empty(await scenario.Client.GetJsonAsync<OpenConflictDto[]>("/app/api/conflicts"));

        // Version 2's boundary is 120 m wide.
        using var download = await scenario.First.GetAsync($"/api/fields/{scenario.ExternalId}", Cancellation);
        var outer = JsonElement.Parse(await download.Content.ReadAsStringAsync(Cancellation)).GetProperty("Boundaries")[0];
        Assert.Equal(1.2, (outer.EnumerateArray().Max(point => point.GetProperty("Longitude").GetDouble()) - 8) / HundredMetres, 3);
    }

    [Fact]
    public async Task Choosing_the_current_values_closes_the_conflict_without_a_new_version()
    {
        var scenario = await BoundaryConflictAsync();
        var conflict = Assert.Single(await scenario.ConflictsAsync());

        using var response = await scenario.ResolveAsync(conflict, ("Boundary", null, "Upload"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var resolved = (await response.Content.ReadFromJsonAsync<ResolvedDto>(WebClient.Json, Cancellation))!;
        Assert.Null(resolved.VersionId);
        var detail = await scenario.DetailAsync();
        Assert.Equal(conflict.Upload.VersionId, detail.CurrentVersionId);
        Assert.Equal(0, detail.OpenConflicts);
    }

    /// <summary>
    /// AgOpenGPS 6.8.6 uploads the whole field; when its read before the upload fails, its changes to both parts conflict
    /// (ADR-0032). Each part is resolved on its own.
    /// </summary>
    [Fact]
    public async Task Each_part_is_taken_from_the_chosen_variant()
    {
        var scenario = await TwoPartConflictAsync();
        var conflict = Assert.Single(await scenario.ConflictsAsync());
        Assert.Equal(
            [new ConflictPartDto("Boundary", null, "Upload"), new ConflictPartDto("GuidanceLine", "AB 1", "Upload")],
            conflict.Parts.OrderBy(part => part.Part, StringComparer.Ordinal));

        using var response = await scenario.ResolveAsync(conflict, ("Boundary", null, "Other"), ("GuidanceLine", "AB 1", "Upload"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var detail = await scenario.DetailAsync();
        Assert.Equal(1.2, East(detail.State) / HundredMetres, 3);
        Assert.Equal(30, North(detail.State.GuidanceLines.Single()), 1);
        Assert.Equal(
            [new PartDifferenceDto("Boundary", null, "Changed")],
            detail.History[0].Versions[0].Changes);
    }

    /// <summary>
    /// After the conflict, a device changed the boundary once more. The current boundary is then a third choice, and the
    /// conflict view says so.
    /// </summary>
    [Fact]
    public async Task A_part_changed_again_after_the_conflict_can_keep_its_current_value()
    {
        var scenario = await BoundaryConflictAsync();
        factory.Clock.Advance(TimeSpan.FromHours(1));
        await AgShareUploads.FullUploadAsync(scenario.First, factory.Clock, scenario.ExternalId, Field(side: 170));
        var conflict = Assert.Single(await scenario.ConflictsAsync());
        Assert.Equal("Current", Assert.Single(conflict.Parts).InUse);

        using var response = await scenario.ResolveAsync(conflict, ("Boundary", null, "Current"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Null((await response.Content.ReadFromJsonAsync<ResolvedDto>(WebClient.Json, Cancellation))!.VersionId);
        Assert.Equal(1.7, East((await scenario.DetailAsync()).State) / HundredMetres, 3);
    }

    [Fact]
    public async Task After_a_restore_of_the_other_variant_its_value_is_in_use()
    {
        var scenario = await BoundaryConflictAsync();
        var conflict = Assert.Single(await scenario.ConflictsAsync());

        (await scenario.Client.PostAsync($"/app/api/fields/{scenario.FieldId}/versions/{conflict.Other.VersionId}/restore", null)).Dispose();

        Assert.Equal("Other", Assert.Single(Assert.Single(await scenario.ConflictsAsync()).Parts).InUse);
    }

    [Fact]
    public async Task A_resolution_based_on_an_outdated_page_is_refused()
    {
        var scenario = await BoundaryConflictAsync();
        var conflict = Assert.Single(await scenario.ConflictsAsync());
        var seen = (await scenario.DetailAsync()).CurrentVersionId;
        factory.Clock.Advance(TimeSpan.FromHours(1));
        await AgShareUploads.FullUploadAsync(scenario.First, factory.Clock, scenario.ExternalId, Field(side: 170));

        using var response = await scenario.ResolveAsync(conflict, seen, ("Boundary", null, "Other"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("FieldChanged", (await response.Content.ReadFromJsonAsync<ApiErrorDto>(WebClient.Json, Cancellation))!.Code);
        Assert.Single(await scenario.ConflictsAsync());
        Assert.Equal(1.7, East((await scenario.DetailAsync()).State) / HundredMetres, 3);
    }

    [Theory]
    [InlineData("none")]
    [InlineData("missing part")]
    [InlineData("extra part")]
    [InlineData("twice")]
    [InlineData("line without name")]
    [InlineData("unknown choice")]
    public async Task Choices_that_do_not_match_the_conflicting_parts_are_refused(string kind)
    {
        var scenario = await TwoPartConflictAsync();
        var conflict = Assert.Single(await scenario.ConflictsAsync());
        (string, string?, string)[] choices = kind switch
        {
            "none" => [],
            "missing part" => [("Boundary", null, "Other")],
            "extra part" => [("Boundary", null, "Other"), ("GuidanceLine", "AB 1", "Other"), ("Name", null, "Other")],
            "twice" => [("Boundary", null, "Other"), ("Boundary", null, "Upload"), ("GuidanceLine", "AB 1", "Other")],
            "line without name" => [("Boundary", null, "Other"), ("GuidanceLine", null, "Other")],
            _ => [("Boundary", null, "Other"), ("GuidanceLine", "AB 1", "Neither")],
        };

        using var response = await scenario.ResolveAsync(conflict, choices);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Single(await scenario.ConflictsAsync());
        Assert.Equal(conflict.Upload.VersionId, (await scenario.DetailAsync()).CurrentVersionId);
    }

    [Fact]
    public async Task A_resolved_conflict_is_not_resolved_again()
    {
        var scenario = await BoundaryConflictAsync();
        var conflict = Assert.Single(await scenario.ConflictsAsync());
        (await scenario.ResolveAsync(conflict, ("Boundary", null, "Other"))).Dispose();
        var current = (await scenario.DetailAsync()).CurrentVersionId;

        using var again = await scenario.ResolveAsync(conflict, current, ("Boundary", null, "Upload"));

        Assert.Equal(HttpStatusCode.NotFound, again.StatusCode);
        Assert.Equal(current, (await scenario.DetailAsync()).CurrentVersionId);
    }

    [Fact]
    public async Task Other_users_neither_see_nor_resolve_a_conflict()
    {
        var scenario = await BoundaryConflictAsync();
        var conflict = Assert.Single(await scenario.ConflictsAsync());
        var other = await BoundaryConflictAsync();
        using var stranger = await factory.CreateLoggedInClientAsync(await factory.AddUserAsync());

        Assert.Empty(await stranger.GetJsonAsync<OpenConflictDto[]>("/app/api/conflicts"));
        using var list = await stranger.GetAsync($"/app/api/fields/{scenario.FieldId}/conflicts");
        Assert.Equal(HttpStatusCode.NotFound, list.StatusCode);
        using var byStranger = await stranger.PostAsync(
            $"/app/api/fields/{scenario.FieldId}/conflicts/{conflict.Id}/resolve", Request(conflict.Upload.VersionId, ("Boundary", null, "Other")));
        Assert.Equal(HttpStatusCode.NotFound, byStranger.StatusCode);

        // A conflict of another field of the same user is not found under this field.
        using var wrongField = await scenario.Client.PostAsync(
            $"/app/api/fields/{other.FieldId}/conflicts/{conflict.Id}/resolve", Request(conflict.Upload.VersionId, ("Boundary", null, "Other")));
        Assert.Equal(HttpStatusCode.NotFound, wrongField.StatusCode);
        Assert.Single(await scenario.ConflictsAsync());
    }

    [Fact]
    public async Task A_conflict_of_a_field_in_the_trash_is_neither_listed_nor_resolved()
    {
        var scenario = await BoundaryConflictAsync();
        var conflict = Assert.Single(await scenario.ConflictsAsync());
        (await scenario.First.DeleteAsync($"/api/fields/{scenario.ExternalId}", Cancellation)).Dispose();

        Assert.Empty(await scenario.Client.GetJsonAsync<OpenConflictDto[]>("/app/api/conflicts"));
        using var response = await scenario.ResolveAsync(conflict, ("Boundary", null, "Other"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("FieldInTrash", (await response.Content.ReadFromJsonAsync<ApiErrorDto>(WebClient.Json, Cancellation))!.Code);
    }

    [Fact]
    [Requirement("VER-04")]
    public async Task The_state_of_a_resolution_is_rebuilt_from_the_chosen_versions()
    {
        var scenario = await TwoPartConflictAsync();
        var conflict = Assert.Single(await scenario.ConflictsAsync());
        (await scenario.ResolveAsync(conflict, ("Boundary", null, "Other"), ("GuidanceLine", "AB 1", "Upload"))).Dispose();

        await using var scope = factory.Services.CreateAsyncScope();
        var report = await scope.ServiceProvider.GetRequiredService<StateRebuild>().CheckAsync(Cancellation);

        Assert.Empty(report.Differences);
    }

    /// <summary>
    /// The field "North" with a 100 m boundary and the line "AB 1" 10 m north, from the first device; the second device
    /// downloads it. Then the first device widens the boundary to 120 m and moves the line to 20 m.
    /// </summary>
    private async Task<Scenario> TwoDevicesAsync()
    {
        var user = await factory.AddUserAsync();
        var first = factory.CreateClient(await factory.AddDeviceAsync(user.Id, "Tractor"));
        var second = factory.CreateClient(await factory.AddDeviceAsync(user.Id, "Second tractor"));
        var externalId = Guid.NewGuid();
        await AgShareUploads.FullUploadAsync(first, factory.Clock, externalId, Field(side: 100, line: 10));
        factory.Clock.Advance(TimeSpan.FromHours(1));

        // The second device opens the field from the download dialog: the list, a preview and the download.
        (await second.GetAsync("/api/fields", Cancellation)).Dispose();
        (await second.GetAsync($"/api/fields/{externalId}", Cancellation)).Dispose();
        factory.Clock.Advance(TimeSpan.FromSeconds(5));
        (await second.GetAsync($"/api/fields/{externalId}", Cancellation)).Dispose();
        factory.Clock.Advance(TimeSpan.FromHours(1));

        await AgShareUploads.FullUploadAsync(first, factory.Clock, externalId, Field(side: 120, line: 20));
        factory.Clock.Advance(TimeSpan.FromHours(1));

        var client = await factory.CreateLoggedInClientAsync(user);
        var fieldId = (await client.GetJsonAsync<FieldIdDto[]>("/app/api/fields")).Single().Id;
        return new Scenario(client, first, second, externalId, fieldId);
    }

    /// <summary>
    /// The second device, still on version 1, sends a 150 m boundary as the AgOpenGPS development version does after a change:
    /// version 3, in conflict with version 2.
    /// </summary>
    private async Task<Scenario> BoundaryConflictAsync()
    {
        var scenario = await TwoDevicesAsync();
        await AgShareUploads.PatchBoundaryAsync(scenario.Second, scenario.ExternalId, Field(side: 150));
        factory.Clock.Advance(TimeSpan.FromHours(1));
        return scenario;
    }

    /// <summary>
    /// The second device, still on version 1, uploads a 150 m boundary and the line at 30 m as AgOpenGPS 6.8.6 does when its
    /// read before the upload is lost: version 3, in conflict with version 2 in both parts.
    /// </summary>
    private async Task<Scenario> TwoPartConflictAsync()
    {
        var scenario = await TwoDevicesAsync();
        (await scenario.Second.GetAsync("/api/fields", Cancellation)).Dispose();
        await AgShareUploads.UploadAsync(scenario.Second, scenario.ExternalId, Field(side: 150, line: 30));
        factory.Clock.Advance(TimeSpan.FromHours(1));
        return scenario;
    }

    private static string Field(double side, double line = 10) => AgShareUploads.Field("North", side, lines: ("AB 1", line));

    private static object Request(Guid currentVersionId, params (string Part, string? LineName, string Choice)[] choices) => new
    {
        currentVersionId,
        choices = choices.Select(choice => new { part = choice.Part, lineName = choice.LineName, choice = choice.Choice }),
    };

    /// <summary>The eastern edge of the boundary, in degrees east of the fixed point.</summary>
    private static double East(StateDto state) => state.Boundary!.Outer.Max(point => point.Lon) - 8;

    /// <summary>How far north of the boundary's corner the line runs, in metres.</summary>
    private static double North(LineDto line) => (line.Points[0].Lat - 47) * 111_320;

    private sealed record Scenario(WebClient Client, HttpClient First, HttpClient Second, Guid ExternalId, Guid FieldId)
    {
        public Task<FieldDetailDto> DetailAsync() => Client.GetJsonAsync<FieldDetailDto>($"/app/api/fields/{FieldId}");

        public Task<FieldConflictDto[]> ConflictsAsync() => Client.GetJsonAsync<FieldConflictDto[]>($"/app/api/fields/{FieldId}/conflicts");

        public async Task<HttpResponseMessage> ResolveAsync(FieldConflictDto conflict, params (string, string?, string)[] choices) =>
            await ResolveAsync(conflict, (await DetailAsync()).CurrentVersionId, choices);

        public Task<HttpResponseMessage> ResolveAsync(
            FieldConflictDto conflict, Guid currentVersionId, params (string, string?, string)[] choices) =>
            Client.PostAsync($"/app/api/fields/{FieldId}/conflicts/{conflict.Id}/resolve", Request(currentVersionId, choices));
    }

    private sealed record FieldIdDto(Guid Id);

    private sealed record OpenConflictDto(Guid ConflictId, Guid FieldId, string FieldName);

    private sealed record PointDto(double Lat, double Lon);

    private sealed record BoundaryDto(PointDto[] Outer);

    private sealed record LineDto(string Name, PointDto[] Points);

    private sealed record StateDto(BoundaryDto? Boundary, LineDto[] GuidanceLines);

    private sealed record VariantDto(Guid VersionId, int Number, string? DeviceName, StateDto State);

    private sealed record ConflictPartDto(string Part, string? LineName, string InUse);

    private sealed record FieldConflictDto(Guid Id, VariantDto Upload, VariantDto Other, ConflictPartDto[] Parts);

    private sealed record ResolvedDto(Guid? VersionId, int? Number);

    private sealed record PartDifferenceDto(string Part, string? LineName, string Change);

    private sealed record VersionDto(Guid Id, int Number, string? DeviceName, string Kind, PartDifferenceDto[] Changes);

    private sealed record UploadGroupDto(VersionDto[] Versions);

    private sealed record FieldDetailDto(Guid CurrentVersionId, int OpenConflicts, StateDto State, UploadGroupDto[] History);
}
