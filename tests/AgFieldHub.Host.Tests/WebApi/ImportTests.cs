using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using AgFieldHub.Storage;
using AgFieldHub.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Row = AgFieldHub.Host.Tests.TestShapefile.Row;
using Square = AgFieldHub.Host.Tests.TestShapefile.Square;

namespace AgFieldHub.Host.Tests.WebApi;

/// <summary>Importing fields from a file: reading it, choosing areas and names, and what comes of it.</summary>
[Requirement("IO-07")]
public sealed class ImportTests(AgFieldHubFactory factory) : IClassFixture<AgFieldHubFactory>
{
    private static readonly byte[] ThreeFields = TestShapefile.Create(
        new Row("Miller", "1", new Square(0, 100)), new Row("Miller", "2", new Square(1000, 200)), new Row("Huber", "1", new Square(2000, 100)));

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Reading_a_file_shows_its_areas_and_stores_nothing()
    {
        var (browser, user, _) = await FarmAsync();

        var preview = await ReadAsync(browser, ThreeFields);

        Assert.Equal("shapefile", preview.Format);
        Assert.Equal(["FARM", "NUMBER"], preview.Columns);
        Assert.Equal([(1, "Miller"), (2, "Miller"), (3, "Huber")], preview.Areas.Select(area => (area.Row, area.Values[0])));
        Assert.Equal(10_000, preview.Areas[0].Area, 50d);
        Assert.Equal(4, preview.Areas[0].Boundary.Outer.Length);
        Assert.All(preview.Areas, area => Assert.True(area is { Tiny: false, SameAs: null, Existing: null }));
        Assert.Null(preview.Datum);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
        Assert.False(await db.Fields.AnyAsync(field => field.FarmId == user.FarmId, Cancellation));
        var hash = ContentHash.Compute(ThreeFields);
        Assert.Equal(await db.Versions.AnyAsync(version => version.OriginalHash == hash, Cancellation), await db.Originals.AnyAsync(original => original.Hash == hash, Cancellation));
    }

    [Fact]
    [Requirement("VER-04")]
    public async Task Selected_areas_become_fields_that_devices_download_and_the_original_rebuilds()
    {
        var (browser, user, device) = await FarmAsync();
        var existing = Guid.NewGuid();
        await AgShareUploads.FullUploadAsync(device, factory.Clock, existing, AgShareUploads.Field("Existing", east: 9000));
        factory.Clock.Advance(TimeSpan.FromMinutes(1));

        var ids = await ImportAsync(browser, ThreeFields, (1, 1, "Miller-1"), (3, 1, "Huber: 1"));

        var fields = await browser.GetJsonAsync<FieldDto[]>("~/fields");
        Assert.Equal(["Existing", "Huber- 1", "Miller-1"], fields.Select(field => field.Name));
        var detail = await browser.GetJsonAsync<DetailDto>($"~/fields/{ids[1]}");
        var version = Assert.Single(Assert.Single(detail.History).Versions);
        Assert.Equal(("Import", "fields_2026.zip", "shapefile"), (version.Kind, version.ImportedFrom!.FileName, version.ImportedFrom.Format));
        var others = await browser.GetJsonAsync<DetailDto>($"~/fields/{fields[0].Id}");
        Assert.Null(Assert.Single(Assert.Single(others.History).Versions).ImportedFrom);

        // One entry for the whole import, however many fields it has.
        var activity = (await browser.GetJsonAsync<JsonElement>("~/dashboard")).GetProperty("activity");
        Assert.Equal(["Import", "Upload"], activity.EnumerateArray().Select(entry => entry.GetProperty("kind").GetString()));
        Assert.Equal(2, activity[0].GetProperty("fieldCount").GetInt32());
        Assert.Equal("Miller-1", activity[0].GetProperty("fieldName").GetString());

        var list = JsonElement.Parse(await device.GetStringAsync("/api/fields", Cancellation));
        Assert.Equal(3, list.GetArrayLength());
        var imported = list.EnumerateArray().Single(field => field.GetProperty("Name").GetString() == "Miller-1");
        var download = JsonElement.Parse(await device.GetStringAsync($"/api/fields/{imported.GetProperty("Id").GetGuid()}", Cancellation));
        Assert.Equal("Miller-1", download.GetProperty("Name").GetString());

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
        var hashes = await db.Versions.Where(row => ids.Contains(row.FieldId)).Select(row => row.OriginalHash).ToListAsync(Cancellation);
        Assert.Equal([ContentHash.Compute(ThreeFields)], hashes.Distinct());
        Assert.Equal(user.FarmId, (await db.Fields.SingleAsync(field => field.Id == ids[0], Cancellation)).FarmId);
        var report = await scope.ServiceProvider.GetRequiredService<StateRebuild>().CheckAsync(Cancellation);
        Assert.Empty(report.Differences);
    }

