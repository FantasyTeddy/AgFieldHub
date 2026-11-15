using AgFieldHub.Core.Comparison;
using AgFieldHub.Core.Domain;
using static AgFieldHub.Core.Tests.Geo;

namespace AgFieldHub.Core.Tests;

/// <summary>The rules of CON-02, applied to single parts.</summary>
public sealed class PartCombinationTests
{
    private static readonly FieldState Base = State("Field", Square(0, 0, 100), Line("A", 0), Line("B", 10));

    [Fact]
    public void Unchanged_by_both_is_unchanged()
    {
        var result = PartCombination.Combine(Base, Base, Base);

        Assert.False(result.HasChanges);
        Assert.Empty(result.KeptParts);
        Assert.Empty(result.ConflictingParts);
    }

    [Fact]
    public void Changed_only_by_the_uploading_device_takes_the_uploaded_value()
    {
        var upload = Base with { Name = "Renamed" };

        var result = PartCombination.Combine(Base, upload, Base);

        Assert.True(result.HasChanges);
        Assert.Equal("Renamed", result.State.Name);
        Assert.Empty(result.ConflictingParts);
    }

    [Fact]
    public void Changed_only_by_another_device_keeps_the_current_value()
    {
        var current = Base with { Boundary = new Boundary(Square(0, 0, 120), []) };

        var result = PartCombination.Combine(Base, Base, current);

        Assert.False(result.HasChanges);
        Assert.Equal([FieldParts.Boundary], result.KeptParts);
        Assert.Same(current.Boundary, result.State.Boundary);
    }

    [Fact]
    public void Changed_identically_by_both_is_unchanged()
    {
        var changed = Base with { Boundary = new Boundary(Square(0, 0, 120), []) };

        var result = PartCombination.Combine(Base, changed, changed);

        Assert.False(result.HasChanges);
        Assert.Empty(result.ConflictingParts);
    }

    [Fact]
    public void Changed_differently_by_both_is_a_conflict_and_the_upload_wins()
    {
        var upload = Base with { Name = "Upload name" };
        var current = Base with { Name = "Other name" };

        var result = PartCombination.Combine(Base, upload, current);

        Assert.True(result.HasChanges);
        Assert.Equal([FieldParts.Name], result.ConflictingParts);
        Assert.Equal("Upload name", result.State.Name);
    }

    [Fact]
    public void Deleting_a_part_that_another_device_changed_is_a_conflict()
    {
        var upload = State("Field", Square(0, 0, 100), Line("B", 10));
        var current = State("Field", Square(0, 0, 100), Line("A", 5), Line("B", 10));

        var result = PartCombination.Combine(Base, upload, current);

        Assert.True(result.HasChanges);
        Assert.Equal(["line:A"], result.ConflictingParts);
        Assert.Equal(["B"], result.State.GuidanceLines.Select(line => line.Name));
    }

    [Fact]
    public void Changing_a_part_that_another_device_deleted_is_a_conflict()
    {
        var upload = State("Field", Square(0, 0, 100), Line("A", 5), Line("B", 10));
        var current = State("Field", Square(0, 0, 100), Line("B", 10));

        var result = PartCombination.Combine(Base, upload, current);

        Assert.Equal(["line:A"], result.ConflictingParts);
        Assert.Equal(["B", "A"], result.State.GuidanceLines.Select(line => line.Name));
    }

    [Fact]
    public void A_part_deleted_by_another_device_stays_deleted_if_the_upload_did_not_change_it()
    {
        var current = State("Field", Square(0, 0, 100), Line("B", 10));

        var result = PartCombination.Combine(Base, Base, current);

        Assert.False(result.HasChanges);
        Assert.Equal(["line:A"], result.KeptParts);
        Assert.Equal(["B"], result.State.GuidanceLines.Select(line => line.Name));
    }

    [Fact]
    public void Changes_of_different_parts_by_different_devices_are_combined()
    {
        var upload = Base with { Name = "Renamed" };
        var current = State("Field", Square(0, 0, 120), Line("A", 0), Line("B", 10), Line("C", 20));

        var result = PartCombination.Combine(Base, upload, current);

        Assert.True(result.HasChanges);
        Assert.Empty(result.ConflictingParts);
        Assert.Equal("Renamed", result.State.Name);
        Assert.Same(current.Boundary, result.State.Boundary);
        Assert.Equal(["A", "B", "C"], result.State.GuidanceLines.Select(line => line.Name));
        Assert.Equal([FieldParts.Name], result.TakenParts);
        Assert.Equal([FieldParts.Boundary, "line:C"], result.KeptParts);
    }

