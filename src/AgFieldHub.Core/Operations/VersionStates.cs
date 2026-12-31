using AgFieldHub.Core.Comparison;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Core.Operations;

/// <summary>
/// How the state of a version follows from what was received and from its predecessor. Used when a version is stored and
/// when its state is rebuilt (ADR-0015, ADR-0016), so both give the same result.
/// </summary>
public static class VersionStates
{
    /// <summary>The state of a version.</summary>
    /// <param name="received">The state read from the received data, or produced by the recorded change.</param>
    /// <param name="predecessor">The state of the predecessor, or null for the first version.</param>
    /// <param name="takenParts">
    /// The parts taken from the received data (the combination record), or null if everything is taken from it.
    /// </param>
    public static FieldState Compose(FieldState received, FieldState? predecessor, IReadOnlyCollection<string>? takenParts) =>
        predecessor is null || takenParts is null ? received : PartCombination.Compose(predecessor, received, takenParts);

    /// <summary>
    /// The state of a resolution: the current state, with each chosen part taken from the chosen version's state, in the order
    /// of the choices (architecture, section 3.5).
    /// </summary>
    public static FieldState Resolve(FieldState current, IEnumerable<ResolutionChoice> choices, Func<Guid, FieldState> stateOf) =>
        choices.Aggregate(current, (state, choice) => PartCombination.Compose(state, stateOf(choice.VersionId), [choice.Part]));

    /// <summary>Rebuilds the state of a version from its original or its recorded change, and its predecessor's state.</summary>
    /// <param name="version">The version.</param>
    /// <param name="original">The content of the version's original, if it has one.</param>
    /// <param name="reader">The reader of the original's format, if it has one.</param>
    /// <param name="predecessor">The stored state of the predecessor, or null for the first version.</param>
    /// <param name="restored">For a restore, the stored state of the restored version.</param>
    /// <param name="stateOf">For a resolution, the stored state of a version of the field.</param>
    /// <param name="imported">For an import, the area of the original that became the field.</param>
    public static FieldState Rebuild(
        FieldVersion version,
        byte[]? original,
        IFormatReader? reader,
        FieldState? predecessor,
        FieldState? restored = null,
        Func<Guid, FieldState>? stateOf = null,
        ImportArea? imported = null)
    {
        if (version.Kind == VersionKind.Import)
        {
            return version.Import is { } import && imported is not null
                ? ImportedField.State(imported, import.Name)
                : throw new InvalidOperationException($"Import {version.Id} has no original area.");
        }

        if (version.Kind is VersionKind.Resolution or VersionKind.VariantRestored)
        {
            if (predecessor is null || version.ResolutionChoices is null || stateOf is null)
            {
                throw new InvalidOperationException($"Resolution {version.Id} cannot be rebuilt.");
            }

            return Resolve(predecessor, version.ResolutionChoices, stateOf);
        }

        if (version.Kind == VersionKind.Restore)
        {
            return restored ?? throw new InvalidOperationException($"Version {version.Id} restores a version that is missing.");
        }

        // A change only ever takes the parts it changes, and these come from the received data alone. So the change can be
        // applied to the predecessor here, although it was applied to the device's base state when it was received.
        var previous = predecessor ?? FieldState.Empty;
        FieldState received;
        if (original is not null && reader is not null)
        {
            var reading = reader.Read(original, previous);
            received = (version.AddsGuidanceLine ? GuidanceLineAddition.Apply(reading, previous) : reading).State;
        }
        else if (version.Change is not null)
        {
            received = version.Change.ApplyTo(previous);
        }
        else
        {
            throw new InvalidOperationException($"Version {version.Id} has neither an original nor a recorded change.");
        }

        return Compose(received, predecessor, version.TakenParts);
    }
}
