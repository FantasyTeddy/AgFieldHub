using AgFieldHub.Core.Domain;

namespace AgFieldHub.Core.Comparison;

/// <summary>
/// The comparison of ADR-0031 and requirement CON-02. Each part of an upload is compared with the current version and with the
/// same part in each of the uploading device's possible bases: its last upload and the versions it read since.
/// </summary>
public static class PartCombination
{
    /// <summary>Compares a complete upload part by part and combines it with the current state.</summary>
    /// <param name="bases">The device's possible bases. An empty list counts as one empty field.</param>
    /// <param name="upload">The state the device uploaded.</param>
    /// <param name="current">The current state of the field.</param>
    public static ComparisonResult Compare(IReadOnlyList<FieldState> bases, FieldState upload, FieldState current)
    {
        var candidates = bases.Count == 0 ? [FieldState.Empty] : bases;
        var result = new ResultBuilder();
        foreach (var part in AllParts([upload, current, .. candidates]))
        {
            if (AreEqual(part, upload, current))
            {
                continue;
            }

            if (candidates.Any(candidate => AreEqual(part, candidate, upload)))
            {
                // Perhaps unchanged by the device: the current value stays. Certain only if every possible base has the value. A
                // device without possible bases may have deleted a part it never told the server about (ADR-0032).
                if (!candidates.All(candidate => AreEqual(part, candidate, upload)) || (bases.Count == 0 && Has(current, part)))
                {
                    result.Attention.Add(part);
                }
            }
            else
            {
                result.Take(part, candidates, current);
            }
        }

        return result.Build(upload, current);
    }

    /// <summary>
    /// Compares a change-only request. It sets the parts it changes; all other parts are not affected.
    /// </summary>
    /// <param name="bases">The device's possible bases. An empty list counts as one empty field.</param>
    /// <param name="received">The current state with the change applied.</param>
    /// <param name="current">The current state of the field.</param>
    /// <param name="changedParts">The parts the request changes.</param>
    public static ComparisonResult CompareChange(
        IReadOnlyList<FieldState> bases, FieldState received, FieldState current, IReadOnlyCollection<string> changedParts)
    {
        var candidates = bases.Count == 0 ? [FieldState.Empty] : bases;
        var result = new ResultBuilder();
        foreach (var part in changedParts.Distinct(StringComparer.Ordinal))
        {
            if (!AreEqual(part, received, current))
            {
                result.Take(part, candidates, current);
            }
        }

        return result.Build(received, current);
    }

    /// <summary>Whether two states have the same value of a part, within the tolerance of CON-03.</summary>
    public static bool AreEqual(string part, FieldState first, FieldState second) => part switch
    {
        FieldParts.Name => first.Name == second.Name,
        FieldParts.Origin => ShapeComparison.AreEqual(first.Origin, second.Origin),
        FieldParts.Boundary => ShapeComparison.AreEqual(first.Boundary, second.Boundary),
        _ => AreEqual(
            FieldParts.GuidanceLinesByKey(first).GetValueOrDefault(part),
            FieldParts.GuidanceLinesByKey(second).GetValueOrDefault(part),
            (firstLines, secondLines) => ShapeComparison.AreLinesEqual(
                [.. firstLines.Select(line => line.Points)], [.. secondLines.Select(line => line.Points)])),
    };

    /// <summary>Whether a state has a part. The name and the origin are always present.</summary>
    private static bool Has(FieldState state, string part) => part switch
    {
        FieldParts.Name or FieldParts.Origin => true,
        FieldParts.Boundary => state.Boundary is not null,
        _ => FieldParts.GuidanceLinesByKey(state).ContainsKey(part),
    };

    private static IEnumerable<string> AllParts(IEnumerable<FieldState> states) =>
        states.SelectMany(FieldParts.All).Distinct(StringComparer.Ordinal);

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
/// <param name="ConflictingParts">Taken parts the device changed without knowing the current value (CON-04).</param>
/// <param name="NoticeParts">Taken parts that replaced another device's change the device may have known (CON-06).</param>
/// <param name="AttentionParts">Parts whose current value was kept although the device may have changed them (CON-06).</param>
public sealed record ComparisonResult(
    FieldState State,
    IReadOnlyList<string> TakenParts,
    IReadOnlyList<string> ConflictingParts,
    IReadOnlyList<string> NoticeParts,
    IReadOnlyList<string> AttentionParts)
{
    /// <summary>Whether the upload changes the current state. If not, no version is created (VER-03).</summary>
    public bool HasChanges => TakenParts.Count > 0;
}

/// <summary>Collects the decisions per part.</summary>
internal sealed class ResultBuilder
{
    public List<string> Taken { get; } = [];

    public List<string> Conflicting { get; } = [];

    public List<string> Notices { get; } = [];

    public List<string> Attention { get; } = [];

    /// <summary>
    /// Takes the uploaded value of a part. Without a flag if every possible base has the current value; otherwise a notice if
    /// one has it, and a conflict if none has it.
    /// </summary>
    public void Take(string part, IReadOnlyList<FieldState> candidates, FieldState current)
    {
        Taken.Add(part);
        var known = candidates.Count(candidate => PartCombination.AreEqual(part, candidate, current));
        if (known == candidates.Count)
        {
            return;
        }

        (known > 0 ? Notices : Conflicting).Add(part);
    }

    public ComparisonResult Build(FieldState upload, FieldState current) =>
        new(PartCombination.Compose(current, upload, Taken), Taken, Conflicting, Notices, Attention);
}
