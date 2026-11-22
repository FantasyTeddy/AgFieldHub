using AgFieldHub.Core.Domain;

namespace AgFieldHub.Core.Ports;

/// <summary>The server settings (ADR-0019). Until they are first saved, the defaults apply.</summary>
public interface ISettingsStore
{
    Task<ServerSettings> GetAsync(CancellationToken cancellationToken);

    Task SaveAsync(ServerSettings settings, CancellationToken cancellationToken);
}