    /// <summary>AgOpenGPS downloads an imported field, spaces its points anew and uploads it with a guidance line.</summary>
    [Fact]
    [Requirement("SYN-02")]
    public async Task A_device_that_uploads_an_imported_field_adds_a_version_without_a_conflict()
    {
        var (browser, _, device) = await FarmAsync();
        var id = Assert.Single(await ImportAsync(browser, ThreeFields, (1, 1, "Miller-1")));
        var externalId = JsonElement.Parse(await device.GetStringAsync("/api/fields", Cancellation))[0].GetProperty("Id").GetGuid();

        await AgShareUploads.FullUploadAsync(device, factory.Clock, externalId, AgShareUploads.Field("Miller-1", lines: ("AB 1", 10)));

        var detail = await browser.GetJsonAsync<DetailDto>($"~/fields/{id}");
        Assert.Equal([2, 1], detail.History.SelectMany(group => group.Versions).Select(version => version.Number));
        Assert.Equal(0, detail.OpenConflicts);
        Assert.Equal(["Import"], detail.History.SelectMany(group => group.Versions).Where(version => version.ImportedFrom is not null).Select(version => version.Kind));

        // The imported version can be restored, and everything still follows from the originals.
        var versionId = detail.History.SelectMany(group => group.Versions).Single(version => version.Number == 1).Id;
        using var restored = await browser.PostAsync($"~/fields/{id}/versions/{versionId}/restore", null);
        Assert.True(restored.IsSuccessStatusCode, $"{restored.StatusCode}");
        await using var scope = factory.Services.CreateAsyncScope();
        Assert.Empty((await scope.ServiceProvider.GetRequiredService<StateRebuild>().CheckAsync(Cancellation)).Differences);
    }

    [Fact]
    public async Task Fields_that_are_already_there_are_pointed_out_also_after_AgOpenGPS_moved_a_corner()
    {
        var (browser, _, device) = await FarmAsync();
        var ids = await ImportAsync(browser, ThreeFields, (1, 1, "A"), (2, 1, "B"));
        // The boundary of A comes back a little smaller.
        var externalId = JsonElement.Parse(await device.GetStringAsync("/api/fields", Cancellation)).EnumerateArray()
            .Single(field => field.GetProperty("Name").GetString() == "A").GetProperty("Id").GetGuid();
        await AgShareUploads.FullUploadAsync(device, factory.Clock, externalId, AgShareUploads.Field("A", side: 99.4));

        var preview = await ReadAsync(browser, ThreeFields);

        Assert.Equal([ids[0], ids[1], null], preview.Areas.Select(area => area.Existing?.Id));
        Assert.Equal("A", preview.Areas[0].Existing!.Name);

        // Importing it again creates another field and leaves the first one alone.
        await ImportAsync(browser, ThreeFields, (2, 1, "B again"));
        Assert.Equal(3, (await browser.GetJsonAsync<FieldDto[]>("~/fields")).Length);
        Assert.Single((await browser.GetJsonAsync<DetailDto>($"~/fields/{ids[1]}")).History);
    }

    [Fact]
    public async Task A_field_of_clearly_different_size_or_in_the_trash_is_not_the_same()
    {
        var (browser, _, device) = await FarmAsync();
        await AgShareUploads.FullUploadAsync(device, factory.Clock, Guid.NewGuid(), AgShareUploads.Field("Larger", side: 103));
        var trashed = Assert.Single(await ImportAsync(browser, ThreeFields, (3, 1, "C")));
        (await browser.PostAsync($"~/fields/{trashed}/trash", null)).Dispose();

        Assert.All((await ReadAsync(browser, ThreeFields)).Areas, area => Assert.Null(area.Existing));
    }

