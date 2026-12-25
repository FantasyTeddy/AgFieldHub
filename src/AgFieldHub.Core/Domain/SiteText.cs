namespace AgFieldHub.Core.Domain;

/// <summary>
/// A text the operator writes in the admin area, in one language (ACC-10): Markdown, which the web interface shows without
/// ever interpreting HTML. A text that is not filled in has no row.
/// </summary>
public sealed class SiteText
{
    public required SiteTextKind Kind { get; init; }

    /// <summary>The language of the text, one of the web interface's (ADR-0010, <see cref="Languages"/>).</summary>
    public required string Language { get; init; }

    public required string Text { get; set; }
}

public enum SiteTextKind
{
    /// <summary>A short text on the login page, for example who runs this server (user's choice, M4).</summary>
    Welcome,

    PrivacyPolicy,

    LegalNotice,
}
