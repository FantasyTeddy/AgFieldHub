using AgFieldHub.Core.Comparison;
using AgFieldHub.Core.Domain;
using static AgFieldHub.Core.Tests.Geo;

namespace AgFieldHub.Core.Tests;

/// <summary>The rules of CON-02 (ADR-0031), applied to single parts, with the device's possible bases.</summary>
public sealed class PartCombinationTests
{
    private static readonly FieldState Old = State("Field", Square(0, 0, 100), Line("A", 0));
    private static readonly FieldState Newer = State("Field", Square(0, 0, 120), Line("A", 0));

    [Fact]
    public void An_upload_equal_to_the_current_version_changes_nothing()
    {
        var result = PartCombination.Compare([Old], Newer, Newer);

        AssertResult(result, taken: [], conflicts: [], notices: [], attention: []);
    }

    [Fact]
    public void A_value_every_possible_base_has_is_unchanged_by_the_device_and_the_current_value_stays()
    {
        // The device is behind: it has the old boundary and never read the newer one.
        var result = PartCombination.Compare([Old], Old, Newer);

        AssertResult(result, taken: [], conflicts: [], notices: [], attention: []);
        Assert.Same(Newer.Boundary, result.State.Boundary);
    }

    [Fact]
    public void A_value_only_some_possible_bases_have_keeps_the_current_value_with_an_attention_entry()
    {
        // The device read the newer boundary, but uploads the old one: it may have changed it back, or not stored the read.
        var newest = State("Field", Square(0, 0, 140), Line("A", 0));

        var result = PartCombination.Compare([Old, Newer], Old, newest);

        AssertResult(result, taken: [], conflicts: [], notices: [], attention: [FieldParts.Boundary]);
        Assert.Same(newest.Boundary, result.State.Boundary);
    }

    [Fact]
    public void A_new_value_is_taken_without_a_flag_if_every_possible_base_has_the_current_value()
    {
        var upload = Old with { Name = "Renamed" };

        var result = PartCombination.Compare([Old], upload, Old);

        AssertResult(result, taken: [FieldParts.Name], conflicts: [], notices: [], attention: []);
        Assert.Equal("Renamed", result.State.Name);
    }

    [Fact]
    public void A_new_value_is_taken_with_a_notice_if_only_some_possible_bases_have_the_current_value()
    {
        // The device read the newer boundary and may have changed it further.
        var upload = State("Field", Square(0, 0, 150), Line("A", 0));

        var result = PartCombination.Compare([Old, Newer], upload, Newer);

        AssertResult(result, taken: [FieldParts.Boundary], conflicts: [], notices: [FieldParts.Boundary], attention: []);
        Assert.Same(upload.Boundary, result.State.Boundary);
    }

    [Fact]
    public void A_new_value_is_a_conflict_if_no_possible_base_has_the_current_value()
    {
        var upload = State("Field", Square(0, 0, 150), Line("A", 0));

        var result = PartCombination.Compare([Old], upload, Newer);

        AssertResult(result, taken: [FieldParts.Boundary], conflicts: [FieldParts.Boundary], notices: [], attention: []);
        Assert.Same(upload.Boundary, result.State.Boundary);
    }

    [Fact]
    public void Deleting_a_part_another_device_changed_is_a_conflict()
    {
        var current = State("Field", Square(0, 0, 100), Line("A", 5));
        var upload = State("Field", Square(0, 0, 100));

        var result = PartCombination.Compare([Old], upload, current);

        AssertResult(result, taken: ["line:A"], conflicts: ["line:A"], notices: [], attention: []);
        Assert.Empty(result.State.GuidanceLines);
    }

    [Fact]
    public void Changes_of_different_parts_by_different_devices_are_combined()
    {
        var upload = Old with { Name = "Renamed" };
        var current = State("Field", Square(0, 0, 120), Line("A", 0), Line("B", 10));

        var result = PartCombination.Compare([Old], upload, current);

        AssertResult(result, taken: [FieldParts.Name], conflicts: [], notices: [], attention: []);
        Assert.Equal("Renamed", result.State.Name);
        Assert.Same(current.Boundary, result.State.Boundary);
        Assert.Equal(["A", "B"], result.State.GuidanceLines.Select(line => line.Name));
    }

