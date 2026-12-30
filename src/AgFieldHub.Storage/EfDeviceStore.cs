using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;
using Microsoft.EntityFrameworkCore;

namespace AgFieldHub.Storage;

public sealed class EfDeviceStore(AgFieldHubDbContext db) : IDeviceStore
{
    public async Task<(Device Device, DeviceRefusal? Farm)?> FindByKeyHashAsync(string keyHash, CancellationToken cancellationToken)
    {
        var found = await db.Devices.AsNoTracking()
            .Where(device => device.KeyHash == keyHash)
            .Select(device => new
            {
                Device = device,
                FarmLocked = db.Farms.Any(farm => farm.Id == device.FarmId && farm.DeletionDueAt != null),
                FarmInactive = !db.FarmMembers.Any(member => member.FarmId == device.FarmId
                    && db.Users.Any(user => user.Id == member.UserId && user.DisabledAt == null && user.DeletionDueAt == null)),
            })
            .SingleOrDefaultAsync(cancellationToken);
        return found is null ? null
            : (found.Device, found.FarmLocked ? DeviceRefusal.FarmLocked : found.FarmInactive ? DeviceRefusal.NoActiveMember : null);
    }

    public async Task<IReadOnlyList<Device>> ListAsync(Guid farmId, CancellationToken cancellationToken) =>
        await db.Devices.AsNoTracking()
            .Where(device => device.FarmId == farmId)
            .OrderBy(device => device.CreatedAt)
            .ThenBy(device => device.Id)
            .ToListAsync(cancellationToken);

    public Task<Device?> FindAsync(Guid farmId, Guid deviceId, CancellationToken cancellationToken) =>
        db.Devices.SingleOrDefaultAsync(device => device.Id == deviceId && device.FarmId == farmId, cancellationToken);

    public void Add(Device device) => db.Devices.Add(device);

    public void Remove(Device device) => db.Devices.Remove(device);

    public async Task<IReadOnlySet<Guid>> ListInHistoryAsync(Guid farmId, CancellationToken cancellationToken) =>
        await db.Devices
            .Where(device => device.FarmId == farmId
                && (db.Receipts.Any(receipt => receipt.DeviceId == device.Id)
                    || db.Versions.Any(version => version.DeviceId == device.Id)
                    || db.Activities.Any(activity => activity.DeviceId == device.Id)))
            .Select(device => device.Id)
            .ToHashSetAsync(cancellationToken);

    public async Task SetLastSeenAsync(Guid deviceId, DateTimeOffset time, CancellationToken cancellationToken)
    {
        await ConnectionSettings.OpenForQuickWriteAsync(db, cancellationToken);
        try
        {
            await db.Devices.Where(device => device.Id == deviceId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(device => device.LastSeenAt, time), cancellationToken);
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
