using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Core.Operations;

/// <summary>
/// Rebuilds the derived state of versions from their originals and compares it with the stored state, to show that all
/// derived data can be rebuilt (ADR-0005, VER-04).
/// </summary>
public sealed class StateRebuild(IFieldStore store, IOriginalFileStore files, FormatRegistry formats)
{
    /// <summary>Checks every version that has an original. Stored data is not changed.</summary>
    public async Task<RebuildReport> CheckAsync(CancellationToken cancellationToken)
    {
        var checkedVersions = 0;
        var differences = new List<Guid>();

        await foreach (var (version, format) in store.GetVersionsWithOriginalAsync(cancellationToken))
        {
            var data = await files.ReadAsync(version.OriginalHash!, cancellationToken);
            var rebuilt = formats.GetReader(format).Read(data, previous: null).State;
            checkedVersions++;

            if (!FieldStateComparison.AreIdentical(rebuilt, version.State))
            {
                differences.Add(version.Id);
            }
        }

        return new RebuildReport(checkedVersions, differences);
    }
}

/// <param name="CheckedVersions">The number of versions that were rebuilt.</param>
/// <param name="Differences">The versions whose rebuilt state differs from the stored state.</param>
public sealed record RebuildReport(int CheckedVersions, IReadOnlyList<Guid> Differences);
