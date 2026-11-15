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

        var kept = new List<string>();
        var conflicting = new List<string>();
        var changed = false;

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

            changed = true;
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
                (first, second) => ShapeComparison.AreLinesEqual(first.Points, second.Points));
        }

        return new CombinationResult(Compose(upload, current, kept), changed, kept, conflicting);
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
    /// The combined state: every part from the upload, except the kept parts, which are taken from the current state. Used both
    /// when an upload is stored and when its state is rebuilt from the recorded combination (ADR-0016), so both give the same
    /// result.
    /// </summary>
    public static FieldState Compose(FieldState upload, FieldState current, IReadOnlyCollection<string> keptParts)
    {
        if (keptParts.Count == 0)
        {
            return upload;
        }

        var kept = keptParts.ToHashSet(StringComparer.Ordinal);
        var uploadKeys = FieldParts.GuidanceLineKeys(upload.GuidanceLines);
        var currentLines = FieldParts.GuidanceLinesByKey(current);
        var lines = new List<GuidanceLine>();

        // Lines in the order of the upload, then lines kept from the current state that the upload does not have.
        foreach (var (key, line) in uploadKeys.Zip(upload.GuidanceLines))
        {
            if (!kept.Contains(key))
            {
                lines.Add(line);
            }
            else if (currentLines.TryGetValue(key, out var currentLine))
            {
                lines.Add(currentLine);
            }
        }

        var uploadKeySet = uploadKeys.ToHashSet(StringComparer.Ordinal);
        lines.AddRange(currentLines.Where(pair => kept.Contains(pair.Key) && !uploadKeySet.Contains(pair.Key)).Select(pair => pair.Value));

        return new FieldState(
            kept.Contains(FieldParts.Name) ? current.Name : upload.Name,
            kept.Contains(FieldParts.Origin) ? current.Origin : upload.Origin,
            kept.Contains(FieldParts.Boundary) ? current.Boundary : upload.Boundary,
            lines);
    }
}

/// <param name="State">The combined state.</param>
/// <param name="HasChanges">Whether any part of the upload changes the current state. If not, no version is created.</param>
/// <param name="KeptParts">The parts taken from the current state because only another device changed them.</param>
/// <param name="ConflictingParts">The parts changed both by the uploading device and by another device, differently.</param>
public sealed record CombinationResult(
    FieldState State,
    bool HasChanges,
    IReadOnlyList<string> KeptParts,
    IReadOnlyList<string> ConflictingParts);
