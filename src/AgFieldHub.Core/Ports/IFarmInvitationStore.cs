using AgFieldHub.Core.Domain;

namespace AgFieldHub.Core.Ports;

/// <summary>Stores the invitations of farms (FRM-03).</summary>
public interface IFarmInvitationStore
{
    /// <summary>The invitations of the farm, newest first, each with whether its link works at the given time.</summary>
    Task<IReadOnlyList<(FarmInvitation Invitation, bool LinkWorks)>> ListAsync(
        Guid farmId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>An invitation of the farm, tracked for changes.</summary>
    Task<FarmInvitation?> FindAsync(Guid farmId, Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// The invitation of the farm for the address, tracked for changes. Addresses are compared regardless of letter case.
    /// </summary>
    Task<FarmInvitation?> FindByEmailAsync(Guid farmId, string email, CancellationToken cancellationToken);

    /// <summary>
    /// The invitation with the token's hash, tracked for changes, if its link works at the given time. Not while the account of the owner who made it is disabled or
    /// about to be deleted: an admin who locks someone out also stops the links that person has.
    /// </summary>
    Task<FarmInvitation?> FindByTokenHashAsync(string tokenHash, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>How many invitations of the farm have a link that works at the given time, not counting the one for the address.</summary>
    Task<int> CountOpenAsync(Guid farmId, string exceptEmail, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>The farm, tracked for changes: the first invitation can give it a name.</summary>
    Task<Farm?> FindFarmAsync(Guid farmId, CancellationToken cancellationToken);

    void Add(FarmInvitation invitation);

    void AddMember(FarmMember member);

    void Remove(FarmInvitation invitation);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
