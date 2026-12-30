using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;
using Microsoft.EntityFrameworkCore;

namespace AgFieldHub.Storage;

public sealed class EfFarmStore(AgFieldHubDbContext db) : IFarmStore
{
    public async Task<IReadOnlyList<(Farm Farm, FarmRole Role)>> ListAsync(Guid userId, CancellationToken cancellationToken)
    {
        var rows = await db.FarmMembers.AsNoTracking()
            .Where(member => member.UserId == userId)
            .OrderBy(member => member.JoinedAt)
            .ThenBy(member => member.FarmId)
            .Join(db.Farms.AsNoTracking(), member => member.FarmId, farm => farm.Id, (member, farm) => new { farm, member.Role })
            .ToListAsync(cancellationToken);
        return [.. rows.Select(row => (row.farm, row.Role))];
    }

    public Task<FarmAccess?> FindAccessAsync(Guid farmId, Guid userId, CancellationToken cancellationToken) =>
        db.FarmMembers.AsNoTracking()
            .Where(member => member.FarmId == farmId && member.UserId == userId)
            .Select(member => new FarmAccess(member.FarmId, member.UserId, member.Role))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task AddAsync(Farm farm, FarmMember owner, CancellationToken cancellationToken)
    {
        db.Farms.Add(farm);
        db.FarmMembers.Add(owner);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> SetNameAsync(Guid farmId, string name, CancellationToken cancellationToken) =>
        await db.Farms.Where(farm => farm.Id == farmId)
            .ExecuteUpdateAsync(set => set.SetProperty(farm => farm.Name, name), cancellationToken) > 0;

    public async Task<IReadOnlyList<FarmPerson>> ListMembersAsync(Guid farmId, CancellationToken cancellationToken) =>
        await db.FarmMembers.AsNoTracking()
            .Where(member => member.FarmId == farmId)
            .OrderBy(member => member.JoinedAt)
            .ThenBy(member => member.UserId)
            .Join(db.Users.AsNoTracking(), member => member.UserId, user => user.Id, (member, user) => new FarmPerson(user.Id, user.Name, user.Email ?? string.Empty, member.Role))
            .ToListAsync(cancellationToken);

    public async Task SetRoleAsync(Guid farmId, Guid userId, FarmRole role, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (role != FarmRole.Owner)
        {
            await EndInvitationsAsync(farmId, userId, cancellationToken);
        }

        await db.FarmMembers.Where(member => member.FarmId == farmId && member.UserId == userId)
            .ExecuteUpdateAsync(set => set.SetProperty(member => member.Role, role), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task RemoveMemberAsync(Guid farmId, Guid userId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await EndInvitationsAsync(farmId, userId, cancellationToken);
        await db.FarmMembers.Where(member => member.FarmId == farmId && member.UserId == userId)
            .ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private Task<int> EndInvitationsAsync(Guid farmId, Guid userId, CancellationToken cancellationToken) =>
        db.FarmInvitations.Where(invitation => invitation.FarmId == farmId && invitation.CreatedBy == userId)
            .ExecuteDeleteAsync(cancellationToken);
}