    [Fact]
    public void Without_a_base_differing_parts_conflict_and_lines_of_both_are_kept()
    {
        var upload = State("Older name", Square(0, 0, 100), Line("A", 0), Line("Only upload", 30));
        var current = State("Field", Square(0, 0, 100), Line("A", 0), Line("Only server", 40));

        var result = PartCombination.Combine(null, upload, current);

        Assert.Equal([FieldParts.Name], result.ConflictingParts);
        Assert.Equal("Older name", result.State.Name);
        Assert.Equal(["A", "Only server", "Only upload"], result.State.GuidanceLines.Select(line => line.Name));
    }

    [Fact]
    public void Without_a_base_an_identical_upload_changes_nothing()
    {
        var result = PartCombination.Combine(null, Base, Base);

        Assert.False(result.HasChanges);
        Assert.Empty(result.ConflictingParts);
    }

    [Fact]
    public void Composing_from_the_recorded_parts_gives_the_combined_state()
    {
        var upload = Base with { Name = "Renamed" };
        var current = State("Field", Square(0, 0, 120), Line("A", 0), Line("C", 20));

        var result = PartCombination.Combine(Base, upload, current);
        var rebuilt = PartCombination.Compose(current, upload, result.TakenParts);

        Assert.True(FieldStateComparison.AreIdentical(result.State, rebuilt));
    }

    [Fact]
    public void Parts_unchanged_within_the_tolerance_keep_the_current_geometry()
    {
        var current = State("Field", Square(0, 0, 100), Line("A", 0));
        var upload = State("Renamed", Square(0, 0, 100), new GuidanceLine("A", GuidanceLineType.AB, [At(0, 0.005), At(100, 0.005)]));

        var result = PartCombination.Combine(current, upload, current);

        Assert.Equal([FieldParts.Name], result.TakenParts);
        Assert.Same(current.GuidanceLines[0], result.State.GuidanceLines[0]);
    }

    [Fact]
    public void Lines_with_the_same_name_form_one_part()
    {
        var twice = State("Field", Square(0, 0, 100), Line("A", 0), Line("B", 5), Line("A", 10));
        var changedSecond = State("Field", Square(0, 0, 100), Line("A", 0), Line("B", 5), Line("A", 11));

        var result = PartCombination.Combine(twice, changedSecond, twice);

        Assert.Equal(["line:A"], result.TakenParts);
        Assert.Equal([0.0, 11, 5], result.State.GuidanceLines.Select(line => Math.Round(North(line))));
    }

    [Fact]
    public void Deleting_lines_of_a_name_after_another_device_added_one_of_that_name_is_a_conflict()
    {
        var baseState = State("Field", Square(0, 0, 100), Line("A", 0));
        var current = State("Field", Square(0, 0, 100), Line("A", 0), Line("A", 10));
        var upload = State("Field", Square(0, 0, 100));

        var result = PartCombination.Combine(baseState, upload, current);

        Assert.Equal(["line:A"], result.ConflictingParts);
    }

    [Fact]
    public void Names_that_look_like_numbered_duplicates_are_ordinary_names()
    {
        var state = State("Field", Square(0, 0, 100), Line("A", 0), Line("A", 5), Line("A#2", 10));
        var upload = State("Field", Square(0, 0, 100), Line("A", 0), Line("A", 5), Line("A#2", 12));

        var result = PartCombination.Combine(state, upload, state);

        Assert.Equal(["line:A#2"], result.TakenParts);
    }

    /// <summary>How far north of the reference a line starts, in metres.</summary>
    private static double North(GuidanceLine line) =>
        (line.Points[0].Latitude - At(0, 0).Latitude) * Math.PI / 180 * 6_371_008.8;

    private static FieldState State(string name, List<GeoPoint> outer, params GuidanceLine[] lines) =>
        new(name, At(0, 0), new Boundary(outer, []), lines);

    /// <summary>An east-west AB line, <paramref name="north"/> metres north of the reference.</summary>
    private static GuidanceLine Line(string name, double north) =>
        new(name, GuidanceLineType.AB, [At(0, north), At(100, north)]);
}
