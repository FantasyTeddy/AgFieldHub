using AgFieldHub.Core.Ports;

namespace AgFieldHub.Storage;

/// <summary>
/// Stores originals as files named by their hash, for example <c>originals/ab/cd/abcd…</c>. Files are written once
/// and never changed (ADR-0015).
/// </summary>
public sealed class OriginalFileStore(DataFolder dataFolder) : IOriginalFileStore
{
    public async Task StoreAsync(string hash, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        var path = GetPath(hash);

        // A complete file already exists. A file of the wrong size can only be left over from a failure, for example
        // a power loss, and is replaced.
        if (File.Exists(path) && new FileInfo(path).Length == content.Length)
        {
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        // Write to a temporary file and flush it to the disk before giving it its final name, so that a file under the
        // final name is always complete, also after a power loss. The database records the original only afterwards.
        var temporaryPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var stream = new FileStream(
                temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 4096, FileOptions.Asynchronous))
            {
                await stream.WriteAsync(content, cancellationToken);
                stream.Flush(flushToDisk: true);
            }

            // Another operation may have stored the same content at the same time; replacing it changes nothing.
            File.Move(temporaryPath, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }

    public Task<byte[]> ReadAsync(string hash, CancellationToken cancellationToken) =>
        File.ReadAllBytesAsync(GetPath(hash), cancellationToken);

    private string GetPath(string hash)
    {
        if (hash.Length < 4 || !hash.All(char.IsAsciiHexDigitLower))
        {
            throw new ArgumentException("The hash must be lower-case hexadecimal.", nameof(hash));
        }

        return Path.Combine(dataFolder.OriginalsFolder, hash[..2], hash[2..4], hash);
    }
}
