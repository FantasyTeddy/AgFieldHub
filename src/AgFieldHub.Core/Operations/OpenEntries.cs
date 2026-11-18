using AgFieldHub.Core.Comparison;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Core.Operations;

/// <summary>
/// Keeps open notices and attention entries up to date when a new version is written: the parts the version changes are
/// marked as changed again, and an entry whose parts were all changed again closes by itself (the user's decision for CON-06).
/// Marks are kept, so a closed entry stays closed even if an older value comes back later.
/// </summary>
public static class OpenEntries
{
    /// <summary>Marks the parts a new version changed, for the open entries of the field. Call it before the new receipt is added.</summary>
    public static async Task MarkChangedAsync(
        IFieldStore store, Guid fieldId, FieldState before, FieldState after, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var changed = FieldDifferences.Compare(before, after).Select(difference => difference.Part).ToHashSet(StringComparer.Ordinal);
        if (changed.Count == 0)
        {
            return;
        }

        foreach (var receipt in await store.GetReceiptsWithOpenEntriesAsync(fieldId, cancellationToken))
        {
            if (receipt.NoticeHandling is null && Mark(receipt.NoticeParts, receipt.NoticeOutdatedParts, changed) is { } notice)
            {
                receipt.NoticeOutdatedParts = notice;
                receipt.NoticeHandling = ClosedIfAllOutdated(receipt.NoticeParts, notice, now);
            }

            if (receipt.AttentionHandling is null && Mark(receipt.AttentionParts, receipt.AttentionOutdatedParts, changed) is { } attention)
            {
                receipt.AttentionOutdatedParts = attention;
                receipt.AttentionHandling = ClosedIfAllOutdated(receipt.AttentionParts, attention, now);
            }

            receipt.UpdateOpenEntries();
        }
    }

    /// <summary>The new list of outdated parts, or null if nothing changed. That a field was restored from the trash cannot change again.</summary>
    private static List<string>? Mark(IReadOnlyList<string> parts, IReadOnlyList<string> outdated, HashSet<string> changed)
    {
        var added = parts.Where(part => part != FieldParts.Field && changed.Contains(part) && !outdated.Contains(part)).ToList();
        return added.Count == 0 ? null : [.. outdated, .. added];
    }

    private static EntryHandling? ClosedIfAllOutdated(IReadOnlyList<string> parts, IReadOnlyList<string> outdated, DateTimeOffset now) =>
        parts.All(outdated.Contains) ? new EntryHandling(EntryAction.Outdated, now, null, [], null) : null;
}
