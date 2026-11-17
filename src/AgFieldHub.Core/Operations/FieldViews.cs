using AgFieldHub.Core.Comparison;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Core.Operations;

/// <summary>A field in the list and on the map (UI-04).</summary>
public sealed record FieldListItem(
    Guid Id,
    string Name,
    Boundary? Boundary,
    double Area,
    DateTimeOffset LastChangedAt,
    int OpenConflicts,
    IReadOnlyList<Guid> PossibleDuplicates);

/// <summary>
/// A field with its history (UI-05). <c>Changes</c> holds, for each version, how it differs from its predecessor; the first
/// version adds every part.
/// </summary>
public sealed record FieldView(
    Field Field,
    FieldVersion Current,
    double Area,
    IReadOnlyList<UploadGroup> History,
    IReadOnlyDictionary<Guid, IReadOnlyList<PartDifference>> Changes,
    int OpenConflicts);

/// <summary>A version compared with the current version (UI-05). <c>Differences</c> says how the current version differs from it.</summary>
public sealed record VersionView(FieldVersion Version, FieldVersion Current, IReadOnlyList<PartDifference> Differences);

/// <summary>Views of the user's fields for the web interface. They never change data.</summary>
public sealed class FieldViews(IFieldReadStore store)
{
    public async Task<IReadOnlyList<FieldListItem>> ListAsync(Guid userId, CancellationToken cancellationToken)
    {
        var fields = await store.ListFieldsAsync(userId, cancellationToken);
        var duplicates = FindPossibleDuplicates(fields);
        return [.. fields.Select(overview => new FieldListItem(
            overview.Field.Id,
            overview.State.Name,
            overview.State.Boundary,
            overview.State.Boundary is null ? 0 : FieldGeometry.Area(overview.State.Boundary),
            overview.LastChangedAt,
            overview.OpenConflicts,
            duplicates.GetValueOrDefault(overview.Field.Id) ?? []))];
    }

    public async Task<FieldView?> GetAsync(Guid userId, Guid fieldId, CancellationToken cancellationToken)
    {
        var field = await store.FindFieldAsync(userId, fieldId, cancellationToken);
        if (field is null)
        {
            return null;
        }

        var versions = await store.GetVersionsAsync(field.Id, cancellationToken);
        var byId = versions.ToDictionary(version => version.Id);
        var current = byId[field.CurrentVersionId];
        var changes = versions.ToDictionary(
            version => version.Id,
            version => version.PredecessorId is { } predecessor
                ? FieldDifferences.Compare(byId[predecessor].State, version.State)
                : FieldDifferences.Added(version.State));

        return new FieldView(
            field,
            current,
            current.State.Boundary is null ? 0 : FieldGeometry.Area(current.State.Boundary),
            VersionHistory.Group(versions),
            changes,
            await store.CountOpenConflictsAsync(field.Id, cancellationToken));
    }

    public async Task<VersionView?> GetVersionAsync(Guid userId, Guid fieldId, Guid versionId, CancellationToken cancellationToken)
    {
        var field = await store.FindFieldAsync(userId, fieldId, cancellationToken);
        if (field is null)
        {
            return null;
        }

        var version = await store.FindVersionAsync(field.Id, versionId, cancellationToken);
        if (version is null)
        {
            return null;
        }

        var current = await store.FindVersionAsync(field.Id, field.CurrentVersionId, cancellationToken)
            ?? throw new InvalidOperationException($"The current version of field {field.Id} is missing.");
        return new VersionView(version, current, FieldDifferences.Compare(version.State, current.State));
    }

    /// <summary>
    /// Fields with the same name or overlapping boundaries (VER-07). They are only marked, never merged. Names are compared
    /// without surrounding spaces and regardless of case.
    /// </summary>
    private static Dictionary<Guid, List<Guid>> FindPossibleDuplicates(IReadOnlyList<FieldOverview> fields)
    {
        var duplicates = new Dictionary<Guid, List<Guid>>();
        void Mark(Guid first, Guid second)
        {
            (duplicates.TryGetValue(first, out var list) ? list : duplicates[first] = []).Add(second);
            (duplicates.TryGetValue(second, out var other) ? other : duplicates[second] = []).Add(first);
        }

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
                    Mark(a.Field.Id, b.Field.Id);
                }
            }
        }

        return duplicates;
    }

    /// <summary>The bounding box of a boundary, to skip the exact overlap test for fields far apart.</summary>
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
