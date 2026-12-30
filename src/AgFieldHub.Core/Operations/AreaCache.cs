using System.Collections.Concurrent;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Core.Operations;

/// <summary>
/// The areas of each farm's fields, kept in memory for the list of the fields (UI-04). Calculating an area first looks for
/// crossings of the boundary, which takes seconds for hundreds of fields on a Raspberry Pi and slows down the devices meanwhile
/// (NFR-03). A version never changes, so its area is calculated once. Registered once per application.
/// </summary>
public sealed class AreaCache
{
    private readonly ConcurrentDictionary<Guid, Dictionary<Guid, Entry>> _farms = new();

    /// <summary>The area of each field in m², or 0 without a boundary.</summary>
    /// <param name="farmId">The farm.</param>
    /// <param name="fields">All fields of the farm outside the trash. The areas of others are forgotten.</param>
    public IReadOnlyDictionary<Guid, double> Get(Guid farmId, IReadOnlyList<FieldOverview> fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        var known = _farms.GetValueOrDefault(farmId);
        var areas = fields.ToDictionary(
            overview => overview.Field.Id,
            overview => known is not null && known.TryGetValue(overview.Field.Id, out var entry)
                && entry.VersionId == overview.Field.CurrentVersionId
                    ? entry
                    : new Entry(overview.Field.CurrentVersionId, FieldViews.AreaOf(overview.State)));
        _farms[farmId] = areas;
        return areas.ToDictionary(pair => pair.Key, pair => pair.Value.Area);
    }

    private readonly record struct Entry(Guid VersionId, double Area);
}
