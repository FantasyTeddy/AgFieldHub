using AgFieldHub.Core.Domain;

namespace AgFieldHub.Core.Ports;

/// <summary>Stores devices and their API key hashes.</summary>
public interface IDeviceStore
{
    Task<Device?> FindByKeyHashAsync(string keyHash, CancellationToken cancellationToken);

    /// <summary>The user's devices, oldest first.</summary>
    Task<IReadOnlyList<Device>> ListAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>A device of the user, tracked for changes, or null if the user has no such device.</summary>
    Task<Device?> FindAsync(Guid userId, Guid deviceId, CancellationToken cancellationToken);

    void Add(Device device);

    /// <summary>Records a request of the device, without loading it.</summary>
    Task SetLastSeenAsync(Guid deviceId, DateTimeOffset time, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
