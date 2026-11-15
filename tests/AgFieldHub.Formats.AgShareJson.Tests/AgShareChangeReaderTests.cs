using System.Text;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Formats.AgShareJson.Tests;

public class AgShareChangeReaderTests
{
    private static readonly FieldState Previous = new(
        "Field",
        new GeoPoint(47, 8),
        new Boundary([new(47, 8), new(47, 8.1), new(47.1, 8), new(47, 8)], []),
        [
            new GuidanceLine("Line 1", GuidanceLineType.AB, [new(47, 8), new(47.1, 8)]),
            new GuidanceLine("Line 2", GuidanceLineType.AB, [new(47, 8.01), new(47.1, 8.01)]),
        ]);

    [Fact]
    public void A_boundary_replaces_the_boundary_and_keeps_everything_else()
    {
        var reading = new AgShareBoundaryReader().Read(Bytes("""
            { "Outer": [ { "Latitude": 47.0, "Longitude": 8.0 }, { "Latitude": 47.0, "Longitude": 8.2 }, { "Latitude": 47.2, "Longitude": 8.0 } ],
              "Holes": [ [ { "Latitude": 47.01, "Longitude": 8.01 }, { "Latitude": 47.01, "Longitude": 8.02 }, { "Latitude": 47.02, "Longitude": 8.01 } ] ] }
            """), Previous);

        Assert.Equal(new GeoPoint(47, 8.2), reading.State.Boundary!.Outer[1]);
        Assert.Single(reading.State.Boundary.Holes);
        Assert.Equal(Previous.Name, reading.State.Name);
        Assert.Same(Previous.GuidanceLines, reading.State.GuidanceLines);
        Assert.Null(reading.IsPublic);
    }

    [Fact]
    public void A_boundary_without_points_removes_the_boundary()
    {
        var reading = new AgShareBoundaryReader().Read(Bytes("""{ "outer": [], "holes": [] }"""), Previous);

        Assert.Null(reading.State.Boundary);
    }

    [Fact]
    public void A_guidance_line_replaces_the_line_of_the_same_name_in_its_place()
    {
        var reading = new AgShareGuidanceLineReader().Read(Bytes("""
            { "Name": "Line 1", "Type": "Curve", "Coords": [ { "Latitude": 47, "Longitude": 8 }, { "Latitude": 47.05, "Longitude": 8.001 }, { "Latitude": 47.1, "Longitude": 8 } ] }
            """), Previous);

        Assert.Equal(["Line 1", "Line 2"], reading.State.GuidanceLines.Select(line => line.Name));
        Assert.Equal(GuidanceLineType.Curve, reading.State.GuidanceLines[0].Type);
        Assert.Equal(3, reading.State.GuidanceLines[0].Points.Count);
    }

    [Fact]
    public void A_guidance_line_with_a_new_name_is_added()
    {
        var reading = new AgShareGuidanceLineReader().Read(Bytes("""
            { "name": "Line 3", "type": "AB", "coords": [ { "latitude": 47, "longitude": 8.02 }, { "latitude": 47.1, "longitude": 8.02 } ] }
            """), Previous);

        Assert.Equal(["Line 1", "Line 2", "Line 3"], reading.State.GuidanceLines.Select(line => line.Name));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("""{ "Outer": [ null ] }""")]
    public void Invalid_data_is_rejected(string json)
    {
        Assert.Throws<InvalidFieldDataException>(() => new AgShareBoundaryReader().Read(Bytes(json), Previous));
    }

    private static byte[] Bytes(string json) => Encoding.UTF8.GetBytes(json);
}
