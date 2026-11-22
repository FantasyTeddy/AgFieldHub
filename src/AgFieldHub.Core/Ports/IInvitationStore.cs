using AgFieldHub.Core.Domain;

namespace AgFieldHub.Core.Ports;

/// <summary>Stores invitations (ACC-02, ACC-05).</summary>
public interface IInvitationStore
{
    /// <summary>All invitations whose address contains the search (all without one), newest first.</summary>
    Task<IReadOnlyList<Invitation>> ListAsync(string? search, CancellationToken cancellationToken);

    /// <summary>An invitation, tracked for changes.</summary>
    Task<Invitation?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The invitation for the address, tracked for changes. Addresses are compared regardless of letter case.</summary>
    Task<Invitation?> FindByEmailAsync(string email, CancellationToken cancellationToken);

    /// <summary>The invitation with the token's hash, tracked for changes.</summary>
    Task<Invitation?> FindByTokenHashAsync(string tokenHash, CancellationToken cancellationToken);

    void Add(Invitation invitation);

    void Remove(Invitation invitation);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
