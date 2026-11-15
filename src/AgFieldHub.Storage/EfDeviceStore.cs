using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;
using Microsoft.EntityFrameworkCore;

namespace AgFieldHub.Storage;

public sealed class EfDeviceStore(AgFieldHubDbContext db) : IDeviceStore
{
    public Task<Device?> FindByKeyHashAsync(string keyHash, CancellationToken cancellationToken) =>
        db.Devices.AsNoTracking().SingleOrDefaultAsync(device => device.KeyHash == keyHash, cancellationToken);

    public void Add(Device device) => db.Devices.Add(device);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
