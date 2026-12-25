using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Core.Operations;

/// <summary>The privacy policy, the legal notice and the welcome text of the login page (ACC-10): all optional.</summary>
public sealed class SiteTexts(ISiteTextStore store, WriteLock writeLock)
{
    public const string English = "en";

    public const string German = "de";

    /// <summary>The longest legal page, in characters: far more than a privacy policy needs.</summary>
    public const int MaximumPageLength = 50_000;

    /// <summary>The longest welcome text: it stands above the login form.</summary>
    public const int MaximumWelcomeLength = 1_000;

    public static int MaximumLength(SiteTextKind kind) =>
        kind == SiteTextKind.Welcome ? MaximumWelcomeLength : MaximumPageLength;

    /// <summary>Saves a text in both languages; an empty one is removed. False if one is too long: nothing is saved then.</summary>
    public async Task<bool> SaveAsync(SiteTextKind kind, string? english, string? german, CancellationToken cancellationToken)
    {
        var texts = new Dictionary<string, string>();
        foreach (var (language, input) in new[] { (English, english), (German, german) })
        {
            // One kind of line break, whatever the browser sends: the length is then the same everywhere.
            var text = input?.ReplaceLineEndings("\n").Trim();
            if (string.IsNullOrEmpty(text))
            {
                continue;
            }

            if (text.Length > MaximumLength(kind))
            {
                return false;
            }

            texts[language] = text;
        }

        using (await writeLock.AcquireAsync(cancellationToken))
        {
            await store.ReplaceAsync(kind, texts, cancellationToken);
        }

        return true;
    }
}
