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
        if (File.Exists(path))
        {
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        // Write to a temporary file first, so that a file under the final name is always complete.
        var temporaryPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllBytesAsync(temporaryPath, content, cancellationToken);
            try
            {
                File.Move(temporaryPath, path, overwrite: false);
            }
            catch (IOException) when (File.Exists(path))
            {
                // Stored at the same time by another operation; the content is identical.
            }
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
