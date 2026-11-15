using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Core.Operations;

public sealed class DeviceOperations(IDeviceStore store, TimeProvider time)
{
    /// <summary>Creates a device with a new API key. The key is returned once; only its hash is stored.</summary>
    public async Task<NewDevice> AddAsync(Guid userId, string name, CancellationToken cancellationToken)
    {
        var key = ApiKey.Generate();
        var now = time.GetUtcNow();
        var device = new Device
        {
            Id = Guid.CreateVersion7(now),
            UserId = userId,
            Name = name,
            KeyHash = ApiKey.Hash(key),
            CreatedAt = now,
        };

        store.Add(device);
        await store.SaveChangesAsync(cancellationToken);
        return new NewDevice(device, key);
    }

    /// <summary>Finds the device that uses the key. Unknown and revoked keys return null.</summary>
    public async Task<Device?> AuthenticateAsync(string key, CancellationToken cancellationToken)
    {
        var device = await store.FindByKeyHashAsync(ApiKey.Hash(key), cancellationToken);
        return device is { RevokedAt: null } ? device : null;
    }
}

public sealed record NewDevice(Device Device, string ApiKey);
