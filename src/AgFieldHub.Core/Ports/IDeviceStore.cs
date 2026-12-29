using AgFieldHub.Core.Domain;

namespace AgFieldHub.Core.Ports;

/// <summary>Stores devices and their API key hashes.</summary>
public interface IDeviceStore
{
    /// <summary>The device with the key, and whether an admin disabled the account it belongs to.</summary>
    Task<(Device Device, bool OwnerDisabled)?> FindByKeyHashAsync(string keyHash, CancellationToken cancellationToken);

    /// <summary>The user's devices, oldest first.</summary>
    Task<IReadOnlyList<Device>> ListAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>A device of the user, tracked for changes, or null if the user has no such device.</summary>
    Task<Device?> FindAsync(Guid userId, Guid deviceId, CancellationToken cancellationToken);

    void Add(Device device);

    /// <summary>Removes the device with what it read. The database refuses it while the history refers to the device.</summary>
    void Remove(Device device);

    /// <summary>The user's devices that sent something the history still has: those cannot be deleted (DEV-01).</summary>
    Task<IReadOnlySet<Guid>> ListInHistoryAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Records a request of the device, without loading it. A power loss within the next seconds can undo it.</summary>
    Task SetLastSeenAsync(Guid deviceId, DateTimeOffset time, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
