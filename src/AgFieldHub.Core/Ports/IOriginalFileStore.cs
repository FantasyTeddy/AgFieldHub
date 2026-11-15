namespace AgFieldHub.Core.Ports;

/// <summary>Stores the content of originals as files that are only ever added, never changed (ADR-0015).</summary>
public interface IOriginalFileStore
{
    /// <summary>Stores the content under its hash. Content that already exists is not written again.</summary>
    Task StoreAsync(string hash, ReadOnlyMemory<byte> content, CancellationToken cancellationToken);

    Task<byte[]> ReadAsync(string hash, CancellationToken cancellationToken);
}
