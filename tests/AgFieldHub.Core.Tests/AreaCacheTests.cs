using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Core.Tests;

/// <summary>The areas in the list of the fields are calculated once per version (NFR-03, UI-04).</summary>
public sealed class AreaCacheTests
{
    private readonly Guid _farm = Guid.NewGuid();
    private readonly AreaCache _cache = new();

    [Fact]
    public void An_area_is_calculated_once_per_version()
    {
        var field = Guid.NewGuid();
        var version = Guid.NewGuid();
        var first = _cache.Get(_farm, [Overview(field, version, side: 0.001)])[field];

        // The other boundary tells whether it was calculated again; a real version never changes.
        Assert.Equal(first, _cache.Get(_farm, [Overview(field, version, side: 0.002)])[field]);
        Assert.Equal(4, _cache.Get(_farm, [Overview(field, Guid.NewGuid(), side: 0.002)])[field] / first, 0.01);
    }

    [Fact]
    public void Fields_and_farms_do_not_share_areas()
    {
        var (small, large, version) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var areas = _cache.Get(_farm, [Overview(small, version, side: 0.001), Overview(large, version, side: 0.002), Overview(Guid.Empty, version, side: null)]);

        Assert.Equal(4, areas[large] / areas[small], 0.01);
        Assert.Equal(0, areas[Guid.Empty]);
        Assert.Equal(areas[large], _cache.Get(Guid.NewGuid(), [Overview(small, version, side: 0.002)])[small]);
    }

    private FieldOverview Overview(Guid field, Guid version, double? side)
    {
        var origin = new GeoPoint(47, 8);
        var boundary = side is { } length
            ? new Boundary([origin, new(47, 8 + length), new(47 + length, 8 + length), new(47 + length, 8)], [])
            : null;
        return new FieldOverview(
            new Field
            {
                Id = field,
                FarmId = _farm,
                ExternalId = field,
                CreatedAt = DateTimeOffset.UnixEpoch,
                CurrentVersionId = version,
                Name = "Mill Field",
                Origin = origin,
            },
            new FieldState("Mill Field", origin, boundary, []),
            DateTimeOffset.UnixEpoch,
            OpenConflicts: 0);
    }
}
