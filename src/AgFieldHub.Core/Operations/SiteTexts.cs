using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Core.Operations;

/// <summary>The privacy policy, the legal notice and the welcome text of the login page (ACC-10): all optional.</summary>
public sealed class SiteTexts(ISiteTextStore store, WriteLock writeLock)
{
    /// <summary>The longest legal page, in characters: far more than a privacy policy needs.</summary>
    public const int MaximumPageLength = 50_000;

    /// <summary>The longest welcome text: it stands beside the login form.</summary>
    public const int MaximumWelcomeLength = 1_000;

    public static int MaximumLength(SiteTextKind kind) =>
        kind == SiteTextKind.Welcome ? MaximumWelcomeLength : MaximumPageLength;

    /// <summary>
    /// Saves a text in all its languages; an empty one, or one that is left out, is removed. Nothing is saved if one of them
    /// is refused.
    /// </summary>
    public async Task<SiteTextResult> SaveAsync(
        SiteTextKind kind, IReadOnlyDictionary<string, string?> input, CancellationToken cancellationToken)
    {
        var texts = new Dictionary<string, string>();
        foreach (var (language, value) in input)
        {
            if (!Languages.IsSupported(language))
            {
                return SiteTextResult.UnknownLanguage;
            }

            // One kind of line break, whatever the browser sends: the length is then the same everywhere.
            var text = value?.ReplaceLineEndings("\n").Trim();
            if (string.IsNullOrEmpty(text))
            {
                continue;
            }

            if (text.Length > MaximumLength(kind))
            {
                return SiteTextResult.TooLong;
            }

            texts[language] = text;
        }

        using (await writeLock.AcquireAsync(cancellationToken))
        {
            await store.ReplaceAsync(kind, texts, cancellationToken);
        }

        return SiteTextResult.Saved;
    }
}

public enum SiteTextResult
{
    Saved,

    TooLong,

    /// <summary>AgFieldHub does not have this language.</summary>
    UnknownLanguage,
}
