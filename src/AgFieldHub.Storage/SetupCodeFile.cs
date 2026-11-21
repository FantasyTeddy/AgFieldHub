using System.Security.Cryptography;
using System.Text;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Storage;

/// <summary>
/// The set-up code in the file <c>setup-code.txt</c> in the data folder (ACC-01, architecture section 6.1). Four groups of
/// four letters and digits that cannot be mistaken for each other, for example <c>K7QM-3XWD-9PHT-R2NC</c>: about 79 bits.
/// </summary>
public sealed class SetupCodeFile(DataFolder dataFolder) : ISetupCodeStore
{
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    private readonly Lock _gate = new();

    public string Location => Path.Combine(dataFolder.Path, "setup-code.txt");

    public string GetOrCreate()
    {
        lock (_gate)
        {
            if (Read() is { } existing)
            {
                return existing;
            }

            var code = string.Join("-", Enumerable.Range(0, 4).Select(_ => RandomNumberGenerator.GetString(Alphabet, 4)));
            Directory.CreateDirectory(dataFolder.Path);
            File.WriteAllText(Location, code + Environment.NewLine);
            return code;
        }
    }

    public bool Matches(string? code)
    {
        if (Read() is not { } expected || code is null)
        {
            return false;
        }

        // Compared in constant time, so that the time of the answer tells nothing about the code.
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Normalize(expected)), Encoding.ASCII.GetBytes(Normalize(code)));
    }

    public void Delete()
    {
        lock (_gate)
        {
            File.Delete(Location);
        }
    }

    private string? Read()
    {
        try
        {
            var text = File.ReadAllText(Location).Trim();
            return text.Length == 0 ? null : text;
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    private static string Normalize(string code) =>
        new([.. code.ToUpperInvariant().Where(character => character is not (' ' or '-')).Where(char.IsAscii)]);
}
