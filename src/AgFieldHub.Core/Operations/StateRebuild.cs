using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Core.Operations;

/// <summary>
/// Rebuilds the derived state of versions from their originals and recorded changes, and compares it with the stored state,
/// to show that all derived data can be rebuilt (ADR-0005, VER-04).
/// </summary>
public sealed class StateRebuild(IFieldStore store, IOriginalFileStore files, FormatRegistry formats)
{
    /// <summary>
    /// Checks every version. Each version is rebuilt from its own original or recorded change and the stored state of its
    /// predecessor. Stored data is not changed.
    /// </summary>
    public async Task<RebuildReport> CheckAsync(CancellationToken cancellationToken)
    {
        var checkedVersions = 0;
        var differences = new List<Guid>();
        var states = new Dictionary<Guid, FieldState>();
        Guid? fieldId = null;

        await foreach (var (version, format) in store.GetAllVersionsAsync(cancellationToken))
        {
            if (version.FieldId != fieldId)
            {
                states.Clear();
                fieldId = version.FieldId;
            }

            var predecessor = version.PredecessorId is { } id ? states[id] : null;
            var original = version.OriginalHash is { } hash ? await files.ReadAsync(hash, cancellationToken) : null;
            var reader = format is null ? null : formats.GetReader(format);
            var restored = version.RestoredVersionId is { } restoredId ? states.GetValueOrDefault(restoredId) : null;
            checkedVersions++;

            // A restore whose restored version is missing cannot be rebuilt; it is reported, and the check goes on.
            // A version whose referenced versions are missing cannot be rebuilt; it is reported, and the check goes on.
            if ((version.Kind == VersionKind.Restore && restored is null)
                || (version.Kind is VersionKind.Resolution or VersionKind.VariantRestored
                    && version.ResolutionChoices?.Any(choice => !states.ContainsKey(choice.VersionId)) != false))
            {
                differences.Add(version.Id);
            }
            else if (!FieldStateComparison.AreIdentical(
                VersionStates.Rebuild(version, original, reader, predecessor, restored, id => states[id]), version.State))
            {
                differences.Add(version.Id);
            }

            states[version.Id] = version.State;
        }

        return new RebuildReport(checkedVersions, differences);
    }
}

/// <param name="CheckedVersions">The number of versions that were rebuilt.</param>
/// <param name="Differences">The versions whose rebuilt state differs from the stored state.</param>
public sealed record RebuildReport(int CheckedVersions, IReadOnlyList<Guid> Differences);
