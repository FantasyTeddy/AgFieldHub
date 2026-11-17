using AgFieldHub.Core.Comparison;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using AgFieldHub.Testing;

namespace AgFieldHub.Core.Tests;

public class FieldGeometryTests
{
    [Fact]
    public void The_area_is_measured_in_square_metres_without_holes()
    {
        var boundary = new Boundary(Geo.Square(0, 0, 100), [Geo.Square(10, 10, 20)]);

        Assert.InRange(FieldGeometry.Area(boundary), 9_600 - 50, 9_600 + 50);
    }

    [Theory]
    [Requirement("VER-07")]
    [InlineData(0, true)] // the same boundary
    [InlineData(50, true)] // half of it covers the other
    [InlineData(94, true)] // 6 % covers the other
    [InlineData(96, false)] // 4 %: edges recorded a little apart
    [InlineData(100, false)] // neighbours sharing an edge
    [InlineData(300, false)] // far apart
    public void Boundaries_overlap_if_more_than_5_percent_of_the_smaller_one_is_shared(double east, bool overlap)
    {
        var first = new Boundary(Geo.Square(0, 0, 100), []);
        var second = new Boundary(Geo.Square(east, 0, 100), []);

        Assert.Equal(overlap, FieldGeometry.Overlap(first, second));
    }

    [Fact]
    public void Malformed_boundaries_neither_fail_nor_overlap_by_accident()
    {
        // A boundary that crosses itself, one with all points on a line, and one with too few points.
        var bowtie = new Boundary([Geo.At(0, 0), Geo.At(100, 100), Geo.At(100, 0), Geo.At(0, 100), Geo.At(0, 0)], []);
        var line = new Boundary([Geo.At(0, 0), Geo.At(50, 0), Geo.At(100, 0), Geo.At(0, 0)], []);
        var tooShort = new Boundary([Geo.At(0, 0), Geo.At(10, 10)], []);
        var square = new Boundary(Geo.Square(0, 0, 100), []);

        foreach (var boundary in new[] { bowtie, line, tooShort })
        {
            _ = FieldGeometry.Area(boundary);
            _ = FieldGeometry.Overlap(boundary, square);
            _ = FieldGeometry.Overlap(square, boundary);
        }

        Assert.False(FieldGeometry.Overlap(line, square));
        Assert.False(FieldGeometry.Overlap(tooShort, square));
    }

    [Fact]
    [Requirement("VER-07")]
    public void A_small_field_inside_a_large_one_overlaps()
    {
        var large = new Boundary(Geo.Square(0, 0, 100), []);
        var small = new Boundary(Geo.Square(40, 40, 10), []);

        Assert.True(FieldGeometry.Overlap(large, small));
    }
}

public class FieldDifferencesTests
{
    private static readonly FieldState State = new(
        "North",
        Geo.At(0, 0),
        new Boundary(Geo.Square(0, 0, 50), []),
        [new GuidanceLine("AB 1", GuidanceLineType.AB, [Geo.At(0, 10), Geo.At(50, 10)])]);

    [Fact]
    [Requirement("UI-05")]
    public void Differences_within_the_tolerance_are_no_change()
    {
        var moved = State with { Boundary = new Boundary([.. State.Boundary!.Outer.Select(point => point with { Latitude = point.Latitude + 5e-8 })], []) };

        Assert.Empty(FieldDifferences.Compare(State, moved));
    }

    [Fact]
    [Requirement("UI-05")]
    public void Added_removed_and_changed_parts_are_reported()
    {
        var changed = State with
        {
            Name = "North field",
            Boundary = null,
            GuidanceLines = [new GuidanceLine("AB 2", GuidanceLineType.AB, [Geo.At(0, 20), Geo.At(50, 20)])],
        };

        Assert.Equal(
            new[]
            {
                new PartDifference(FieldParts.Name, DifferenceKind.Changed),
                new PartDifference(FieldParts.Boundary, DifferenceKind.Removed),
                new PartDifference(FieldParts.GuidanceLine("AB 1"), DifferenceKind.Removed),
                new PartDifference(FieldParts.GuidanceLine("AB 2"), DifferenceKind.Added),
            }.OrderBy(difference => difference.Part),
            FieldDifferences.Compare(State, changed).OrderBy(difference => difference.Part));
    }

