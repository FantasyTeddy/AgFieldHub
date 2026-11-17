using System.Net;
using AgFieldHub.Testing;

namespace AgFieldHub.Host.Tests.WebApi;

/// <summary>Fields in the web API: list, map data, history and comparison.</summary>
public sealed class FieldTests(AgFieldHubFactory factory) : IClassFixture<AgFieldHubFactory>
{
    [Fact]
    [Requirement("UI-04")]
    public async Task The_list_shows_each_field_with_its_area_and_boundary()
    {
        var (client, device) = await LoggedInWithDeviceAsync();
        await AgShareUploads.UploadAsync(device, Guid.NewGuid(), AgShareUploads.Field("North", side: 100));

        var fields = await client.GetJsonAsync<FieldListItemDto[]>("/app/api/fields");

        var field = Assert.Single(fields);
        Assert.Equal("North", field.Name);
        Assert.InRange(field.Area, 9_900, 10_100);
        Assert.Equal(5, field.Boundary!.Outer.Length);
        Assert.Empty(field.PossibleDuplicates);
    }

    [Fact]
    [Requirement("VER-07")]
    public async Task Fields_with_the_same_name_or_overlapping_boundaries_are_marked_but_kept()
    {
        var (client, device) = await LoggedInWithDeviceAsync();
        await AgShareUploads.UploadAsync(device, Guid.NewGuid(), AgShareUploads.Field("North", east: 0));
        await AgShareUploads.UploadAsync(device, Guid.NewGuid(), AgShareUploads.Field(" north ", east: 5_000));
        await AgShareUploads.UploadAsync(device, Guid.NewGuid(), AgShareUploads.Field("South", east: 10_000));
        await AgShareUploads.UploadAsync(device, Guid.NewGuid(), AgShareUploads.Field("South copy", east: 10_050));
        await AgShareUploads.UploadAsync(device, Guid.NewGuid(), AgShareUploads.Field("Neighbour", east: 10_100));

        var fields = (await client.GetJsonAsync<FieldListItemDto[]>("/app/api/fields")).ToDictionary(field => field.Name);

        Assert.Equal(5, fields.Count);
        Assert.Equal([fields[" north "].Id], fields["North"].PossibleDuplicates);
        Assert.Equal([fields["South copy"].Id], fields["South"].PossibleDuplicates);
        // Half of "South copy" lies on "South", the other half on "Neighbour", which only touches "South".
        Assert.Equal(
            new[] { fields["South"].Id, fields["Neighbour"].Id }.Order(),
            fields["South copy"].PossibleDuplicates.Order());
        Assert.Equal([fields["South copy"].Id], fields["Neighbour"].PossibleDuplicates);
    }

    [Fact]
    [Requirement("UI-04")]
    public async Task A_field_with_a_boundary_that_crosses_itself_does_not_break_the_list()
    {
        var (client, device) = await LoggedInWithDeviceAsync();
        const string bowtie = """
            {"Name":"Bowtie","IsPublic":false,"Origin":{"Latitude":47,"Longitude":8},
             "Boundary":{"Outer":[{"Latitude":47,"Longitude":8},{"Latitude":47.001,"Longitude":8.001},
               {"Latitude":47,"Longitude":8.001},{"Latitude":47.001,"Longitude":8},{"Latitude":47,"Longitude":8}],"Holes":[]},
             "AbLines":[]}
            """;
        await AgShareUploads.UploadAsync(device, Guid.NewGuid(), bowtie);
        await AgShareUploads.UploadAsync(device, Guid.NewGuid(), AgShareUploads.Field("North"));

        var fields = await client.GetJsonAsync<FieldListItemDto[]>("/app/api/fields");

        Assert.Equal(2, fields.Length);
    }

    [Fact]
    [Requirement("UI-05")]
    public async Task The_history_groups_versions_by_upload_and_shows_what_each_changed()
    {
        var (client, device) = await LoggedInWithDeviceAsync();
        var externalId = Guid.NewGuid();
        await AgShareUploads.UploadAsync(device, externalId, AgShareUploads.Field("North", lines: ("AB 1", 10)));
        factory.Clock.Advance(TimeSpan.FromHours(1));
        await AgShareUploads.UploadAsync(device, externalId, AgShareUploads.Field("North", side: 120, lines: ("AB 1", 10)));
        factory.Clock.Advance(TimeSpan.FromSeconds(10));
        await AgShareUploads.UploadAsync(
            device, externalId, AgShareUploads.Field("North", side: 120, lines: [("AB 1", 10), ("AB 2", 30)]));

        var id = Assert.Single(await client.GetJsonAsync<FieldListItemDto[]>("/app/api/fields")).Id;
        var detail = await client.GetJsonAsync<FieldDetailDto>($"/app/api/fields/{id}");

        Assert.Equal(2, detail.History.Length);
        Assert.Equal("Tractor", detail.History[0].DeviceName);
        Assert.Equal([3, 2], detail.History[0].Versions.Select(version => version.Number));
        Assert.Equal([1], detail.History[1].Versions.Select(version => version.Number));
        Assert.Equal([new PartDifferenceDto("GuidanceLine", "AB 2", "Added")], detail.History[0].Versions[0].Changes);
        Assert.Equal([new PartDifferenceDto("Boundary", null, "Changed")], detail.History[0].Versions[1].Changes);
        Assert.Contains(new PartDifferenceDto("Name", null, "Added"), detail.History[1].Versions[0].Changes);
        Assert.Equal(detail.History[0].Versions[0].Id, detail.CurrentVersionId);
        Assert.Equal(2, detail.State.GuidanceLines.Length);
        Assert.InRange(detail.Area, 14_200, 14_600);
    }

