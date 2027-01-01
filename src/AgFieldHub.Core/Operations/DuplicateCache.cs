using System.Collections.Concurrent;
using System.Security.Cryptography;
using AgFieldHub.Core.Comparison;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;
using NetTopologySuite.Geometries;
using NetTopologySuite.Index.Strtree;

namespace AgFieldHub.Core.Operations;

/// <summary>
/// The possible duplicates of each farm's fields (VER-07), kept in memory. Comparing all boundaries is costly, and the
/// dashboard is asked for them every few seconds (NFR-03), so they are computed again only when the farm's fields change: the
/// cache is keyed on the ids of the fields outside the trash and their current versions. Registered once per application.
/// </summary>
public sealed class DuplicateCache
{
    private readonly ConcurrentDictionary<Guid, Entry> _entries = new();
    private readonly ConcurrentDictionary<Guid, SemaphoreSlim> _turns = new();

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

        // Several pages ask at the same time; the others wait for the result of the first.
        var turn = _turns.GetOrAdd(farmId, _ => new SemaphoreSlim(1));
        await turn.WaitAsync();
        try
        {
            if (_entries.TryGetValue(farmId, out cached) && cached.Key == key)
            {
                return cached.Duplicates;
            }

            var current = await fields();
            var duplicates = Compute(current, cached);
            _entries[farmId] = new Entry(key, current.ToDictionary(overview => overview.Field.Id, overview => overview.Field.CurrentVersionId), duplicates);
            return duplicates;
        }
        finally
        {
            turn.Release();
        }
    }

    /// <summary>
    /// Finds the pairs of fields with the same name, or with boundaries that overlap by more than a small share. The neighbours in
    /// an imported region all touch each other, so pairs of fields that did not change are taken from the previous result.
    /// </summary>
    private static PossibleDuplicates Compute(IReadOnlyList<FieldOverview> fields, Entry? previous)
    {
        bool IsUnchanged(FieldOverview overview) =>
            previous is not null && previous.Versions.TryGetValue(overview.Field.Id, out var version) && version == overview.Field.CurrentVersionId;

        var unchanged = fields.Where(IsUnchanged).Select(overview => overview.Field.Id).ToHashSet();
        var pairs = new HashSet<(Guid First, Guid Second)>();
        if (previous is not null)
        {
            pairs.UnionWith(previous.Duplicates.Pairs.Where(pair => unchanged.Contains(pair.First) && unchanged.Contains(pair.Second)));
        }

        var changed = fields.Where(overview => !unchanged.Contains(overview.Field.Id)).ToList();
        if (changed.Count > 0)
        {
            var byName = fields.ToLookup(overview => overview.State.Name.Trim(), StringComparer.OrdinalIgnoreCase);
            var byPlace = new STRtree<FieldOverview>();
            foreach (var overview in fields)
            {
                if (ExtentOf(overview.State.Boundary) is { } extent)
                {
                    byPlace.Insert(extent, overview);
                }
            }

            byPlace.Build();
            var compared = new HashSet<(Guid, Guid)>();
            foreach (var overview in changed)
            {
                pairs.UnionWith(byName[overview.State.Name.Trim()].Where(other => other != overview).Select(other => PairOf(overview, other)));
                if (ExtentOf(overview.State.Boundary) is not { } extent)
                {
                    continue;
                }

                foreach (var other in byPlace.Query(extent))
                {
                    var pair = PairOf(overview, other);
                    if (other != overview && !pairs.Contains(pair) && compared.Add(pair)
                        && FieldGeometry.Overlap(overview.State.Boundary!, other.State.Boundary!))
                    {
                        pairs.Add(pair);
                    }
                }
            }
        }

        // In the order of the fields, as the pages show them.
        var order = fields.Select((overview, index) => (overview.Field.Id, index)).ToDictionary(item => item.Id, item => item.index);
        return new PossibleDuplicates(
            [.. pairs
                .OrderBy(pair => Math.Min(order[pair.First], order[pair.Second]))
                .ThenBy(pair => Math.Max(order[pair.First], order[pair.Second]))],
            fields.ToDictionary(
                overview => overview.Field.Id,
                overview => unchanged.Contains(overview.Field.Id)
                    ? previous!.Duplicates.Fingerprints[overview.Field.Id]
                    : DuplicateFingerprint.Of(overview.State)));
    }

    private static (Guid First, Guid Second) PairOf(FieldOverview a, FieldOverview b) =>
        a.Field.Id.CompareTo(b.Field.Id) < 0 ? (a.Field.Id, b.Field.Id) : (b.Field.Id, a.Field.Id);

    /// <summary>The bounding box of a boundary, to skip the exact overlap for fields far apart.</summary>
    private static Envelope? ExtentOf(Boundary? boundary) =>
        boundary is null || boundary.Outer.Count == 0
            ? null
            : new Envelope(
                boundary.Outer.Min(point => point.Longitude),
                boundary.Outer.Max(point => point.Longitude),
                boundary.Outer.Min(point => point.Latitude),
                boundary.Outer.Max(point => point.Latitude));

    private static string Key(IReadOnlyCollection<FieldStamp> stamps)
    {
        var bytes = stamps
            .OrderBy(stamp => stamp.FieldId)
            .SelectMany(stamp => stamp.FieldId.ToByteArray().Concat(stamp.CurrentVersionId.ToByteArray()))
            .ToArray();
        return Convert.ToHexString(SHA256.HashData(bytes));
    }

    /// <param name="Key">Identifies the fields and their versions.</param>
    /// <param name="Versions">The version of each field that was compared.</param>
    /// <param name="Duplicates">The result.</param>
    private sealed record Entry(string Key, IReadOnlyDictionary<Guid, Guid> Versions, PossibleDuplicates Duplicates);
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
