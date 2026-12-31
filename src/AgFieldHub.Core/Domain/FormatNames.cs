namespace AgFieldHub.Core.Domain;

/// <summary>
/// Names of the data formats, as stored with each original. Connectors and format readers and writers
/// refer to formats by these names, so that neither depends on the other (ADR-0006).
/// </summary>
public static class FormatNames
{
    /// <summary>The complete field sent with a full upload of the AgShare protocol (<c>UploadFieldDto</c>).</summary>
    public const string AgShareUpload = "agshare/upload-field";

    /// <summary>A new boundary sent alone in the AgShare protocol (<c>PolygonDto</c>), which replaces the boundary.</summary>
    public const string AgShareBoundary = "agshare/boundary";

    /// <summary>A guidance line sent alone in the AgShare protocol (<c>GuidanceTrackDto</c>), which replaces the line of its name.</summary>
    public const string AgShareGuidanceLine = "agshare/guidance-line";

    /// <summary>The responses of the AgShare protocol (<c>GetFieldDto</c>, <c>GetOwnFieldDto</c>).</summary>
    public const string AgShare = "agshare";

    /// <summary>A shapefile in a zip file, imported in the web interface.</summary>
    public const string Shapefile = "shapefile";
}