    [Fact]
    [Requirement("UI-05")]
    public async Task A_version_is_compared_with_the_current_one()
    {
        var (client, device) = await LoggedInWithDeviceAsync();
        var externalId = Guid.NewGuid();
        await AgShareUploads.UploadAsync(device, externalId, AgShareUploads.Field("North", lines: ("AB 1", 10)));
        factory.Clock.Advance(TimeSpan.FromHours(1));
        await AgShareUploads.UploadAsync(device, externalId, AgShareUploads.Field("North field", lines: ("AB 2", 20)));

        var id = Assert.Single(await client.GetJsonAsync<FieldListItemDto[]>("/app/api/fields")).Id;
        var first = (await client.GetJsonAsync<FieldDetailDto>($"/app/api/fields/{id}")).History[1].Versions[0];
        var version = await client.GetJsonAsync<VersionDetailDto>($"/app/api/fields/{id}/versions/{first.Id}");

        Assert.False(version.IsCurrent);
        Assert.Equal("North", version.State.Name);
        Assert.Equal(
            new[]
            {
                new PartDifferenceDto("Name", null, "Changed"),
                new PartDifferenceDto("GuidanceLine", "AB 1", "Removed"),
                new PartDifferenceDto("GuidanceLine", "AB 2", "Added"),
            }.OrderBy(difference => difference.ToString()),
            version.DifferencesToCurrent.OrderBy(difference => difference.ToString()));
    }

    [Fact]
    public async Task Other_users_fields_cannot_be_seen()
    {
        var (owner, device) = await LoggedInWithDeviceAsync();
        await AgShareUploads.UploadAsync(device, Guid.NewGuid(), AgShareUploads.Field("North"));
        var id = Assert.Single(await owner.GetJsonAsync<FieldListItemDto[]>("/app/api/fields")).Id;
        var versionId = (await owner.GetJsonAsync<FieldDetailDto>($"/app/api/fields/{id}")).CurrentVersionId;
        using var other = await factory.CreateLoggedInClientAsync(await factory.AddUserAsync());

        Assert.Empty(await other.GetJsonAsync<FieldListItemDto[]>("/app/api/fields"));
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/app/api/fields/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/app/api/fields/{id}/versions/{versionId}")).StatusCode);
    }

    [Fact]
    public async Task Fields_require_a_login()
    {
        using var client = factory.CreateWebClient();
        await client.OpenAsync();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/app/api/fields")).StatusCode);
    }

    private async Task<(WebClient Client, HttpClient Device)> LoggedInWithDeviceAsync()
    {
        var user = await factory.AddUserAsync();
        var device = await factory.AddDeviceAsync(user.Id, "Tractor");
        return (await factory.CreateLoggedInClientAsync(user), factory.CreateClient(device));
    }

    private sealed record PointDto(double Lat, double Lon);

    private sealed record BoundaryDto(PointDto[] Outer, PointDto[][] Holes);

    private sealed record GuidanceLineDto(string Name, string Type, PointDto[] Points);

    private sealed record FieldStateDto(string Name, PointDto Origin, BoundaryDto? Boundary, GuidanceLineDto[] GuidanceLines);

    private sealed record FieldListItemDto(
        Guid Id, string Name, BoundaryDto? Boundary, double Area, DateTimeOffset LastChangedAt, int OpenConflicts, Guid[] PossibleDuplicates);

    private sealed record PartDifferenceDto(string Part, string? LineName, string Change);

    private sealed record VersionDto(Guid Id, int Number, DateTimeOffset CreatedAt, string? DeviceName, string Kind, PartDifferenceDto[] Changes);

    private sealed record UploadGroupDto(string? DeviceName, VersionDto[] Versions);

    private sealed record FieldDetailDto(
        Guid Id, FieldStateDto State, double Area, Guid CurrentVersionId, int OpenConflicts, UploadGroupDto[] History);

    private sealed record VersionDetailDto(
        Guid Id, int Number, bool IsCurrent, FieldStateDto State, PartDifferenceDto[] DifferencesToCurrent);
}
