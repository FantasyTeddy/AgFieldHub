using AgFieldHub.Core.Domain;

namespace AgFieldHub.Storage;

/// <summary>Queries shared by the stores.</summary>
internal static class FieldStoreQueries
{
    /// <summary>The receipts of a field with a notice or an attention entry that is still open, found by the stored flag.</summary>
    public static IQueryable<Receipt> WithOpenEntries(IQueryable<Receipt> receipts, Guid fieldId) =>
        receipts.Where(receipt => receipt.FieldId == fieldId && receipt.HasOpenEntries);
}
