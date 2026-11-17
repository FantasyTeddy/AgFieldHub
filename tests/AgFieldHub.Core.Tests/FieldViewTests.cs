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
