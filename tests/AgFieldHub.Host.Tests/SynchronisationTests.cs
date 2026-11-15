using System.Net;
using System.Text;
using System.Text.Json;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using AgFieldHub.Storage;
using AgFieldHub.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Host.Tests;

/// <summary>
/// Versions, device bases, conflicts and the trash, driven through the AgShare-compatible API as AgOpenGPS drives it: a full
/// upload is a read followed by a complete upload; the develop client sends change-only requests without a read before them.
/// </summary>
public sealed class SynchronisationTests(AgFieldHubFactory factory) : IClassFixture<AgFieldHubFactory>
{
    private static readonly TimeSpan Later = TimeSpan.FromMinutes(5);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <summary>How the uploading device sends its change in the CON-02 tests.</summary>
    public enum Upload
    {
        /// <summary>Release 6.8.6: a read, then the complete field.</summary>
        Full,

        /// <summary>The develop branch: only the changed part.</summary>
        Incremental,
    }

    [Theory]
    [InlineData(Upload.Full)]
    [InlineData(Upload.Incremental)]
    [Requirement("CON-02")]
    [Requirement("VER-03")]
    public async Task Unchanged_by_both_creates_no_version(Upload upload)
    {
        await using var scenario = await TwoDevicesWithOneFieldAsync();

        var response = upload == Upload.Full
            ? await scenario.FullUploadAsync(scenario.B, FieldJson())
            : await scenario.PatchBoundaryAsync(scenario.B, Boundary(1));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Single(await scenario.VersionsAsync());
    }

    [Theory]
    [InlineData(Upload.Full)]
    [InlineData(Upload.Incremental)]
    [Requirement("CON-02")]
    [Requirement("API-05")]
    public async Task Changed_only_by_the_uploading_device_takes_the_uploaded_value(Upload upload)
    {
        await using var scenario = await TwoDevicesWithOneFieldAsync();

        if (upload == Upload.Full)
        {
            await scenario.FullUploadAsync(scenario.B, FieldJson(boundary: 2));
        }
        else
        {
            await scenario.PatchBoundaryAsync(scenario.B, Boundary(2));
        }

        var versions = await scenario.VersionsAsync();
        Assert.Equal(2, versions.Count);
        Assert.Equal(upload == Upload.Full ? VersionKind.Upload : VersionKind.Change, versions[1].Kind);
        Assert.Equal(Ring(2), (await scenario.DownloadBoundaryAsync(scenario.A))[0]);
        Assert.Empty(await scenario.ConflictsAsync());
    }

    [Theory]
    [InlineData(Upload.Full)]
    [InlineData(Upload.Incremental)]
    [Requirement("CON-02")]
    [Requirement("CON-01")]
    public async Task Changed_only_by_another_device_keeps_the_current_value(Upload upload)
    {
        await using var scenario = await TwoDevicesWithOneFieldAsync();
        await scenario.FullUploadAsync(scenario.A, FieldJson(boundary: 2));

        // B is behind: it still has the first boundary, and changes only the guidance line.
        if (upload == Upload.Full)
        {
            await scenario.FullUploadAsync(scenario.B, FieldJson(boundary: 1, lines: [Line("AB 1", 5)]));
        }
        else
        {
            await scenario.PutLineAsync(scenario.B, Line("AB 1", 5));
        }

        var versions = await scenario.VersionsAsync();
        Assert.Equal(3, versions.Count);
        Assert.Equal(Ring(2), (await scenario.DownloadBoundaryAsync(scenario.A))[0]);
        Assert.Equal(LinePoints(5), (await scenario.DownloadLinesAsync(scenario.A))["AB 1"]);
        Assert.Empty(await scenario.ConflictsAsync());
    }

