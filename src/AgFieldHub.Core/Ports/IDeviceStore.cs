using AgFieldHub.Core.Domain;

namespace AgFieldHub.Core.Ports;

/// <summary>Why a device with a valid key is refused.</summary>
public enum DeviceRefusal
{
    /// <summary>No member of its farm has an active account.</summary>
    NoActiveMember,

    /// <summary>Its farm is to be deleted (FRM-08).</summary>
    FarmLocked,
}

/// <summary>Stores devices and their API key hashes.</summary>
public interface IDeviceStore
{
    /// <summary>The device with the key, and why it is refused because of its farm, if it is.</summary>
    Task<(Device Device, DeviceRefusal? Farm)?> FindByKeyHashAsync(string keyHash, CancellationToken cancellationToken);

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
