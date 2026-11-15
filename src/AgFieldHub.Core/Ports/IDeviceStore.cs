using AgFieldHub.Core.Domain;

namespace AgFieldHub.Core.Ports;

/// <summary>Stores devices and their API key hashes.</summary>
public interface IDeviceStore
{
    Task<Device?> FindByKeyHashAsync(string keyHash, CancellationToken cancellationToken);

    void Add(Device device);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