    [Theory]
    [InlineData(Upload.Full)]
    [InlineData(Upload.Incremental)]
    [Requirement("CON-02")]
    public async Task Changed_identically_by_both_creates_no_version(Upload upload)
    {
        await using var scenario = await TwoDevicesWithOneFieldAsync();
        await scenario.FullUploadAsync(scenario.A, FieldJson(boundary: 2));

        if (upload == Upload.Full)
        {
            await scenario.FullUploadAsync(scenario.B, FieldJson(boundary: 2));
        }
        else
        {
            await scenario.PatchBoundaryAsync(scenario.B, Boundary(2));
        }

        Assert.Equal(2, (await scenario.VersionsAsync()).Count);
        Assert.Empty(await scenario.ConflictsAsync());
    }

    [Theory]
    [InlineData(Upload.Full)]
    [InlineData(Upload.Incremental)]
    [Requirement("CON-02")]
    [Requirement("CON-04")]
    public async Task Changed_differently_by_both_is_a_conflict_and_the_latest_upload_becomes_current(Upload upload)
    {
        await using var scenario = await TwoDevicesWithOneFieldAsync();
        await scenario.FullUploadAsync(scenario.A, FieldJson(boundary: 2));

        var response = upload == Upload.Full
            ? await scenario.FullUploadAsync(scenario.B, FieldJson(boundary: 3))
            : await scenario.PatchBoundaryAsync(scenario.B, Boundary(3));

        // The conflicting upload is accepted, and a download returns it.
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(Ring(3), (await scenario.DownloadBoundaryAsync(scenario.A))[0]);

        // Both variants remain available.
        var versions = await scenario.VersionsAsync();
        var conflict = Assert.Single(await scenario.ConflictsAsync());
        Assert.Equal(["boundary"], conflict.Parts);
        Assert.Equal(versions[2].Id, conflict.VersionId);
        Assert.Equal(versions[1].Id, conflict.OtherVersionId);
        Assert.Equal(versions[0].Id, conflict.BaseVersionId);
        Assert.Null(conflict.ResolutionVersionId);
        Assert.Equal(Ring(2), versions[1].State.Boundary!.Outer.Select(ToPair).ToList());
    }

    [Theory]
    [InlineData(Upload.Full)]
    [InlineData(Upload.Incremental)]
    [Requirement("CON-02")]
    public async Task Deleting_a_part_that_another_device_changed_is_a_conflict(Upload upload)
    {
        await using var scenario = await TwoDevicesWithOneFieldAsync();
        await scenario.FullUploadAsync(scenario.A, FieldJson(boundary: 1, lines: [Line("AB 1", 5)]));

        if (upload == Upload.Full)
        {
            await scenario.FullUploadAsync(scenario.B, FieldJson(boundary: 1, lines: []));
        }
        else
        {
            await scenario.DeleteLineAsync(scenario.B, "AB 1");
        }

        var conflict = Assert.Single(await scenario.ConflictsAsync());
        Assert.Equal(["line:AB 1"], conflict.Parts);
        Assert.Empty(await scenario.DownloadLinesAsync(scenario.A));
    }

    [Fact]
    [Requirement("CON-01")]
    public async Task A_device_that_is_behind_does_not_revert_another_devices_change_on_its_next_upload()
    {
        await using var scenario = await TwoDevicesWithOneFieldAsync();
        await scenario.FullUploadAsync(scenario.A, FieldJson(boundary: 2));

        // B uploads its old state twice, for example on two field closes, without downloading in between.
        scenario.Clock.Advance(Later);
        await scenario.FullUploadAsync(scenario.B, FieldJson(boundary: 1));
        scenario.Clock.Advance(Later);
        await scenario.FullUploadAsync(scenario.B, FieldJson(boundary: 1));

        Assert.Equal(2, (await scenario.VersionsAsync()).Count);
        Assert.Equal(Ring(2), (await scenario.DownloadBoundaryAsync(scenario.A))[0]);
        Assert.Empty(await scenario.ConflictsAsync());
    }

