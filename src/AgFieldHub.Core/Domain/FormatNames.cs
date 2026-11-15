namespace AgFieldHub.Core.Domain;

/// <summary>
/// Names of the data formats, as stored with each original. Connectors and format readers and writers
/// refer to formats by these names, so that neither depends on the other (ADR-0006).
/// </summary>
public static class FormatNames
{
    /// <summary>The complete field sent with a full upload of the AgShare protocol (<c>UploadFieldDto</c>).</summary>
    public const string AgShareUpload = "agshare/upload-field";

    /// <summary>The responses of the AgShare protocol (<c>GetFieldDto</c>, <c>GetOwnFieldDto</c>).</summary>
    public const string AgShare = "agshare";
}