    [Fact]
    public async Task Boundaries_that_occur_again_and_tiny_parts_are_marked()
    {
        var (browser, _, _) = await FarmAsync();
        var file = TestShapefile.Create(
            new Row("Miller", "corn", new Square(0, 100)),
            new Row("Miller", "with rest", new Square(1000, 200), new Square(1500, 6)),
            new Row("Miller", "wheat", new Square(0, 100)),
            new Row("Miller", "oats", new Square(0, 100)),
            new Row("Miller", "small", new Square(3000, 6)));

        var preview = await ReadAsync(browser, file);

        Assert.Equal([(1, 1), (2, 1), (2, 2), (3, 1), (4, 1), (5, 1)], preview.Areas.Select(area => (area.Row, area.Part)));
        Assert.Equal([null, null, null, 0, 0, null], preview.Areas.Select(area => area.SameAs));
        // A whole shape that is this small was drawn on purpose.
        Assert.Equal([false, false, true, false, false, false], preview.Areas.Select(area => area.Tiny));
    }

    /// <summary>Many boundaries on top of each other must not keep the server busy: others wait for their turn.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(0.01)]
    public async Task Many_boundaries_on_top_of_each_other_are_read_quickly(double difference)
    {
        var (browser, _, _) = await FarmAsync();
        var rows = Enumerable.Range(0, 2_000).Select(i => new Row("Miller", $"{i}", new Square(0, 100 + (i * difference)))).ToArray();
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var preview = await ReadAsync(browser, TestShapefile.Create(rows));

        Assert.InRange(watch.Elapsed.TotalSeconds, 0, 20);
        Assert.Equal(2_000, preview.Areas.Length);
        Assert.Equal(0, preview.Areas[1].SameAs);
    }

    /// <summary>
    /// Groups of squares of the same size a little apart: none is the same as another, and all have to be compared. That ends at
    /// some point, so that others get their turn; what comes after it is read, but not compared any more.
    /// </summary>
    [Theory]
    [InlineData(1_000, true)]
    [InlineData(10_000, false)]
    public async Task Boundaries_are_not_compared_without_end(int count, bool isFound)
    {
        var (browser, _, _) = await FarmAsync();
        var rows = Enumerable.Range(0, count)
            .Select(i => new Square((i / 40 * 400) + (i % 40 * 2.1), 100))
            .Concat([new Square(-500, 100), new Square(-500, 100)])
            .Select(square => new Row("Miller", "1", square));

        var preview = await ReadAsync(browser, TestShapefile.Create([.. rows]));

        Assert.Equal(count + 2, preview.Areas.Length);
        Assert.Null(preview.Areas[1].SameAs);
        Assert.Equal(isFound ? count : null, preview.Areas[^1].SameAs);
    }

    /// <summary>The clock of the tests stands still, so both imports have the same time.</summary>
    [Fact]
    [Requirement("DEL-03")]
    public async Task The_fields_of_two_imports_at_the_same_time_can_be_deleted()
    {
        var (browser, _, _) = await FarmAsync();
        var other = TestShapefile.Create(new Row("Other", "1", new Square(5000, 100)));
        var ids = (await ImportAsync(browser, ThreeFields, (1, 1, "A"))).Concat(await ImportAsync(browser, other, (1, 1, "B"))).ToList();
        foreach (var id in ids)
        {
            (await browser.PostAsync($"~/fields/{id}/trash", null)).Dispose();
            var trashedAt = Assert.Single((await browser.GetJsonAsync<JsonElement>("~/trash")).EnumerateArray()).GetProperty("trashedAt").GetString()!;
            using var deleted = await browser.DeleteAsync($"~/fields/{id}?trashedAt={Uri.EscapeDataString(trashedAt)}");
            Assert.True(deleted.IsSuccessStatusCode, $"{deleted.StatusCode}");
        }
    }

    [Theory]
    [InlineData("multipart/form-data; boundary=x", "--x\r\nContent-Disposition: form-data; name=\"file\"; filename=\"a.zip\"\r\n\r\nPK")]
    [InlineData("multipart/form-data; boundary=x", "garbage")]
    [InlineData("multipart/form-data;;=", "garbage")]
    public async Task Forms_that_cannot_be_read_are_refused(string type, string body)
    {
        var (browser, _, _) = await FarmAsync();
        ByteArrayContent Content()
        {
            var content = new ByteArrayContent(Encoding.ASCII.GetBytes(body));
            content.Headers.TryAddWithoutValidation("Content-Type", type);
            return content;
        }

        await AssertProblemAsync("InvalidRequest", browser.PostAsync("~/import/read", Content()));
        browser.SendAntiforgeryToken = false;
        await AssertProblemAsync("Antiforgery", browser.PostAsync("~/import/read", Content()));
    }