    [Fact]
    [Requirement("CON-01")]
    public async Task A_device_that_is_behind_and_changes_a_part_twice_has_no_conflict_with_itself()
    {
        await using var scenario = await TwoDevicesWithOneFieldAsync();
        await scenario.FullUploadAsync(scenario.A, FieldJson(boundary: 2));

        scenario.Clock.Advance(Later);
        await scenario.FullUploadAsync(scenario.B, FieldJson(name: "First rename", boundary: 1));
        scenario.Clock.Advance(Later);
        await scenario.FullUploadAsync(scenario.B, FieldJson(name: "Second rename", boundary: 1));

        Assert.Empty(await scenario.ConflictsAsync());
        var versions = await scenario.VersionsAsync();
        Assert.Equal("Second rename", versions[^1].State.Name);
        Assert.Equal(Ring(2), versions[^1].State.Boundary!.Outer.Select(ToPair).ToList());
    }

    [Fact]
    [Requirement("CON-01")]
    public async Task A_device_that_is_behind_and_sends_a_change_does_not_revert_another_devices_change_later()
    {
        await using var scenario = await TwoDevicesWithOneFieldAsync();
        await scenario.FullUploadAsync(scenario.A, FieldJson(boundary: 2));

        // The develop client of B, which is behind, changes only a guidance line. Later it sends a full upload, for example
        // because a change-only request failed. Its boundary is still the first one.
        scenario.Clock.Advance(Later);
        await scenario.PutLineAsync(scenario.B, Line("AB 1", 5));
        scenario.Clock.Advance(Later);
        await scenario.FullUploadAsync(scenario.B, FieldJson(boundary: 1, lines: [Line("AB 1", 5)]));

        Assert.Equal(Ring(2), (await scenario.DownloadBoundaryAsync(scenario.A))[0]);
        Assert.Equal(LinePoints(5), (await scenario.DownloadLinesAsync(scenario.A))["AB 1"]);
        Assert.Empty(await scenario.ConflictsAsync());
    }

    [Fact]
    [Requirement("CON-01")]
    [Requirement("NFR-02")]
    public async Task A_device_without_a_base_that_sends_a_change_does_not_delete_parts_it_never_knew()
    {
        await using var scenario = await TwoDevicesWithOneFieldAsync();
        var c = await factory.AddDeviceAsync((await scenario.FieldAsync()).UserId, "Third tractor");
        var third = new TestClient(c.DeviceId, factory.CreateClient(c));

        // C has never read or uploaded the field, for example because the server was restored from an older backup. It sends
        // a new boundary, and later a full upload without the guidance line it never had.
        await scenario.PatchBoundaryAsync(third, Boundary(2));
        scenario.Clock.Advance(Later);
        await scenario.FullUploadAsync(third, FieldJson(boundary: 2, lines: []));

        Assert.Equal(Ring(2), (await scenario.DownloadBoundaryAsync(scenario.A))[0]);
        Assert.Equal(["AB 1"], (await scenario.DownloadLinesAsync(scenario.A)).Keys);
        third.Http.Dispose();
    }

    [Fact]
    [Requirement("CON-01")]
    public async Task Reads_never_make_a_device_look_up_to_date()
    {
        await using var scenario = await TwoDevicesWithOneFieldAsync();
        await scenario.FullUploadAsync(scenario.A, FieldJson(boundary: 2));

        // B reads the field without storing it: the download dialog's automatic preview, a preview, Download All. Later it
        // uploads its own copy, which still has the first boundary, with a new guidance line.
        scenario.Clock.Advance(Later);
        await scenario.GetAsync(scenario.B);
        scenario.Clock.Advance(Later);
        await scenario.GetAsync(scenario.B);
        await scenario.GetAsync(scenario.B);
        scenario.Clock.Advance(Later);
        await scenario.FullUploadAsync(scenario.B, FieldJson(boundary: 1, lines: [Line("AB 1", 0), Line("AB 2", 5)]));

        Assert.Equal(Ring(2), (await scenario.DownloadBoundaryAsync(scenario.A))[0]);
        Assert.Equal(["AB 1", "AB 2"], (await scenario.DownloadLinesAsync(scenario.A)).Keys);
        Assert.Empty(await scenario.ConflictsAsync());
    }

