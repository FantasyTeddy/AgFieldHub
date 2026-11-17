using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;
using Microsoft.EntityFrameworkCore;

namespace AgFieldHub.Storage;

public sealed class EfDeviceStore(AgFieldHubDbContext db) : IDeviceStore
{
    public Task<Device?> FindByKeyHashAsync(string keyHash, CancellationToken cancellationToken) =>
        db.Devices.AsNoTracking().SingleOrDefaultAsync(device => device.KeyHash == keyHash, cancellationToken);

    public async Task<IReadOnlyList<Device>> ListAsync(Guid userId, CancellationToken cancellationToken) =>
        await db.Devices.AsNoTracking()
            .Where(device => device.UserId == userId)
            .OrderBy(device => device.CreatedAt)
            .ThenBy(device => device.Id)
            .ToListAsync(cancellationToken);

    public Task<Device?> FindAsync(Guid userId, Guid deviceId, CancellationToken cancellationToken) =>
        db.Devices.SingleOrDefaultAsync(device => device.Id == deviceId && device.UserId == userId, cancellationToken);

    public void Add(Device device) => db.Devices.Add(device);

    public Task SetLastSeenAsync(Guid deviceId, DateTimeOffset time, CancellationToken cancellationToken) =>
        db.Devices.Where(device => device.Id == deviceId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(device => device.LastSeenAt, time), cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
