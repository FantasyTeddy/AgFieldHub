namespace AgFieldHub.Core.Ports;

/// <summary>Encrypts secrets that the server must read again, such as the SMTP password, with the keys in the data folder.</summary>
public interface ISecretProtector
{
    string Protect(string secret);

    /// <summary>The secret, or null if it cannot be decrypted, for example after the keys were lost.</summary>
    string? Unprotect(string protectedSecret);
}
