using AgFieldHub.Core.Domain;

namespace AgFieldHub.Storage;

/// <summary>Queries shared by the stores.</summary>
internal static class FieldStoreQueries
{
    /// <summary>
    /// The receipts of a field with a notice or an attention entry that is still open. The parts are stored as JSON; the empty
    /// list is compared through the same conversion. Handled and closed entries have a handling.
    /// </summary>
    public static IQueryable<Receipt> WithOpenEntries(IQueryable<Receipt> receipts, Guid fieldId)
    {
        IReadOnlyList<string> none = [];
        return receipts
            .Where(receipt => receipt.FieldId == fieldId)
            .Where(receipt => (receipt.NoticeParts != none && receipt.NoticeHandling == null)
                || (receipt.AttentionParts != none && receipt.AttentionHandling == null));
    }
}