    [Fact]
    [Requirement("CON-01")]
    public async Task A_download_followed_by_a_change_to_another_part_needs_no_conflict()
    {
        await using var scenario = await TwoDevicesWithOneFieldAsync();
        await scenario.FullUploadAsync(scenario.A, FieldJson(boundary: 2));

        // B downloads A's boundary and renames the field.
        scenario.Clock.Advance(Later);
        await scenario.DownloadJsonAsync(scenario.B);
        await scenario.FullUploadAsync(scenario.B, FieldJson(name: "Renamed", boundary: 2));

        var versions = await scenario.VersionsAsync();
        Assert.Equal("Renamed", versions[^1].State.Name);
        Assert.Equal(Ring(2), versions[^1].State.Boundary!.Outer.Select(ToPair).ToList());
        Assert.Empty(await scenario.ConflictsAsync());
    }

    [Fact]
    [Requirement("CON-01")]
    [Requirement("CON-04")]
    public async Task A_download_followed_by_a_change_to_the_same_part_is_a_conflict_with_the_latest_upload_current()
    {
        await using var scenario = await TwoDevicesWithOneFieldAsync();
        await scenario.FullUploadAsync(scenario.A, FieldJson(boundary: 2));

        // B downloads A's boundary and changes it further. Reads do not count, so the server cannot tell that B worked from A's
        // boundary (ADR-0029). The conflict asks the user to confirm; B's boundary is current.
        scenario.Clock.Advance(Later);
        await scenario.DownloadJsonAsync(scenario.B);
        await scenario.FullUploadAsync(scenario.B, FieldJson(boundary: 3));

        Assert.Equal(Ring(3), (await scenario.DownloadBoundaryAsync(scenario.A))[0]);
        Assert.Equal(["boundary"], Assert.Single(await scenario.ConflictsAsync()).Parts);
    }

    [Fact]
    [Requirement("CON-03")]
    [Requirement("VER-03")]
    public async Task A_download_and_upload_round_trip_creates_no_version()
    {
        await using var scenario = await TwoDevicesWithOneFieldAsync();

        // AgOpenGPS repeats the first point of a ring at the end before it uploads. Coordinates may change slightly.
        var downloaded = await scenario.DownloadBoundaryAsync(scenario.B);
        var roundTrip = downloaded[0].Append(downloaded[0][0]).Select(point => (point.Latitude + 1e-9, point.Longitude - 1e-9)).ToList();
        scenario.Clock.Advance(Later);
        await scenario.FullUploadAsync(scenario.B, FieldJson(outer: roundTrip));

        Assert.Single(await scenario.VersionsAsync());
    }

    [Fact]
    [Requirement("CON-03")]
    public async Task Moving_a_boundary_point_by_more_than_one_centimetre_creates_a_version()
    {
        await using var scenario = await TwoDevicesWithOneFieldAsync();

        // 2e-7 degrees of latitude are about 2.2 cm.
        var moved = Ring(1);
        moved[1] = (moved[1].Latitude + 2e-7, moved[1].Longitude);
        await scenario.FullUploadAsync(scenario.A, FieldJson(outer: moved));

        Assert.Equal(2, (await scenario.VersionsAsync()).Count);
    }

    [Fact]
    [Requirement("API-05")]
    public async Task Change_only_requests_produce_the_same_state_as_full_uploads_of_the_same_changes()
    {
        await using var incremental = await TwoDevicesWithOneFieldAsync();
        await using var full = await TwoDevicesWithOneFieldAsync();

        await incremental.PatchBoundaryAsync(incremental.A, Boundary(2));
        await incremental.PutLineAsync(incremental.A, Line("AB 2", 7));
        await incremental.PutLineAsync(incremental.A, Line("AB 1", 3));
        await incremental.DeleteLineAsync(incremental.A, "AB 2");
        await full.FullUploadAsync(full.A, FieldJson(boundary: 2, lines: [Line("AB 1", 0)]));
        await full.FullUploadAsync(full.A, FieldJson(boundary: 2, lines: [Line("AB 1", 0), Line("AB 2", 7)]));
        await full.FullUploadAsync(full.A, FieldJson(boundary: 2, lines: [Line("AB 1", 3), Line("AB 2", 7)]));
        await full.FullUploadAsync(full.A, FieldJson(boundary: 2, lines: [Line("AB 1", 3)]));

        Assert.Equal(await full.DownloadJsonAsync(full.A, withoutVolatileValues: true), await incremental.DownloadJsonAsync(incremental.A, withoutVolatileValues: true));
        Assert.Equal(5, (await incremental.VersionsAsync()).Count);
    }

