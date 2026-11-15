using AgFieldHub.Core.Comparison;
using AgFieldHub.Core.Domain;
using static AgFieldHub.Core.Tests.Geo;

namespace AgFieldHub.Core.Tests;

public sealed class ShapeComparisonTests
{
    [Fact]
    public void Points_are_equal_within_one_centimetre()
    {
        Assert.True(ShapeComparison.AreEqual(At(0, 0), At(0.009, 0)));
        Assert.False(ShapeComparison.AreEqual(At(0, 0), At(0.011, 0)));
        Assert.False(ShapeComparison.AreEqual(At(0, 0), At(0, -0.011)));
    }

    [Fact]
    public void Identical_boundaries_are_equal()
    {
        Assert.True(ShapeComparison.AreEqual(Boundary(Square(0, 0, 100)), Boundary(Square(0, 0, 100))));
    }

    [Fact]
    public void A_missing_closing_point_does_not_count_as_a_change()
    {
        var closed = Square(0, 0, 50);
        var open = closed.Take(closed.Count - 1).ToList();
        var closedTwice = closed.Append(closed[0]).ToList();

        Assert.True(ShapeComparison.AreEqual(Boundary(open), Boundary(closed)));
        Assert.True(ShapeComparison.AreEqual(Boundary(closedTwice), Boundary(open)));
    }

    [Fact]
    public void Inserted_and_removed_points_on_the_same_shape_do_not_count_as_changes()
    {
        // Only the four corners, against one point every metre: the shape is the same.
        var corners = new List<GeoPoint> { At(0, 0), At(100, 0), At(100, 100), At(0, 100), At(0, 0) };

        Assert.True(ShapeComparison.AreEqual(Boundary(corners), Boundary(Square(0, 0, 100))));
        Assert.True(ShapeComparison.AreEqual(Boundary(Square(0, 0, 100)), Boundary(corners)));
    }

    [Fact]
    public void Starting_point_and_direction_of_a_ring_do_not_matter()
    {
        var ring = Square(0, 0, 40);
        var open = ring.Take(ring.Count - 1).ToList();
        var rotated = open.Skip(17).Concat(open.Take(17)).ToList();
        var reversed = Enumerable.Reverse(open).ToList();

        Assert.True(ShapeComparison.AreEqual(Boundary(ring), Boundary(rotated)));
        Assert.True(ShapeComparison.AreEqual(Boundary(ring), Boundary(reversed)));
    }

    [Fact]
    public void Moving_one_point_by_more_than_one_centimetre_is_a_change()
    {
        var moved = Square(0, 0, 100);
        moved[150] = At(100.011, 50);

        Assert.False(ShapeComparison.AreEqual(Boundary(Square(0, 0, 100)), Boundary(moved)));
        Assert.False(ShapeComparison.AreEqual(Boundary(moved), Boundary(Square(0, 0, 100))));
    }

    [Fact]
    public void Moving_one_point_by_less_than_one_centimetre_is_not_a_change()
    {
        var moved = Square(0, 0, 100);
        moved[150] = At(100.009, 50);

        Assert.True(ShapeComparison.AreEqual(Boundary(Square(0, 0, 100)), Boundary(moved)));
    }

    [Fact]
    public void A_corner_cut_between_vertices_is_found()
    {
        // Every vertex of the cut square lies on the full square, but the cut edge runs up to 3.5 m inside it. Without
        // comparing the points between vertices (densification), the shapes would look equal from one side.
        var full = new List<GeoPoint> { At(0, 0), At(10, 0), At(10, 5), At(10, 10), At(5, 10), At(0, 10), At(0, 0) };
        var cut = new List<GeoPoint> { At(0, 0), At(10, 0), At(10, 5), At(5, 10), At(0, 10), At(0, 0) };

        Assert.False(ShapeComparison.AreEqual(Boundary(full), Boundary(cut)));
        Assert.False(ShapeComparison.AreEqual(Boundary(cut), Boundary(full)));
    }

    [Fact]
    public void Lines_with_the_same_vertices_but_different_edges_differ()
    {
        // Every vertex of each line lies on the other line. Only the points between vertices show the difference.
        var edges = new List<GeoPoint> { At(0, 0), At(10, 0), At(10, 10), At(0, 10) };
        var diagonals = new List<GeoPoint> { At(0, 0), At(10, 10), At(10, 0), At(0, 10) };

        Assert.False(ShapeComparison.AreLinesEqual(edges, diagonals));
        Assert.False(ShapeComparison.AreLinesEqual(diagonals, edges));
    }

    [Fact]
    public void A_long_straight_segment_against_a_line_with_a_bend_in_the_middle_is_a_change()
    {
        // Both ends match; only the middle differs, by 2 cm.
        var straight = new List<GeoPoint> { At(0, 0), At(1000, 0) };
        var bent = new List<GeoPoint> { At(0, 0), At(500, 0.02), At(1000, 0) };
        var almostStraight = new List<GeoPoint> { At(0, 0), At(500, 0.005), At(1000, 0) };

        Assert.False(ShapeComparison.AreLinesEqual(straight, bent));
        Assert.True(ShapeComparison.AreLinesEqual(straight, almostStraight));
    }