    [Fact]
    [Requirement("DEL-03")]
    public async Task The_activity_of_an_import_stays_when_its_first_field_is_deleted()
    {
        var (browser, _, _) = await FarmAsync();
        var ids = await ImportAsync(browser, ThreeFields, (1, 1, "A"), (2, 1, "B"));

        async Task<JsonElement[]> DeleteAsync(Guid id)
        {
            (await browser.PostAsync($"~/fields/{id}/trash", null)).Dispose();
            var trashedAt = Assert.Single((await browser.GetJsonAsync<JsonElement>("~/trash")).EnumerateArray()).GetProperty("trashedAt").GetString()!;
            using var deleted = await browser.DeleteAsync($"~/fields/{id}?trashedAt={Uri.EscapeDataString(trashedAt)}");
            Assert.True(deleted.IsSuccessStatusCode, $"{deleted.StatusCode}");
            var activity = (await browser.GetJsonAsync<JsonElement>("~/dashboard")).GetProperty("activity");
            return [.. activity.EnumerateArray().Where(entry => entry.GetProperty("kind").GetString() == "Import")];
        }

        var entry = Assert.Single(await DeleteAsync(ids[0]));
        Assert.Equal((ids[1], "B", 2), (entry.GetProperty("fieldId").GetGuid(), entry.GetProperty("fieldName").GetString(), entry.GetProperty("fieldCount").GetInt32()));
        Assert.Empty(await DeleteAsync(ids[1]));
    }

    [Fact]
    [Requirement("IO-08")]
    public async Task Names_become_names_of_folders()
    {
        var (browser, _, _) = await FarmAsync();

        await ImportAsync(browser, ThreeFields, (1, 1, "  12/3:4 \"a\"?. "), (2, 1, "Südfeld Ñ"));

        Assert.Equal(["12-3-4 -a--", "Südfeld Ñ"], (await browser.GetJsonAsync<FieldDto[]>("~/fields")).Select(field => field.Name));
    }

    public static TheoryData<string> InvalidChoices() =>
    [
        "[]",
        "null",
        "[null]",
        "",
        "not json",
        """[{"row":4,"part":1,"name":"a"}]""",
        """[{"row":1,"part":2,"name":"a"}]""",
        """[{"row":1,"part":1,"name":"a"},{"row":1,"part":1,"name":"b"}]""",
        """[{"row":1,"part":1,"name":"a/b"},{"row":2,"part":1,"name":"A:B"}]""",
        """[{"row":1,"part":1,"name":"a"},{"row":2,"part":1,"name":" . "}]""",
        """[{"row":1,"part":1,"name":"a"},{"row":2,"part":1}]""",
        $$"""[{"row":1,"part":1,"name":"{{new string('a', 101)}}"}]""",
    ];

    [Theory]
    [MemberData(nameof(InvalidChoices))]
    public async Task Choices_that_do_not_fit_the_file_import_nothing(string choices)
    {
        var (browser, _, _) = await FarmAsync();

        await AssertProblemAsync("InvalidRequest", browser.PostAsync("~/import", Form(ThreeFields, choices)));

        Assert.Empty(await browser.GetJsonAsync<FieldDto[]>("~/fields"));
    }

    [Fact]
    [Requirement("IO-09")]
    public async Task Files_that_cannot_be_imported_are_refused_with_the_reason()
    {
        var (browser, _, _) = await FarmAsync();
        const string choices = """[{"row":1,"part":1,"name":"a"}]""";
        foreach (var (file, code) in new[]
        {
            (Encoding.UTF8.GetBytes("not a zip file"), "ImportNotReadable"),
            (Array.Empty<byte>(), "ImportNotReadable"),
            (Without(".prj"), "ImportPartMissing"),
            (new byte[FieldImport.MaximumFileSize + 1], "ImportTooLarge"),
        })
        {
            await AssertProblemAsync(code, browser.PostAsync("~/import/read", Form(file)));
            await AssertProblemAsync(code, browser.PostAsync("~/import", Form(file, choices)));
        }

        var missing = await AssertProblemAsync("ImportPartMissing", browser.PostAsync("~/import/read", Form(Without(".prj"))));
        Assert.Equal(".prj", missing.GetProperty("detail").GetString());
        Assert.Empty(await browser.GetJsonAsync<FieldDto[]>("~/fields"));
    }

    [Fact]
    public async Task Requests_without_a_file_or_form_are_refused()
    {
        var (browser, _, _) = await FarmAsync();
        foreach (var body in new object?[] { new { }, null })
        {
            using var response = await browser.PostAsync("~/import/read", body);
            Assert.InRange((int)response.StatusCode, 400, 499);
        }

        await AssertProblemAsync("InvalidRequest", browser.PostAsync("~/import/read", new MultipartFormDataContent { { new StringContent("a"), "other" } }));
        await AssertProblemAsync("InvalidRequest", browser.PostAsync("~/import", new MultipartFormDataContent { { new StringContent("[]"), "fields" } }));
    }