    [Fact]
    [Requirement("API-05")]
    public async Task Deleting_a_guidance_line_stores_the_name_instead_of_an_original()
    {
        await using var scenario = await TwoDevicesWithOneFieldAsync();

        await scenario.DeleteLineAsync(scenario.A, "AB 1");

        var version = (await scenario.VersionsAsync())[1];
        Assert.Equal(VersionKind.Change, version.Kind);
        Assert.Null(version.OriginalHash);
        Assert.Equal(new RecordedChange("AB 1"), version.Change);
    }

    [Fact]
    [Requirement("API-05")]
    public async Task Change_only_requests_for_unknown_fields_and_fields_in_the_trash_return_404()
    {
        await using var scenario = await TwoDevicesWithOneFieldAsync();
        var unknown = scenario with { FieldId = Guid.NewGuid() };

        Assert.Equal(HttpStatusCode.NotFound, (await unknown.PatchBoundaryAsync(scenario.A, Boundary(2))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await unknown.PutLineAsync(scenario.A, Line("AB 2", 1))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await unknown.DeleteLineAsync(scenario.A, "AB 1")).StatusCode);

        await scenario.DeleteFieldAsync(scenario.A);
        Assert.Equal(HttpStatusCode.NotFound, (await scenario.PatchBoundaryAsync(scenario.A, Boundary(2))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await scenario.PutLineAsync(scenario.A, Line("AB 2", 1))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await scenario.DeleteLineAsync(scenario.A, "AB 1")).StatusCode);
        Assert.Single(await scenario.VersionsAsync());
    }

