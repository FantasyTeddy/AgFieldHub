using AgFieldHub.Core.Comparison;
using AgFieldHub.Core.Domain;
using static AgFieldHub.Core.Tests.Geo;

namespace AgFieldHub.Core.Tests;

public sealed class ConstructedGeometryTests
{
    [Fact]
    public void A_boundary_that_crosses_itself_a_few_times_is_repaired()
    {
        // Two triangles of 2,500 square metres that meet in the middle; the plain formula would give zero.
        var bowTie = new Boundary([At(0, 0), At(100, 100), At(100, 0), At(0, 100)], []);

        Assert.Equal(5_000, FieldGeometry.Area(bowTie), tolerance: 20);
        Assert.True(FieldGeometry.Overlap(bowTie, new Boundary(Square(50, 0, 100), [])));
    }

    [Fact]
    public void The_same_field_recorded_twice_overlaps_although_the_boundaries_cross_often()
    {
        // The second recording swings a few centimetres around the first one, point by point.
        var second = Square(0, 0, 300).Select((point, index) =>
            new GeoPoint(point.Latitude + (index % 2 == 0 ? 3e-7 : -3e-7), point.Longitude + (index % 2 == 0 ? 3e-7 : -3e-7))).ToList();

        Assert.True(FieldGeometry.Overlap(new Boundary(Square(0, 0, 300), []), new Boundary(second, [])));
    }

    [Theory]
    [InlineData(1_000, 20)]
    [InlineData(20_000, 200)]
    [InlineData(200_000, 1_800)]
    public void Constructed_boundaries_take_little_work(int points, int megabytes)
    {
        // About twice what it takes. The repair of such a boundary took 19 seconds and 1,700 MB for 2,000 points.
        var tangle = Tangle(points, seed: 1);
        var other = Tangle(points, seed: 2);
        var comb = Comb(points, upright: false);
        var crossingComb = Comb(points, upright: true);

        Work.AssertAllocates(megabytes, () =>
        {
            Assert.True(FieldGeometry.Area(tangle) >= 0);
            Assert.False(FieldGeometry.Overlap(tangle, other));
            Assert.True(FieldGeometry.Area(comb) > 0);
            FieldGeometry.Overlap(comb, crossingComb);
        });
    }

    /// <summary>
    /// No segment crosses another, so the limit of crossings does not help. But each lies in the box around every other one,
    /// so all of them would be looked at together.
    /// </summary>
    [Fact]
    public void Long_slanted_segments_side_by_side_take_little_work()
    {
        var slanted = new Boundary([.. Comb(5_000, upright: false).Outer
            .Select(point => new GeoPoint(point.Latitude + (point.Longitude - At(0, 0).Longitude), point.Longitude))], []);

        Work.AssertAllocates(220, () => Assert.True(FieldGeometry.Area(slanted) > 0));
    }

    [Fact]
    public void Comparing_constructed_boundaries_takes_little_work()
    {
        // All points within a metre, so that each piece is near almost every segment of the other boundary.
        var (first, second) = (Tangle(10_000, seed: 1, size: 1), Tangle(10_000, seed: 2, size: 1));

        Work.AssertAllocates(60, () => ShapeComparison.AreEqual(first, second));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Comparing_many_guidance_lines_takes_little_work(bool sameName)
    {
        FieldState Lines(double east) => new("North", At(0, 0), null, [.. Enumerable.Range(0, 5_000)
            .Select(i => new GuidanceLine(sameName ? "AB" : $"AB {i}", GuidanceLineType.AB, [At(east, i), At(east + 100, i)]))]);
        var (known, sent, current) = (Lines(0), Lines(50), Lines(0));

        Work.AssertAllocates(sameName ? 25 : 80, () =>
            Assert.Equal(sameName ? 1 : 5_000, PartCombination.Compare([known], sent, current).TakenParts.Count));
    }

    private static Boundary Tangle(int points, int seed, double size = 200)
    {
        var random = new Random(seed);
        return new Boundary([.. Enumerable.Range(0, points).Select(_ => At(random.NextDouble() * size, random.NextDouble() * size))], []);
    }

    /// <summary>A valid boundary with many long teeth: two of them, turned against each other, cross at every tooth.</summary>
    private static Boundary Comb(int points, bool upright)
    {
        var ring = new List<GeoPoint>();
        for (var i = 0; i < points; i++)
        {
            var along = i * 200.0 / points;
            var across = i % 2 == 0 ? 0.0 : 200.0;
            ring.Add(upright ? At(along, across) : At(across, along));
        }

        ring.Add(upright ? At(200, -1) : At(-1, 200));
        ring.Add(upright ? At(0, -1) : At(-1, 0));
        return new Boundary(ring, []);
    }
}
