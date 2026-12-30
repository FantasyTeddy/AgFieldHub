using AgFieldHub.Core.Domain;

namespace AgFieldHub.Core.Ports;

/// <summary>Stores devices and their API key hashes.</summary>
public interface IDeviceStore
{
    /// <summary>The device with the key, and whether its farm has no member with an active account.</summary>
    Task<(Device Device, bool FarmInactive)?> FindByKeyHashAsync(string keyHash, CancellationToken cancellationToken);

    /// <summary>The farm's devices, oldest first.</summary>
    Task<IReadOnlyList<Device>> ListAsync(Guid farmId, CancellationToken cancellationToken);

    /// <summary>A device of the farm, tracked for changes, or null if the farm has no such device.</summary>
    Task<Device?> FindAsync(Guid farmId, Guid deviceId, CancellationToken cancellationToken);

    void Add(Device device);

    /// <summary>Removes the device with what it read. The database refuses it while the history refers to the device.</summary>
    void Remove(Device device);

    /// <summary>The farm's devices that sent something the history still has: those cannot be deleted (DEV-01).</summary>
    Task<IReadOnlySet<Guid>> ListInHistoryAsync(Guid farmId, CancellationToken cancellationToken);

    /// <summary>Records a request of the device, without loading it. A power loss within the next seconds can undo it.</summary>
    Task SetLastSeenAsync(Guid deviceId, DateTimeOffset time, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