    [Fact]
    [Requirement("API-05")]
    public async Task An_invalid_change_is_rejected_and_stores_nothing()
    {
        await using var scenario = await TwoDevicesWithOneFieldAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await scenario.SendAsync(scenario.A, HttpMethod.Patch, "/boundary", "not json")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await scenario.SendAsync(scenario.A, HttpMethod.Delete, "/ablines", null)).StatusCode);
        Assert.Single(await scenario.VersionsAsync());
    }

    [Fact]
    [Requirement("API-06")]
    [Requirement("NFR-02")]
    public async Task Deleting_a_field_moves_it_to_the_trash()
    {
        await using var scenario = await TwoDevicesWithOneFieldAsync();

        var response = await scenario.DeleteFieldAsync(scenario.A);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await scenario.GetAsync(scenario.B)).StatusCode);
        Assert.Equal("[]", await (await scenario.B.Http.GetAsync("/api/fields", Cancellation)).Content.ReadAsStringAsync(Cancellation));
        Assert.Equal(HttpStatusCode.NotFound, (await scenario.DeleteFieldAsync(scenario.B)).StatusCode);

        var field = await scenario.FieldAsync();
        Assert.NotNull(field.TrashedAt);
        Assert.Equal(scenario.A.DeviceId, field.TrashedByDeviceId);
        Assert.Single(await scenario.VersionsAsync());
    }

    [Fact]
    [Requirement("DEL-02")]
    public async Task An_upload_to_a_field_in_the_trash_restores_it_as_a_new_version()
    {
        await using var scenario = await TwoDevicesWithOneFieldAsync();
        await scenario.DeleteFieldAsync(scenario.A);

        scenario.Clock.Advance(Later);
        var response = await scenario.FullUploadAsync(scenario.B, FieldJson());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, (await scenario.VersionsAsync()).Count);
        Assert.Null((await scenario.FieldAsync()).TrashedAt);
        Assert.Equal(HttpStatusCode.OK, (await scenario.GetAsync(scenario.A)).StatusCode);

        // Which device deleted the field and which restored it.
        var activities = await scenario.ActivitiesAsync();
        Assert.Contains(activities, activity => activity.Kind == ActivityKind.Deletion && activity.DeviceId == scenario.A.DeviceId);
        Assert.Contains(activities, activity => activity.Kind == ActivityKind.Restoration && activity.DeviceId == scenario.B.DeviceId);
    }

    [Fact]
    [Requirement("DEL-02")]
    [Requirement("API-08")]
    public async Task Restoring_by_upload_keeps_the_public_flag()
    {
        await using var scenario = await TwoDevicesWithOneFieldAsync();
        await scenario.PutAsync(scenario.A, FieldJson().Replace("\"IsPublic\":false", "\"IsPublic\":true", StringComparison.Ordinal));
        await scenario.DeleteFieldAsync(scenario.A);

        // The client's read for the public flag returns 404 for a field in the trash, so it sends false.
        scenario.Clock.Advance(Later);
        await scenario.FullUploadAsync(scenario.B, FieldJson());

        Assert.True((await scenario.FieldAsync()).IsPublic);
    }

    [Fact]
    [Requirement("VER-02")]
    [Requirement("NFR-02")]
    public async Task Simultaneous_writes_to_one_field_are_processed_one_after_another()
    {
        await using var scenario = await TwoDevicesWithOneFieldAsync();

        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(i =>
            scenario.PutAsync(i % 2 == 0 ? scenario.A : scenario.B, FieldJson(name: $"Name {i}"))));

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        var versions = await scenario.VersionsAsync();
        Assert.Equal(Enumerable.Range(1, versions.Count), versions.Select(version => version.Number));
        Assert.True(versions.Count >= 2);
    }

    [Fact]
    [Requirement("DEL-04")]
    public async Task A_name_change_from_a_client_is_accepted_as_a_new_version()
    {
        await using var scenario = await TwoDevicesWithOneFieldAsync();

        await scenario.FullUploadAsync(scenario.A, FieldJson(name: "New name"));

        var versions = await scenario.VersionsAsync();
        Assert.Equal(["Field", "New name"], versions.Select(version => version.State.Name));
        Assert.Equal("New name", (await scenario.FieldAsync()).Name);
    }

    [Fact]
    [Requirement("API-07")]
    public async Task The_public_field_search_returns_an_empty_list()
    {
        var device = await factory.AddUserWithDeviceAsync();
        using var client = factory.CreateClient(device);

        using var response = await client.GetAsync("/api/fields/public?lat=47.1&lon=8.2&radius=50", Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("[]", await response.Content.ReadAsStringAsync(Cancellation));
    }

    [Fact]
    [Requirement("NFR-02")]
    [Requirement("VER-04")]
    public async Task No_write_request_changes_or_removes_an_existing_version()
    {
        await using var scenario = await TwoDevicesWithOneFieldAsync();
        var steps = new Func<Task>[]
        {
            () => scenario.FullUploadAsync(scenario.A, FieldJson(boundary: 2)),
            () => scenario.FullUploadAsync(scenario.A, FieldJson(boundary: 2)),
            () => scenario.PatchBoundaryAsync(scenario.B, Boundary(3)),
            () => scenario.PutLineAsync(scenario.A, Line("AB 2", 4)),
            () => scenario.DeleteLineAsync(scenario.B, "AB 1"),
            () => scenario.FullUploadAsync(scenario.B, FieldJson(name: "Renamed", boundary: 1)),
            () => scenario.DeleteFieldAsync(scenario.A),
            () => scenario.PatchBoundaryAsync(scenario.A, Boundary(4)),
            () => scenario.FullUploadAsync(scenario.B, FieldJson(boundary: 5)),
        };

        var before = await scenario.VersionsAsync();
        foreach (var step in steps)
        {
            scenario.Clock.Advance(Later);
            await step();
            var after = await scenario.VersionsAsync();

            Assert.True(after.Count >= before.Count);
            foreach (var (old, now) in before.Zip(after))
            {
                Assert.Equal(old.Id, now.Id);
                Assert.True(FieldStateComparison.AreIdentical(old.State, now.State));
                Assert.Equal(old.OriginalHash, now.OriginalHash);
            }

            foreach (var hash in after.Select(version => version.OriginalHash).OfType<string>())
            {
                Assert.True(File.Exists(Path.Combine(factory.DataFolderPath, "originals", hash[..2], hash[2..4], hash)));
            }

            before = after;
        }

        await using var scope = factory.Services.CreateAsyncScope();
        var report = await scope.ServiceProvider.GetRequiredService<StateRebuild>().CheckAsync(Cancellation);
        Assert.Empty(report.Differences);
    }

    private async Task<Scenario> TwoDevicesWithOneFieldAsync()
    {
        var a = await factory.AddUserWithDeviceAsync();
        var b = await factory.AddDeviceAsync(a.UserId, "Second tractor");
        var scenario = new Scenario(factory, new TestClient(a.DeviceId, factory.CreateClient(a)), new TestClient(b.DeviceId, factory.CreateClient(b)), Guid.NewGuid());

        // A creates the field. B downloads it and uploads it unchanged, for example when the field is closed: only uploads
        // tell the server what a device knows (ADR-0029).
        await scenario.FullUploadAsync(scenario.A, FieldJson());
        await scenario.DownloadJsonAsync(scenario.B);
        scenario.Clock.Advance(Later);
        await scenario.FullUploadAsync(scenario.B, FieldJson());
        return scenario;
    }

    /// <summary>A complete field as AgOpenGPS uploads it. By default, it has one guidance line, "AB 1".</summary>
    private static string FieldJson(
        string name = "Field", double boundary = 1, List<(double Latitude, double Longitude)>? outer = null, object[]? lines = null) =>
        JsonSerializer.Serialize(new
        {
            Name = name,
            IsPublic = false,
            Origin = Coordinate((47, 8)),
            Boundary = new { Outer = (outer ?? Ring(boundary)).Select(Coordinate), Holes = Array.Empty<object>() },
            AbLines = lines ?? [Line("AB 1", 0)],
        });

    private static object Boundary(double size) => new { Outer = Ring(size).Select(Coordinate), Holes = Array.Empty<object>() };

    /// <summary>A triangle, closed, whose size grows with <paramref name="size"/> (one unit is about 100 m).</summary>
    private static List<(double Latitude, double Longitude)> Ring(double size) =>
        [(47, 8), (47, 8 + (size * 1e-3)), (47 + (size * 1e-3), 8), (47, 8)];

    /// <summary>An east-west AB line, <paramref name="offset"/> times about 11 m north of the field corner.</summary>
    private static object Line(string name, double offset) =>
        new { Name = name, Type = "AB", Coords = LinePoints(offset).Select(Coordinate) };

    private static List<(double Latitude, double Longitude)> LinePoints(double offset) =>
        [(47 + (offset * 1e-4), 8), (47 + (offset * 1e-4), 8.001)];

    private static object Coordinate((double Latitude, double Longitude) point) => new { point.Latitude, point.Longitude };

    private static (double Latitude, double Longitude) ToPair(GeoPoint point) => (point.Latitude, point.Longitude);

    public sealed record TestClient(Guid DeviceId, HttpClient Http);

    /// <summary>Two devices of one user and one field, with requests as the AgOpenGPS clients send them.</summary>
    private sealed record Scenario(AgFieldHubFactory Factory, TestClient A, TestClient B, Guid FieldId) : IAsyncDisposable
    {
        public TestClock Clock => Factory.Clock;

        public Task<HttpResponseMessage> GetAsync(TestClient device) =>
            device.Http.GetAsync($"/api/fields/{FieldId}", Cancellation);

        public Task<HttpResponseMessage> PutAsync(TestClient device, string json) => SendAsync(device, HttpMethod.Put, string.Empty, json);

        /// <summary>A full upload: a read for the public flag, then the upload, as AgOpenGPS sends it.</summary>
        public async Task<HttpResponseMessage> FullUploadAsync(TestClient device, string json)
        {
            await GetAsync(device);
            Clock.Advance(TimeSpan.FromSeconds(1));
            return await PutAsync(device, json);
        }

        public Task<HttpResponseMessage> PatchBoundaryAsync(TestClient device, object boundary) =>
            SendAsync(device, HttpMethod.Patch, "/boundary", JsonSerializer.Serialize(boundary));

        public Task<HttpResponseMessage> PutLineAsync(TestClient device, object line) =>
            SendAsync(device, HttpMethod.Put, "/ablines", JsonSerializer.Serialize(line));

        public Task<HttpResponseMessage> DeleteLineAsync(TestClient device, string name) =>
            SendAsync(device, HttpMethod.Delete, $"/ablines?name={Uri.EscapeDataString(name)}", null);

        public Task<HttpResponseMessage> DeleteFieldAsync(TestClient device) => SendAsync(device, HttpMethod.Delete, string.Empty, null);

        public async Task<HttpResponseMessage> SendAsync(TestClient device, HttpMethod method, string suffix, string? json)
        {
            using var request = new HttpRequestMessage(method, $"/api/fields/{FieldId}{suffix}");
            if (json is not null)
            {
                request.Content = new StringContent(json, Encoding.UTF8, "application/json");
            }

            return await device.Http.SendAsync(request, Cancellation);
        }

        /// <summary>A read of the field by the device, as a download, a preview or the public-flag check sends it.</summary>
        public async Task<string> DownloadJsonAsync(TestClient device, bool withoutVolatileValues = false)
        {
            using var response = await GetAsync(device);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var json = await response.Content.ReadAsStringAsync(Cancellation);
            if (!withoutVolatileValues)
            {
                return json;
            }

            var node = System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();
            node.Remove("CreatedAt");
            node.Remove("Id");
            return node.ToJsonString();
        }

        public async Task<List<List<(double Latitude, double Longitude)>>> DownloadBoundaryAsync(TestClient device)
        {
            using var json = JsonDocument.Parse(await DownloadJsonAsync(device));
            return [.. json.RootElement.GetProperty("Boundaries").EnumerateArray().Select(ring =>
                ring.EnumerateArray().Select(point => (point.GetProperty("Latitude").GetDouble(), point.GetProperty("Longitude").GetDouble())).ToList())];
        }

        public async Task<Dictionary<string, List<(double Latitude, double Longitude)>>> DownloadLinesAsync(TestClient device)
        {
            using var json = JsonDocument.Parse(await DownloadJsonAsync(device));
            return json.RootElement.GetProperty("AbLines").EnumerateArray().ToDictionary(
                line => line.GetProperty("Name").GetString()!,
                line => line.GetProperty("Coords").EnumerateArray().Select(point => (point.GetProperty("Latitude").GetDouble(), point.GetProperty("Longitude").GetDouble())).ToList());
        }

        public async Task<Field> FieldAsync()
        {
            await using var scope = Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
            var deviceUser = await db.Devices.Where(device => device.Id == A.DeviceId).Select(device => device.UserId).SingleAsync(Cancellation);
            return await db.Fields.AsNoTracking().SingleAsync(field => field.UserId == deviceUser && field.ExternalId == FieldId, Cancellation);
        }

        public async Task<List<FieldVersion>> VersionsAsync()
        {
            var field = await FieldAsync();
            await using var scope = Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
            return await db.Versions.AsNoTracking().Where(version => version.FieldId == field.Id).OrderBy(version => version.Number).ToListAsync(Cancellation);
        }

        public async Task<List<Conflict>> ConflictsAsync()
        {
            var field = await FieldAsync();
            await using var scope = Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
            return await db.Conflicts.AsNoTracking().Where(conflict => conflict.FieldId == field.Id).ToListAsync(Cancellation);
        }

        public async Task<List<Activity>> ActivitiesAsync()
        {
            var field = await FieldAsync();
            await using var scope = Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
            return await db.Activities.AsNoTracking().Where(activity => activity.FieldId == field.Id).ToListAsync(Cancellation);
        }

        public ValueTask DisposeAsync()
        {
            A.Http.Dispose();
            B.Http.Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