    [Fact]
    public void Holes_are_compared_regardless_of_their_order()
    {
        var first = new Boundary(Square(0, 0, 100), [Square(10, 10, 5), Square(50, 50, 5)]);
        var swapped = new Boundary(Square(0, 0, 100), [Square(50, 50, 5), Square(10, 10, 5)]);
        var oneHole = new Boundary(Square(0, 0, 100), [Square(10, 10, 5)]);

        Assert.True(ShapeComparison.AreEqual(first, swapped));
        Assert.False(ShapeComparison.AreEqual(first, oneHole));
        Assert.False(ShapeComparison.AreEqual(oneHole, first));
    }

    [Fact]
    public void A_missing_boundary_equals_only_a_missing_boundary()
    {
        Assert.True(ShapeComparison.AreEqual((Boundary?)null, null));
        Assert.False(ShapeComparison.AreEqual(null, Boundary(Square(0, 0, 10))));
        Assert.False(ShapeComparison.AreEqual(Boundary(Square(0, 0, 10)), null));
    }

    [Fact]
    public void A_reversed_AB_line_is_the_same_line()
    {
        Assert.True(ShapeComparison.AreLinesEqual([At(0, 0), At(200, 30)], [At(200, 30), At(0, 0)]));
        Assert.False(ShapeComparison.AreLinesEqual([At(0, 0), At(200, 30)], [At(0, 0), At(200, 31)]));
    }

    [Fact]
    public void A_large_boundary_is_compared_quickly()
    {
        // About 8000 points, against the same shape with only its corners: the comparison must stay well within the clients'
        // time limit, also on slow hardware (NFR-03). The first comparison includes one-time start-up costs, which a running
        // server pays only once; it is not measured. About 50 ms on a desktop PC; the limit leaves room for slow CI machines.
        var dense = Square(0, 0, 2000);
        var corners = new List<GeoPoint> { At(0, 0), At(2000, 0), At(2000, 2000), At(0, 2000), At(0, 0) };
        Assert.True(ShapeComparison.AreEqual(Boundary(dense), Boundary(corners)));

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        Assert.True(ShapeComparison.AreEqual(Boundary(dense), Boundary(corners)));
        Assert.True(stopwatch.ElapsedMilliseconds < 1000, $"The comparison took {stopwatch.ElapsedMilliseconds} ms.");
    }

    [Fact]
    public void A_deviation_just_above_one_centimetre_is_found_between_vertices()
    {
        // The middle of the bent line is 1.04 cm from the straight one; its vertices are not.
        var straight = new List<GeoPoint> { At(0, 0), At(10, 0) };
        var bent = new List<GeoPoint> { At(0, 0), At(5, 0.0104), At(10, 0) };

        Assert.False(ShapeComparison.AreLinesEqual(bent, straight));
        Assert.False(ShapeComparison.AreLinesEqual(straight, bent));
    }

    [Fact]
    public void Single_points_and_repeated_points_are_handled()
    {
        Assert.True(ShapeComparison.AreLinesEqual([At(3, 4)], [At(3, 4.005)]));
        Assert.False(ShapeComparison.AreLinesEqual([At(3, 4)], [At(3, 4.02)]));
        Assert.False(ShapeComparison.AreLinesEqual([At(3, 4)], [At(3, 4), At(10, 4)]));
        Assert.True(ShapeComparison.AreLinesEqual([At(0, 0), At(0, 0), At(5, 0), At(5, 0), At(10, 0)], [At(0, 0), At(10, 0)]));
    }

    [Fact]
    public void Empty_holes_equal_no_holes()
    {
        Assert.True(ShapeComparison.AreEqual(new Boundary(Square(0, 0, 10), [[]]), new Boundary(Square(0, 0, 10), [])));
    }

    [Fact]
    public void A_line_close_to_a_dense_zigzag_is_compared_in_bounded_time()
    {
        // A zigzag 9.9 mm on either side of a straight line, with a point every centimetre over 200 m. Every piece of the
        // straight line is near several short segments, which is the expensive case for the comparison.
        var zigzag = new List<GeoPoint>();
        for (var i = 0; i <= 20_000; i++)
        {
            zigzag.Add(At(i * 0.01, i % 2 == 0 ? 0.0099 : -0.0099));
        }

        var straight = new List<GeoPoint> { At(0, 0), At(200, 0) };
        ShapeComparison.AreLinesEqual(straight, zigzag);

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var equal = ShapeComparison.AreLinesEqual(straight, zigzag);
        Assert.True(stopwatch.ElapsedMilliseconds < 2000, $"The comparison took {stopwatch.ElapsedMilliseconds} ms.");
        Assert.True(equal);
    }

    private static Boundary Boundary(List<GeoPoint> outer) => new(outer, []);
}
