using AgFieldHub.Core.Domain;

namespace AgFieldHub.Core.Comparison;

/// <summary>
/// The three-way comparison of ADR-0008 and requirement CON-02. Each part of an upload is compared with the same part in
/// the uploading device's base version and in the current version.
/// </summary>
public static class PartCombination
{
    /// <summary>Compares an upload part by part and combines it with the current state.</summary>
    /// <param name="baseState">
    /// The state the uploading device knew, or null if it knew none. A device without a base version is treated as if its
    /// base were an empty field.
    /// </param>
    /// <param name="upload">The state the device uploaded.</param>
    /// <param name="current">The current state of the field.</param>
    public static CombinationResult Combine(FieldState? baseState, FieldState upload, FieldState current)
    {
        var uploadLines = FieldParts.GuidanceLinesByKey(upload);
        var currentLines = FieldParts.GuidanceLinesByKey(current);
        var baseLines = baseState is null ? [] : FieldParts.GuidanceLinesByKey(baseState);

        var taken = new List<string>();
        var kept = new List<string>();
        var conflicting = new List<string>();

        // The checks are passed lazily, because comparing shapes is the expensive part.
        void Decide(string part, Func<bool> uploadEqualsCurrent, Func<bool> uploadEqualsBase, Func<bool> currentEqualsBase)
        {
            if (uploadEqualsCurrent())
            {
                // Unchanged, or changed identically by both.
                return;
            }

            if (uploadEqualsBase())
            {
                // Changed only by another device: the current value is kept.
                kept.Add(part);
                return;
            }

            taken.Add(part);
            if (!currentEqualsBase())
            {
                // Changed by both, differently, or deleted by one and changed by the other.
                conflicting.Add(part);
            }
        }

        void DecidePart<T>(string part, T? uploaded, T? currentValue, T? baseValue, Func<T, T, bool> areEqual)
            where T : class =>
            Decide(
                part,
                () => AreEqual(uploaded, currentValue, areEqual),
                () => AreEqual(uploaded, baseValue, areEqual),
                () => AreEqual(currentValue, baseValue, areEqual));

        DecidePart(FieldParts.Name, upload.Name, current.Name, baseState?.Name, string.Equals);
        Decide(
            FieldParts.Origin,
            () => ShapeComparison.AreEqual(upload.Origin, current.Origin),
            () => baseState is not null && ShapeComparison.AreEqual(upload.Origin, baseState.Origin),
            () => baseState is not null && ShapeComparison.AreEqual(current.Origin, baseState.Origin));
        DecidePart(FieldParts.Boundary, upload.Boundary, current.Boundary, baseState?.Boundary, ShapeComparison.AreEqual);

        foreach (var part in uploadLines.Keys.Concat(currentLines.Keys.Where(key => !uploadLines.ContainsKey(key))))
        {
            DecidePart(
                part,
                uploadLines.GetValueOrDefault(part),
                currentLines.GetValueOrDefault(part),
                baseLines.GetValueOrDefault(part),
                (first, second) => ShapeComparison.AreLinesEqual(
                    [.. first.Select(line => line.Points)], [.. second.Select(line => line.Points)]));
        }

        return new CombinationResult(Compose(current, upload, taken), taken, kept, conflicting);
    }

    /// <summary>Equality of parts that may be missing: two missing parts are equal, a missing and a present one are not.</summary>
    private static bool AreEqual<T>(T? first, T? second, Func<T, T, bool> areEqual)
        where T : class =>
        (first, second) switch
        {
            (null, null) => true,
            (null, _) or (_, null) => false,
            _ => areEqual(first, second),
        };

    /// <summary>
    /// The combined state: the predecessor's state, with the taken parts from the upload. A taken part that the upload does not
    /// have is removed. Used both when an upload is stored and when its state is rebuilt from the recorded combination
    /// (ADR-0016), so both give the same result.
    /// </summary>
    public static FieldState Compose(FieldState predecessor, FieldState upload, IReadOnlyCollection<string> takenParts)
    {
        if (takenParts.Count == 0)
        {
            return predecessor;
        }

        var taken = takenParts.ToHashSet(StringComparer.Ordinal);
        var uploadLines = FieldParts.GuidanceLinesByKey(upload);
        var lines = new List<GuidanceLine>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        // The predecessor's lines in their order. A taken name is replaced, where it first appears, by the upload's lines of
        // that name, or removed. Then the taken names that are new, in the order of the upload.
        foreach (var line in predecessor.GuidanceLines)
        {
            var key = FieldParts.GuidanceLine(line.Name);
            var first = seen.Add(key);
            if (!taken.Contains(key))
            {
                lines.Add(line);
            }
            else if (first && uploadLines.TryGetValue(key, out var uploaded))
            {
                lines.AddRange(uploaded);
            }
        }

        lines.AddRange(uploadLines.Where(pair => taken.Contains(pair.Key) && !seen.Contains(pair.Key)).SelectMany(pair => pair.Value));

        return new FieldState(
            taken.Contains(FieldParts.Name) ? upload.Name : predecessor.Name,
            taken.Contains(FieldParts.Origin) ? upload.Origin : predecessor.Origin,
            taken.Contains(FieldParts.Boundary) ? upload.Boundary : predecessor.Boundary,
            lines);
    }
}

/// <param name="State">The combined state.</param>
/// <param name="TakenParts">The parts taken from the upload. If there are none, the upload changes nothing.</param>
/// <param name="KeptParts">The parts that differ in the upload, but keep the current value because only another device changed them.</param>
/// <param name="ConflictingParts">The parts changed both by the uploading device and by another device, differently.</param>
public sealed record CombinationResult(
    FieldState State,
    IReadOnlyList<string> TakenParts,
    IReadOnlyList<string> KeptParts,
    IReadOnlyList<string> ConflictingParts)
{
    /// <summary>Whether the upload changes the current state. If not, no version is created (VER-03).</summary>
    public bool HasChanges => TakenParts.Count > 0;
}
