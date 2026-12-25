using AgFieldHub.Core.Domain;

namespace AgFieldHub.Core.Ports;

/// <summary>The operator's texts (ACC-10).</summary>
public interface ISiteTextStore
{
    /// <summary>The filled-in texts of a kind, by language.</summary>
    Task<IReadOnlyDictionary<string, string>> GetAsync(SiteTextKind kind, CancellationToken cancellationToken);

    /// <summary>The kinds that are filled in, in at least one language.</summary>
    Task<IReadOnlySet<SiteTextKind>> ListKindsAsync(CancellationToken cancellationToken);

    /// <summary>Replaces the texts of a kind in all languages.</summary>
    Task ReplaceAsync(SiteTextKind kind, IReadOnlyDictionary<string, string> texts, CancellationToken cancellationToken);
}