    [Fact]
    [Requirement("FRM-02")]
    public async Task Members_can_import_and_strangers_cannot()
    {
        var (_, user, _) = await FarmAsync();
        var member = await factory.AddUserAsync("Ben Miller");
        await factory.AddMemberAsync(user.FarmId, member.Id);
        using var memberBrowser = await factory.CreateLoggedInClientAsync(member);
        using var stranger = await factory.CreateLoggedInClientAsync(await factory.AddUserAsync());
        const string choices = """[{"row":1,"part":1,"name":"a"}]""";
        var path = $"/app/api/farms/{user.FarmId}/import";

        foreach (var (address, form) in new[] { ($"{path}/read", Form(ThreeFields)), (path, Form(ThreeFields, choices)) })
        {
            using var refused = await stranger.PostAsync(address, form);
            Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);
        }

        memberBrowser.SendAntiforgeryToken = false;
        await AssertProblemAsync("Antiforgery", memberBrowser.PostAsync(path, Form(ThreeFields, choices)));
        memberBrowser.SendAntiforgeryToken = true;
        using var imported = await memberBrowser.PostAsync(path, Form(ThreeFields, choices));
        Assert.Equal(HttpStatusCode.OK, imported.StatusCode);
    }

    private static byte[] Without(string ending)
    {
        using var file = new MemoryStream();
        file.Write(ThreeFields);
        using (var zip = new ZipArchive(file, ZipArchiveMode.Update, leaveOpen: true))
        {
            zip.Entries.Single(entry => entry.Name.EndsWith(ending, StringComparison.Ordinal)).Delete();
        }

        return file.ToArray();
    }

    internal static MultipartFormDataContent Form(byte[] file, string? choices = null)
    {
        var form = new MultipartFormDataContent { { new ByteArrayContent(file), "file", "fields_2026.zip" } };
        if (choices is not null)
        {
            form.Add(new StringContent(choices), "fields");
        }

        return form;
    }

    private static async Task<PreviewDto> ReadAsync(WebClient browser, byte[] file)
    {
        using var response = await browser.PostAsync("~/import/read", Form(file));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PreviewDto>(WebClient.Json, Cancellation))!;
    }

    private static async Task<Guid[]> ImportAsync(WebClient browser, byte[] file, params (int Row, int Part, string Name)[] choices)
    {
        var json = JsonSerializer.Serialize(choices.Select(choice => new { choice.Row, choice.Part, choice.Name }), WebClient.Json);
        using var response = await browser.PostAsync("~/import", Form(file, json));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ImportedDto>(WebClient.Json, Cancellation))!.FieldIds;
    }

    private static async Task<JsonElement> AssertProblemAsync(string code, Task<HttpResponseMessage> request)
    {
        using var response = await request;
        var body = await response.Content.ReadAsStringAsync(Cancellation);
        Assert.True(response.StatusCode == HttpStatusCode.BadRequest, $"{response.StatusCode}: {body}");
        var problem = JsonElement.Parse(body);
        Assert.Equal(code, problem.GetProperty("code").GetString());
        return problem;
    }

    private async Task<(WebClient Browser, TestDevice User, HttpClient Device)> FarmAsync()
    {
        var user = await factory.AddUserAsync();
        var device = await factory.AddDeviceAsync(user.Id, "Tractor");
        return (await factory.CreateLoggedInClientAsync(user), device, factory.CreateClient(device));
    }

    private sealed record FieldDto(Guid Id, string Name);

    private sealed record PointDto(double Latitude, double Longitude);

    private sealed record BoundaryDto(PointDto[] Outer);

    private sealed record AreaDto(
        int Row, int Part, int Parts, string[] Values, BoundaryDto Boundary, double Area, bool Tiny, int? SameAs, FieldDto? Existing);

    private sealed record PreviewDto(string Format, string[] Columns, AreaDto[] Areas, string? Datum);

    private sealed record ImportedDto(Guid[] FieldIds);

    private sealed record SourceDto(string FileName, string Format);

    private sealed record VersionDto(Guid Id, int Number, string Kind, SourceDto? ImportedFrom);

    private sealed record GroupDto(VersionDto[] Versions);

    private sealed record DetailDto(int OpenConflicts, GroupDto[] History);
}
