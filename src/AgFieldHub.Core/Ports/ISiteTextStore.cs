using AgFieldHub.Core.Domain;

namespace AgFieldHub.Core.Ports;

/// <summary>The operator's texts (ACC-10).</summary>
public interface ISiteTextStore
{
    /// <summary>The filled-in texts of a kind, by language.</summary>
    Task<IReadOnlyDictionary<string, string>> GetAsync(SiteTextKind kind, CancellationToken cancellationToken);

    /// <summary>The kinds that are filled in, in at least one language.</summary>
    Task<IReadOnlySet<SiteTextKind>> ListKindsAsync(CancellationToken cancellationToken);

    /// <summary>Changes the given languages in one step; null removes one. The others stay as they are.</summary>
    Task ChangeAsync(SiteTextKind kind, IReadOnlyDictionary<string, string?> changes, CancellationToken cancellationToken);
}