    [Fact]
    public void Without_possible_bases_differing_parts_conflict_and_lines_of_both_are_kept()
    {
        var upload = State("Older name", Square(0, 0, 100), Line("A", 0), Line("Only upload", 30));
        var current = State("Field", Square(0, 0, 100), Line("A", 0), Line("Only server", 40));

        var result = PartCombination.Compare([], upload, current);

        Assert.Equal([FieldParts.Name], result.ConflictingParts);
        Assert.Equal(["A", "Only server", "Only upload"], result.State.GuidanceLines.Select(line => line.Name));
    }

    [Fact]
    public void A_change_only_request_sets_its_part_without_a_flag_if_every_possible_base_has_the_current_value()
    {
        var received = Old with { Boundary = new Boundary(Square(0, 0, 150), []) };

        var result = PartCombination.CompareChange([Old], received, Old, [FieldParts.Boundary]);

        AssertResult(result, taken: [FieldParts.Boundary], conflicts: [], notices: [], attention: []);
    }

    [Fact]
    public void A_change_only_request_is_a_conflict_if_another_device_changed_the_part()
    {
        var received = Newer with { Boundary = new Boundary(Square(0, 0, 150), []) };

        var result = PartCombination.CompareChange([Old], received, Newer, [FieldParts.Boundary]);

        AssertResult(result, taken: [FieldParts.Boundary], conflicts: [FieldParts.Boundary], notices: [], attention: []);
    }

    [Fact]
    public void A_change_only_request_does_not_affect_the_parts_it_does_not_change()
    {
        // The current boundary differs from the device's possible base, but the request only changes the name.
        var received = Newer with { Name = "Renamed" };

        var result = PartCombination.CompareChange([Old], received, Newer, [FieldParts.Name]);

        AssertResult(result, taken: [FieldParts.Name], conflicts: [], notices: [], attention: []);
        Assert.Same(Newer.Boundary, result.State.Boundary);
    }

    [Fact]
    public void Composing_from_the_recorded_parts_gives_the_combined_state()
    {
        var upload = Old with { Name = "Renamed" };
        var current = State("Field", Square(0, 0, 120), Line("A", 0), Line("C", 20));

        var result = PartCombination.Compare([Old], upload, current);
        var rebuilt = PartCombination.Compose(current, upload, result.TakenParts);

        Assert.True(FieldStateComparison.AreIdentical(result.State, rebuilt));
    }

    [Fact]
    public void Lines_with_the_same_name_form_one_part()
    {
        var twice = State("Field", Square(0, 0, 100), Line("A", 0), Line("B", 5), Line("A", 10));
        var changedSecond = State("Field", Square(0, 0, 100), Line("A", 0), Line("B", 5), Line("A", 11));

        var result = PartCombination.Compare([twice], changedSecond, twice);

        Assert.Equal(["line:A"], result.TakenParts);
        Assert.Equal([0.0, 11, 5], result.State.GuidanceLines.Select(line => Math.Round(North(line))));
    }

    [Fact]
    public void Names_that_look_like_numbered_duplicates_are_ordinary_names()
    {
        var state = State("Field", Square(0, 0, 100), Line("A", 0), Line("A", 5), Line("A#2", 10));
        var upload = State("Field", Square(0, 0, 100), Line("A", 0), Line("A", 5), Line("A#2", 12));

        var result = PartCombination.Compare([state], upload, state);

        Assert.Equal(["line:A#2"], result.TakenParts);
    }

    private static void AssertResult(
        ComparisonResult result, string[] taken, string[] conflicts, string[] notices, string[] attention)
    {
        Assert.Equal(taken, result.TakenParts);
        Assert.Equal(conflicts, result.ConflictingParts);
        Assert.Equal(notices, result.NoticeParts);
        Assert.Equal(attention, result.AttentionParts);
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
