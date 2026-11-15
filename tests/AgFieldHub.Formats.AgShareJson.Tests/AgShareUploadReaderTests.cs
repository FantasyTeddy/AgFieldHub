using System.Text;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Formats.AgShareJson.Tests;

public class AgShareUploadReaderTests
{
    private readonly AgShareUploadReader _reader = new();

    [Fact]
    public void Reads_a_complete_upload()
    {
        var reading = Read("""
            {
              "Name": "North field",
              "IsPublic": true,
              "Origin": { "Latitude": 47.1, "Longitude": 8.2 },
              "Boundary": {
                "Outer": [
                  { "Latitude": 47.0, "Longitude": 8.0 },
                  { "Latitude": 47.0, "Longitude": 8.1 },
                  { "Latitude": 47.1, "Longitude": 8.1 },
                  { "Latitude": 47.0, "Longitude": 8.0 }
                ],
                "Holes": [
                  [
                    { "Latitude": 47.01, "Longitude": 8.01 },
                    { "Latitude": 47.01, "Longitude": 8.02 },
                    { "Latitude": 47.02, "Longitude": 8.02 },
                    { "Latitude": 47.01, "Longitude": 8.01 }
                  ]
                ]
              },
              "AbLines": [
                { "Name": "Line 1", "Type": "AB", "Coords": [ { "Latitude": 47.0, "Longitude": 8.0 }, { "Latitude": 47.1, "Longitude": 8.0 } ] },
                { "Name": "Curve 1", "Type": "Curve", "Coords": [ { "Latitude": 47.0, "Longitude": 8.0 }, { "Latitude": 47.05, "Longitude": 8.01 }, { "Latitude": 47.1, "Longitude": 8.0 } ] }
              ]
            }
            """);

        Assert.True(reading.IsPublic);
        Assert.Equal("North field", reading.State.Name);
        Assert.Equal(new GeoPoint(47.1, 8.2), reading.State.Origin);
        Assert.NotNull(reading.State.Boundary);
        Assert.Equal(4, reading.State.Boundary.Outer.Count);
        Assert.Equal(new GeoPoint(47.0, 8.1), reading.State.Boundary.Outer[1]);
        Assert.Single(reading.State.Boundary.Holes);
        Assert.Collection(
            reading.State.GuidanceLines,
            line =>
            {
                Assert.Equal("Line 1", line.Name);
                Assert.Equal(GuidanceLineType.AB, line.Type);
                Assert.Equal(2, line.Points.Count);
            },
            line =>
            {
                Assert.Equal("Curve 1", line.Name);
                Assert.Equal(GuidanceLineType.Curve, line.Type);
                Assert.Equal(3, line.Points.Count);
            });
    }

    [Fact]
    public void Ignores_the_capitalisation_of_property_names()
    {
        var reading = Read("""
            { "name": "Field", "isPublic": false, "origin": { "latitude": 1.5, "LONGITUDE": 2.5 }, "abLines": [] }
            """);

        Assert.Equal("Field", reading.State.Name);
        Assert.Equal(new GeoPoint(1.5, 2.5), reading.State.Origin);
        Assert.False(reading.IsPublic);
    }

    [Fact]
    public void Accepts_missing_optional_parts()
    {
        var reading = Read("""{ "Origin": { "Latitude": 1, "Longitude": 2 } }""");

        Assert.Equal(string.Empty, reading.State.Name);
        Assert.Null(reading.State.Boundary);
        Assert.Empty(reading.State.GuidanceLines);
        Assert.Null(reading.IsPublic);
    }

    [Theory]
    [InlineData("ab", 2, GuidanceLineType.AB)]
    [InlineData("CURVE", 2, GuidanceLineType.Curve)]
    [InlineData("Unknown", 2, GuidanceLineType.AB)]
    [InlineData(null, 3, GuidanceLineType.Curve)]
    public void Classifies_guidance_lines(string? type, int pointCount, GuidanceLineType expected)
    {
        var coordinates = string.Join(", ", Enumerable.Range(0, pointCount).Select(i => $$"""{ "Latitude": {{i}}, "Longitude": 0 }"""));
        var typeJson = type is null ? "null" : $"\"{type}\"";

        var reading = Read($$"""
            { "Origin": { "Latitude": 0, "Longitude": 0 }, "AbLines": [ { "Name": "L", "Type": {{typeJson}}, "Coords": [ {{coordinates}} ] } ] }
            """);

        Assert.Equal(expected, Assert.Single(reading.State.GuidanceLines).Type);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("""{ "Name": "No origin" }""")]
    [InlineData("""{ "Origin": { "Latitude": 0, "Longitude": 0 }, "Boundary": { "Outer": [ null ] } }""")]
    public void Rejects_invalid_uploads(string json)
    {
        Assert.Throws<InvalidFieldDataException>(() => Read(json));
    }

    private FieldReading Read(string json) => _reader.Read(Encoding.UTF8.GetBytes(json), previous: null);
}
