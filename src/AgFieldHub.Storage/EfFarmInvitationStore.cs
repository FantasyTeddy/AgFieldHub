using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;
using Microsoft.EntityFrameworkCore;

namespace AgFieldHub.Storage;

public sealed class EfFarmInvitationStore(AgFieldHubDbContext db) : IFarmInvitationStore
{
    public async Task<IReadOnlyList<FarmInvitation>> ListAsync(Guid farmId, CancellationToken cancellationToken) =>
        await db.FarmInvitations.AsNoTracking()
            .Where(invitation => invitation.FarmId == farmId)
            .OrderByDescending(invitation => invitation.Id)
            .ToListAsync(cancellationToken);

    public Task<FarmInvitation?> FindAsync(Guid farmId, Guid id, CancellationToken cancellationToken) =>
        db.FarmInvitations.SingleOrDefaultAsync(invitation => invitation.FarmId == farmId && invitation.Id == id, cancellationToken);

    public Task<FarmInvitation?> FindByEmailAsync(Guid farmId, string email, CancellationToken cancellationToken)
    {
        var normalized = Invitation.Normalize(email);
        return db.FarmInvitations.SingleOrDefaultAsync(
            invitation => invitation.FarmId == farmId && invitation.NormalizedEmail == normalized, cancellationToken);
    }

    public Task<FarmInvitation?> FindByTokenHashAsync(string tokenHash, CancellationToken cancellationToken) =>
        db.FarmInvitations.SingleOrDefaultAsync(
            invitation => invitation.TokenHash == tokenHash
                && db.Users.Any(user => user.Id == invitation.CreatedBy && user.DisabledAt == null && user.DeletionDueAt == null)
                && db.Farms.Any(farm => farm.Id == invitation.FarmId && farm.DeletionDueAt == null),
            cancellationToken);

    public Task<int> CountOpenAsync(Guid farmId, string exceptEmail, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var normalized = Invitation.Normalize(exceptEmail);
        return db.FarmInvitations.CountAsync(
            invitation => invitation.FarmId == farmId && invitation.ExpiresAt > now && invitation.NormalizedEmail != normalized,
            cancellationToken);
    }

    public Task<Farm?> FindFarmAsync(Guid farmId, CancellationToken cancellationToken) =>
        db.Farms.SingleOrDefaultAsync(farm => farm.Id == farmId, cancellationToken);

    public void Add(FarmInvitation invitation) => db.FarmInvitations.Add(invitation);

    public void AddMember(FarmMember member) => db.FarmMembers.Add(member);

    public void Remove(FarmInvitation invitation) => db.FarmInvitations.Remove(invitation);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
