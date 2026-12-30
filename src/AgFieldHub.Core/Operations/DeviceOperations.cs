using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Core.Operations;

/// <summary>Devices and their API keys (DEV-01 to DEV-05).</summary>
public sealed class DeviceOperations(IDeviceStore store, WriteLock writeLock, FarmWriteLock farmWriteLock, TimeProvider time)
{
    /// <summary>A device name without surrounding white space, or null if it is empty or too long.</summary>
    public static string? NormaliseName(string? name)
    {
        var trimmed = name?.Trim();
        return string.IsNullOrEmpty(trimmed) || trimmed.Length > Device.MaxNameLength ? null : trimmed;
    }

    /// <summary>Creates a device with a new API key. The key is returned once; only its hash is stored.</summary>
    public async Task<NewDevice> AddAsync(FarmAccess access, string name, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(access);
        using var writing = await farmWriteLock.AcquireAsync(access, FarmRole.Owner, cancellationToken);
        return await CreateAsync(access.FarmId, name, cancellationToken);
    }

    /// <summary>As <see cref="AddAsync"/>, for the operator of the server, who needs no rights in the farm.</summary>
    public async Task<NewDevice> AddAsOperatorAsync(Guid farmId, string name, CancellationToken cancellationToken)
    {
        using var writing = await writeLock.AcquireAsync(cancellationToken);
        return await CreateAsync(farmId, name, cancellationToken);
    }

    private async Task<NewDevice> CreateAsync(Guid farmId, string name, CancellationToken cancellationToken)
    {
        var validName = NormaliseName(name) ?? throw new ArgumentException("The device name is empty or too long.", nameof(name));
        var key = ApiKey.Generate();
        var now = time.GetUtcNow();
        var device = new Device
        {
            Id = Guid.CreateVersion7(now),
            FarmId = farmId,
            Name = validName,
            KeyHash = ApiKey.Hash(key),
            CreatedAt = now,
        };

        store.Add(device);
        await store.SaveChangesAsync(cancellationToken);
        return new NewDevice(device, key);
    }

    /// <summary>
    /// Finds the device that uses the key. Unknown and revoked keys have no device. The key of a farm
    /// without a member whose account is active (FRM-01) has none either, and is marked as such: it is a known key, not a guess.
    /// </summary>
    public async Task<KeyCheck> AuthenticateAsync(string key, CancellationToken cancellationToken)
    {
        var found = await store.FindByKeyHashAsync(ApiKey.Hash(key), cancellationToken);
        return found switch
        {
            null => new KeyCheck(null),
            { Device: { RevokedAt: not null } device } => new KeyCheck(null, Refused: device),
            { Farm: { } reason, Device: var device } => new KeyCheck(null, reason, device),
            { Device: var device } => new KeyCheck(device),
        };
    }

    /// <summary>Records that the device made a request with its valid key (DEV-02, DEV-03).</summary>
    public async Task RecordContactAsync(Device device, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        device.LastSeenAt = now;
        using var writing = await writeLock.AcquireAsync(cancellationToken);
        await store.SetLastSeenAsync(device.Id, now, cancellationToken);
    }

    public Task<IReadOnlyList<Device>> ListAsync(Guid farmId, CancellationToken cancellationToken) =>
        store.ListAsync(farmId, cancellationToken);

    public Task<Device?> FindAsync(Guid farmId, Guid deviceId, CancellationToken cancellationToken) =>
        store.FindAsync(farmId, deviceId, cancellationToken);

    /// <summary>Renames a device of the farm. Returns null if the farm has no such device.</summary>
    public async Task<Device?> RenameAsync(FarmAccess access, Guid deviceId, string name, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(access);
        var validName = NormaliseName(name) ?? throw new ArgumentException("The device name is empty or too long.", nameof(name));
        using var writing = await farmWriteLock.AcquireAsync(access, FarmRole.Owner, cancellationToken);
        var device = await store.FindAsync(access.FarmId, deviceId, cancellationToken);
        if (device is null)
        {
            return null;
        }

        device.Name = validName;
        await store.SaveChangesAsync(cancellationToken);
        return device;
    }

    /// <summary>Revokes the device's key, so that its requests are rejected (DEV-01). Returns null if there is no such device.</summary>
    public async Task<Device?> RevokeAsync(FarmAccess access, Guid deviceId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(access);
        using var writing = await farmWriteLock.AcquireAsync(access, FarmRole.Owner, cancellationToken);
        var device = await store.FindAsync(access.FarmId, deviceId, cancellationToken);
        if (device is null)
        {
            return null;
        }

        device.RevokedAt ??= time.GetUtcNow();
        await store.SaveChangesAsync(cancellationToken);
        return device;
    }

    /// <summary>The farm's devices that cannot be deleted, because the history refers to them (DEV-01).</summary>
    public Task<IReadOnlySet<Guid>> ListInHistoryAsync(Guid farmId, CancellationToken cancellationToken) =>
        store.ListInHistoryAsync(farmId, cancellationToken);

    /// <summary>
    /// Deletes a device that never sent anything, for example one created by mistake (DEV-01). Its key stops working at once.
    /// Any other device stays, because the history names it.
    /// </summary>
    public async Task<DeviceDeletion> DeleteAsync(FarmAccess access, Guid deviceId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(access);
        // Uploads take the same lock, so none can arrive between the check and the deletion.
        using var writing = await farmWriteLock.AcquireAsync(access, FarmRole.Owner, cancellationToken);
        var device = await store.FindAsync(access.FarmId, deviceId, cancellationToken);
        if (device is null)
        {
            return DeviceDeletion.NotFound;
        }

        if ((await store.ListInHistoryAsync(access.FarmId, cancellationToken)).Contains(deviceId))
        {
            return DeviceDeletion.InHistory;
        }

        store.Remove(device);
        await store.SaveChangesAsync(cancellationToken);
        return DeviceDeletion.Deleted;
    }

    /// <summary>
    /// Gives the device a new key, for example when its key was lost (DEV-05). The old key stops working at once. The device
    /// keeps its history, so the server still knows what it holds of each field. A revoked device becomes valid again.
    /// </summary>
    public async Task<NewDevice?> ReplaceKeyAsync(FarmAccess access, Guid deviceId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(access);
        using var writing = await farmWriteLock.AcquireAsync(access, FarmRole.Owner, cancellationToken);
        var device = await store.FindAsync(access.FarmId, deviceId, cancellationToken);
        if (device is null)
        {
            return null;
        }

        var key = ApiKey.Generate();
        device.KeyHash = ApiKey.Hash(key);
        device.RevokedAt = null;
        await store.SaveChangesAsync(cancellationToken);
        return new NewDevice(device, key);
    }
}

/// <summary>The result of deleting a device.</summary>
public enum DeviceDeletion
{
    Deleted,

    /// <summary>The farm has no such device.</summary>
    NotFound,

    /// <summary>The device sent something, so the history refers to it; nothing was deleted.</summary>
    InHistory,
}

public sealed record NewDevice(Device Device, string ApiKey);

/// <summary>
/// The result of checking an API key: the device, or none, and why a known key is refused because of its farm.
/// <paramref name="Refused"/> is the device whose key is known but not valid, only for the log.
/// </summary>
public sealed record KeyCheck(Device? Device, DeviceRefusal? Farm = null, Device? Refused = null);
