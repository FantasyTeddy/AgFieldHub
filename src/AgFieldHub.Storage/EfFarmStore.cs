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
            .Join(db.Farms, member => member.FarmId, farm => farm.Id,
                (member, farm) => new FarmAccess(member.FarmId, member.UserId, member.Role, farm.DeletionDueAt != null))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<Farm?> FindAsync(Guid farmId, CancellationToken cancellationToken) =>
        db.Farms.AsNoTracking().SingleOrDefaultAsync(farm => farm.Id == farmId, cancellationToken);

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
            .Join(db.Users.AsNoTracking(), member => member.UserId, user => user.Id, (member, user) => new FarmPerson(
                user.Id, user.Name, user.Email ?? string.Empty, member.Role,
                user.DeletionDueAt != null ? AccountState.DeletionScheduled : user.DisabledAt != null ? AccountState.Disabled : AccountState.Active))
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

    public async Task ScheduleDeletionAsync(Guid farmId, DateTimeOffset dueAt, Guid deletedBy, CancellationToken cancellationToken) =>
        await db.Farms.Where(farm => farm.Id == farmId)
            .ExecuteUpdateAsync(
                set => set.SetProperty(farm => farm.DeletionDueAt, dueAt)
                    .SetProperty(farm => farm.DeletedBy, deletedBy)
                    .SetProperty(farm => farm.DeletedWithAccount, false),
                cancellationToken);

    public async Task CancelDeletionAsync(Guid farmId, CancellationToken cancellationToken) =>
        await CancelDeletionAsync(db.Farms.Where(farm => farm.Id == farmId), cancellationToken);

    internal static Task<int> CancelDeletionAsync(IQueryable<Farm> farms, CancellationToken cancellationToken) =>
        farms.ExecuteUpdateAsync(
            set => set.SetProperty(farm => farm.DeletionDueAt, (DateTimeOffset?)null)
                .SetProperty(farm => farm.DeletedBy, (Guid?)null)
                .SetProperty(farm => farm.DeletedWithAccount, false),
            cancellationToken);

    public async Task<IReadOnlyList<Guid>> ListDueForDeletionAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        // A farm deleted together with an account goes in one transaction with it: until then, both can still be kept.
        await db.Farms.Where(farm => farm.DeletionDueAt <= now && !(farm.DeletedWithAccount && farm.DeletedBy != null)).Select(farm => farm.Id).ToListAsync(cancellationToken);

    public async Task DeleteAsync(Guid farmId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await DeleteAllAsync(db, [farmId], cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>
    /// Deletes the farms with everything in them, in the order of the references. The caller has begun a transaction, as for a field
    /// deleted for good (architecture 3.6).
    /// </summary>
    internal static async Task DeleteAllAsync(AgFieldHubDbContext db, IReadOnlyCollection<Guid> farms, CancellationToken cancellationToken)
    {
        var fields = db.Fields.Where(field => farms.Contains(field.FarmId)).Select(field => field.Id);
        var devices = db.Devices.Where(device => farms.Contains(device.FarmId)).Select(device => device.Id);
        await db.Activities.Where(activity => farms.Contains(activity.FarmId)).ExecuteDeleteAsync(cancellationToken);
        await db.DismissedDuplicates.Where(row => farms.Contains(row.FarmId)).ExecuteDeleteAsync(cancellationToken);
        await db.Conflicts.Where(conflict => fields.Contains(conflict.FieldId)).ExecuteDeleteAsync(cancellationToken);
        await db.Receipts.Where(receipt => fields.Contains(receipt.FieldId) || devices.Contains(receipt.DeviceId)).ExecuteDeleteAsync(cancellationToken);
        await db.Versions.Where(version => fields.Contains(version.FieldId)).ExecuteDeleteAsync(cancellationToken);

        // The database deletes the device bases, which are in two tables, with their field or device.
        await db.Fields.Where(field => farms.Contains(field.FarmId)).ExecuteDeleteAsync(cancellationToken);
        await db.Devices.Where(device => farms.Contains(device.FarmId)).ExecuteDeleteAsync(cancellationToken);
        await db.FarmMembers.Where(member => farms.Contains(member.FarmId)).ExecuteDeleteAsync(cancellationToken);
        await db.FarmInvitations.Where(invitation => farms.Contains(invitation.FarmId)).ExecuteDeleteAsync(cancellationToken);
        await db.Farms.Where(farm => farms.Contains(farm.Id)).ExecuteDeleteAsync(cancellationToken);
    }

    private Task<int> EndInvitationsAsync(Guid farmId, Guid userId, CancellationToken cancellationToken) =>
        db.FarmInvitations.Where(invitation => invitation.FarmId == farmId && invitation.CreatedBy == userId)
            .ExecuteDeleteAsync(cancellationToken);
}