    /// <summary>The faster comparison gives the same result as the general part rules, also for names shared by lines.</summary>
    [Fact]
    public void The_differences_are_those_of_the_part_rules()
    {
        static GuidanceLine Line(string name, double north) => new(name, GuidanceLineType.AB, [Geo.At(0, north), Geo.At(50, north)]);
        var states = new[]
        {
            State,
            State with { Boundary = null },
            State with { Name = "South", Origin = Geo.At(5, 5) },
            State with { GuidanceLines = [] },
            State with { GuidanceLines = [Line("AB 1", 10), Line("AB 1", 20)] },
            State with { GuidanceLines = [Line("AB 1", 20), Line("AB 1", 10)] },
            State with { GuidanceLines = [Line("AB 1", 10), Line("AB 2", 30), Line("AB 2", 40)] },
            State with { Boundary = new Boundary(Geo.Square(0, 0, 60), [Geo.Square(10, 10, 5)]) },
        };

        foreach (var from in states)
        {
            foreach (var to in states)
            {
                var expected = FieldParts.All(from).Concat(FieldParts.All(to)).Distinct(StringComparer.Ordinal)
                    .Select(part => (part, inFrom: PartCombination.Has(from, part), inTo: PartCombination.Has(to, part)))
                    .Select(p => p.inFrom && !p.inTo ? new PartDifference(p.part, DifferenceKind.Removed)
                        : !p.inFrom && p.inTo ? new PartDifference(p.part, DifferenceKind.Added)
                        : !PartCombination.AreEqual(p.part, from, to) ? new PartDifference(p.part, DifferenceKind.Changed)
                        : null)
                    .OfType<PartDifference>()
                    .OrderBy(d => d.Part, StringComparer.Ordinal);

                Assert.Equal(expected, FieldDifferences.Compare(from, to).OrderBy(d => d.Part, StringComparer.Ordinal));
            }
        }
    }

    [Fact]
    public void The_first_version_adds_every_part_it_has()
    {
        var parts = FieldDifferences.Added(State with { Boundary = null });

        Assert.All(parts, part => Assert.Equal(DifferenceKind.Added, part.Kind));
        Assert.Equal(
            new[] { FieldParts.Name, FieldParts.Origin, FieldParts.GuidanceLine("AB 1") }.Order(),
            parts.Select(part => part.Part).Order());
    }
}

public class VersionHistoryTests
{
    private static readonly Guid TractorA = Guid.NewGuid();
    private static readonly Guid TractorB = Guid.NewGuid();
    private static readonly DateTimeOffset Start = new(2026, 11, 17, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    [Requirement("UI-05")]
    public void Consecutive_versions_of_a_device_within_two_minutes_form_one_upload()
    {
        var versions = new[]
        {
            Version(1, TractorA, TimeSpan.Zero),
            Version(2, TractorA, TimeSpan.FromSeconds(3)),
            Version(3, TractorA, TimeSpan.FromSeconds(3) + VersionHistory.UploadWindow), // exactly at the limit
            Version(4, TractorA, TimeSpan.FromMinutes(30)), // a later upload
            Version(5, TractorB, TimeSpan.FromMinutes(30) + TimeSpan.FromSeconds(1)), // another device
            Version(6, TractorA, TimeSpan.FromMinutes(30) + TimeSpan.FromSeconds(2)), // not consecutive any more
        };

        var groups = VersionHistory.Group(versions);

        // Newest first; within a group, newest first too.
        Assert.Equal(
            "6 | 5 | 4 | 3,2,1",
            string.Join(" | ", groups.Select(group => string.Join(",", group.Versions.Select(version => version.Number)))));
    }

    [Fact]
    [Requirement("UI-05")]
    public void An_upload_group_lasts_at_most_ten_minutes()
    {
        // A device that uploads every minute for half an hour.
        var versions = Enumerable.Range(0, 30).Select(i => Version(i + 1, TractorA, TimeSpan.FromMinutes(i))).ToArray();

        var groups = VersionHistory.Group(versions);

        Assert.All(groups, group => Assert.InRange(
            group.Versions[0].CreatedAt - group.Versions[^1].CreatedAt, TimeSpan.Zero, VersionHistory.MaximumUploadLength));
        Assert.Equal(3, groups.Count);
    }

    private static FieldVersion Version(int number, Guid device, TimeSpan after) => new()
    {
        Id = Guid.NewGuid(),
        FieldId = Guid.Empty,
        Number = number,
        CreatedAt = Start + after,
        DeviceId = device,
        Connector = "agshare",
        Kind = VersionKind.Upload,
        State = FieldState.Empty,
    };
}
