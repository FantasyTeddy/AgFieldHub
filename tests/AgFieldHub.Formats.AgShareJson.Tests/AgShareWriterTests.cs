using System.Text.Json;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Formats.AgShareJson.Tests;

public class AgShareWriterTests
{
    private static readonly Guid FieldId = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");
    private static readonly DateTimeOffset CreatedAt = new(2026, 11, 15, 10, 30, 0, TimeSpan.Zero);

    private readonly AgShareWriter _writer = new();

    [Fact]
    public void Writes_a_field_with_the_outer_ring_first()
    {
        var outer = new[] { new GeoPoint(47.0, 8.0), new GeoPoint(47.0, 8.1), new GeoPoint(47.1, 8.1), new GeoPoint(47.0, 8.0) };
        var hole = new[] { new GeoPoint(47.01, 8.01), new GeoPoint(47.01, 8.02), new GeoPoint(47.02, 8.02), new GeoPoint(47.01, 8.01) };
        var state = new FieldState(
            "North field",
            new GeoPoint(47.1, 8.2),
            new Boundary(outer, [hole]),
            [
                new GuidanceLine("Line 1", GuidanceLineType.AB, [new GeoPoint(47.0, 8.0), new GeoPoint(47.1, 8.0)]),
                new GuidanceLine("Curve 1", GuidanceLineType.Curve, [new GeoPoint(47.0, 8.0), new GeoPoint(47.05, 8.01), new GeoPoint(47.1, 8.0)]),
            ]);

        using var json = Parse(_writer.WriteField(new FieldSnapshot(FieldId, true, CreatedAt, state)));
        var root = json.RootElement;

        Assert.Equal(FieldId, root.GetProperty("Id").GetGuid());
        Assert.Equal("North field", root.GetProperty("Name").GetString());
        Assert.True(root.GetProperty("IsPublic").GetBoolean());
        Assert.Equal(CreatedAt, root.GetProperty("CreatedAt").GetDateTimeOffset());
        Assert.Equal(47.1, root.GetProperty("Latitude").GetDouble());
        Assert.Equal(8.2, root.GetProperty("Longitude").GetDouble());

        var boundaries = root.GetProperty("Boundaries");
        Assert.Equal(2, boundaries.GetArrayLength());
        Assert.Equal(8.1, boundaries[0][1].GetProperty("Longitude").GetDouble());
        Assert.Equal(47.02, boundaries[1][2].GetProperty("Latitude").GetDouble());

        var lines = root.GetProperty("AbLines");
        Assert.Equal("AB", lines[0].GetProperty("Type").GetString());
        Assert.Equal("Curve", lines[1].GetProperty("Type").GetString());
        Assert.Equal(3, lines[1].GetProperty("Coords").GetArrayLength());
    }

    [Fact]
    public void Writes_a_field_without_boundary()
    {
        var state = new FieldState("Empty", new GeoPoint(1, 2), null, []);

        using var json = Parse(_writer.WriteField(new FieldSnapshot(FieldId, false, CreatedAt, state)));

        Assert.Equal(0, json.RootElement.GetProperty("Boundaries").GetArrayLength());
        Assert.Equal(0, json.RootElement.GetProperty("AbLines").GetArrayLength());
    }

    [Fact]
    public void Writes_a_field_list()
    {
        var fields = new[] { new FieldSummary(FieldId, "North field", new GeoPoint(47.1, 8.2), false, CreatedAt) };

        using var json = Parse(_writer.WriteFieldList(fields));
        var field = Assert.Single(json.RootElement.EnumerateArray());

        Assert.Equal(FieldId, field.GetProperty("Id").GetGuid());
        Assert.Equal("North field", field.GetProperty("Name").GetString());
        Assert.Equal(47.1, field.GetProperty("Latitude").GetDouble());
        Assert.Equal(8.2, field.GetProperty("Longitude").GetDouble());
        Assert.Equal(CreatedAt, field.GetProperty("CreatedAt").GetDateTimeOffset());
        Assert.False(field.GetProperty("IsPublic").GetBoolean());
    }

    [Fact]
    public void Writes_an_empty_field_list()
    {
        using var json = Parse(_writer.WriteFieldList([]));

        Assert.Equal(0, json.RootElement.GetArrayLength());
    }

    private static JsonDocument Parse(byte[] utf8Json) => JsonDocument.Parse(utf8Json);
}
