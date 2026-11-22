using System.Security.Cryptography;
using AgFieldHub.Core.Ports;
using Microsoft.AspNetCore.DataProtection;

namespace AgFieldHub.Host;

/// <summary>Encrypts secrets with ASP.NET Core data protection, whose keys are in the data folder and in backups.</summary>
internal sealed class DataProtectionSecretProtector(IDataProtectionProvider provider) : ISecretProtector
{
    private readonly IDataProtector _protector = provider.CreateProtector("AgFieldHub.ServerSettings.Secrets");

    public string Protect(string secret) => _protector.Protect(secret);

    public string? Unprotect(string protectedSecret)
    {
        try
        {
            return _protector.Unprotect(protectedSecret);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
