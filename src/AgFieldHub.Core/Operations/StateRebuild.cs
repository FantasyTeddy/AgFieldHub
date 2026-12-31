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
        (string Hash, IReadOnlyDictionary<(int Row, int Part), ImportArea> Areas)? lastImport = null;

        await foreach (var (version, format) in store.GetAllVersionsAsync(cancellationToken))
        {
            if (version.FieldId != fieldId)
            {
                states.Clear();
                fieldId = version.FieldId;
            }

            var predecessor = version.PredecessorId is { } id ? states[id] : null;
            if (version.Kind == VersionKind.Import)
            {
                // The fields of an import follow each other and share their original, so it is read once for all of them.
                if (version.OriginalHash is { } importHash && lastImport?.Hash != importHash)
                {
                    lastImport = (importHash, ReadAreas(await files.ReadAsync(importHash, cancellationToken), format));
                }

                checkedVersions++;
                var area = version.Import is { } import ? lastImport?.Areas.GetValueOrDefault((import.Row, import.Part)) : null;
                if (area is null || !FieldStateComparison.AreNearlyIdentical(
                    VersionStates.Rebuild(version, null, null, null, imported: area), version.State))
                {
                    differences.Add(version.Id);
                }

                states[version.Id] = version.State;
                continue;
            }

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

    /// <summary>The areas of an imported file; none if it cannot be read, so that its fields are reported.</summary>
    private Dictionary<(int Row, int Part), ImportArea> ReadAreas(byte[] original, string? format)
    {
        try
        {
            return (format is null ? null : formats.FindImportReader(format))?.Read(original).Areas.ToDictionary(area => (area.Row, area.Part))
                ?? [];
        }
        catch (ImportFileException)
        {
            return [];
        }
    }
}

/// <param name="CheckedVersions">The number of versions that were rebuilt.</param>
/// <param name="Differences">The versions whose rebuilt state differs from the stored state.</param>
public sealed record RebuildReport(int CheckedVersions, IReadOnlyList<Guid> Differences);
