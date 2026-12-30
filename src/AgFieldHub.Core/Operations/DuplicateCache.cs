using System.Collections.Concurrent;
using System.Security.Cryptography;
using AgFieldHub.Core.Comparison;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Core.Operations;

/// <summary>
/// The possible duplicates of each farm's fields (VER-07), kept in memory. Comparing all boundaries is costly, and the
/// dashboard is asked for them every few seconds (NFR-03), so they are computed again only when the farm's fields change: the
/// cache is keyed on the ids of the fields outside the trash and their current versions. Registered once per application.
/// </summary>
public sealed class DuplicateCache
{
    private readonly ConcurrentDictionary<Guid, Entry> _entries = new();

    /// <summary>
    /// The possible duplicates: for each field, the fields it may be the same as, and the fingerprint of each field for
    /// dismissed pairs.
    /// </summary>
    /// <param name="farmId">The farm.</param>
    /// <param name="stamps">The farm's fields outside the trash with their current versions, which identify the state.</param>
    /// <param name="fields">Loads the fields with their states, if they have to be compared again.</param>
    public async Task<PossibleDuplicates> GetAsync(
        Guid farmId, IReadOnlyCollection<FieldStamp> stamps, Func<Task<IReadOnlyList<FieldOverview>>> fields)
    {
        var key = Key(stamps);
        if (_entries.TryGetValue(farmId, out var cached) && cached.Key == key)
        {
            return cached.Duplicates;
        }

        var duplicates = Compute(await fields());
        _entries[farmId] = new Entry(key, duplicates);
        return duplicates;
    }

    /// <summary>Compares every pair of fields: same name, or boundaries that overlap by more than a small share.</summary>
    public static PossibleDuplicates Compute(IReadOnlyList<FieldOverview> fields)
    {
        var pairs = new List<(Guid First, Guid Second)>();
        var extents = fields.ToDictionary(overview => overview.Field.Id, overview => Extent.Of(overview.State.Boundary));
        for (var i = 0; i < fields.Count; i++)
        {
            for (var j = i + 1; j < fields.Count; j++)
            {
                var (a, b) = (fields[i], fields[j]);
                var sameName = string.Equals(a.State.Name.Trim(), b.State.Name.Trim(), StringComparison.OrdinalIgnoreCase);
                var overlap = !sameName
                    && extents[a.Field.Id] is { } extentA
                    && extents[b.Field.Id] is { } extentB
                    && extentA.Intersects(extentB)
                    && FieldGeometry.Overlap(a.State.Boundary!, b.State.Boundary!);
                if (sameName || overlap)
                {
                    pairs.Add(a.Field.Id.CompareTo(b.Field.Id) < 0 ? (a.Field.Id, b.Field.Id) : (b.Field.Id, a.Field.Id));
                }
            }
        }

        return new PossibleDuplicates(
            pairs,
            fields.ToDictionary(overview => overview.Field.Id, overview => DuplicateFingerprint.Of(overview.State)));
    }

    private static string Key(IReadOnlyCollection<FieldStamp> stamps)
    {
        var bytes = stamps
            .OrderBy(stamp => stamp.FieldId)
            .SelectMany(stamp => stamp.FieldId.ToByteArray().Concat(stamp.CurrentVersionId.ToByteArray()))
            .ToArray();
        return Convert.ToHexString(SHA256.HashData(bytes));
    }

    private sealed record Entry(string Key, PossibleDuplicates Duplicates);

    /// <summary>The bounding box of a boundary, to skip the exact overlap for fields far apart.</summary>
    private sealed record Extent(double MinLatitude, double MaxLatitude, double MinLongitude, double MaxLongitude)
    {
        public static Extent? Of(Boundary? boundary) =>
            boundary is null || boundary.Outer.Count == 0
                ? null
                : new Extent(
                    boundary.Outer.Min(point => point.Latitude),
                    boundary.Outer.Max(point => point.Latitude),
                    boundary.Outer.Min(point => point.Longitude),
                    boundary.Outer.Max(point => point.Longitude));

        public bool Intersects(Extent other) =>
            MinLatitude <= other.MaxLatitude && other.MinLatitude <= MaxLatitude
            && MinLongitude <= other.MaxLongitude && other.MinLongitude <= MaxLongitude;
    }
}

/// <summary>Pairs of possible duplicates (first id smaller), and the fingerprint of each field.</summary>
public sealed record PossibleDuplicates(IReadOnlyList<(Guid First, Guid Second)> Pairs, IReadOnlyDictionary<Guid, string> Fingerprints)
{
    /// <summary>The pairs the user has not marked as different fields, or whose fields changed since.</summary>
    public IReadOnlyList<(Guid First, Guid Second)> Without(IReadOnlyList<DismissedDuplicate> dismissed)
    {
        var set = dismissed.ToDictionary(row => (row.FieldId, row.OtherFieldId));
        return [.. Pairs.Where(pair => !(set.TryGetValue(pair, out var row)
            && Fingerprints.GetValueOrDefault(pair.First) == row.FieldFingerprint
            && Fingerprints.GetValueOrDefault(pair.Second) == row.OtherFingerprint))];
    }
}
