using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace AgFieldHub.Host;

/// <summary>
/// Checks the operator's certificate before the web server uses it (OPS-07), because the web server's own errors do not say
/// which file or setting is wrong.
/// </summary>
internal sealed class CertificateCheck(IConfiguration configuration, IHostEnvironment environment) : IHostedService
{
    private const string DefaultCertificate = "Kestrel:Certificates:Default";

    public Task StartAsync(CancellationToken cancellationToken) =>
        FindProblem() is { } problem ? throw new CertificateException(problem) : Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>What is wrong with the certificates, in a sentence for the operator, or null.</summary>
    public string? FindProblem()
    {
        var common = configuration.GetSection(DefaultCertificate);
        foreach (var endpoint in configuration.GetSection("Kestrel:Endpoints").GetChildren())
        {
            var own = endpoint.GetSection("Certificate");
            if (own.Exists())
            {
                if (FindProblem(own) is { } problem)
                {
                    return problem;
                }
            }
            else if (endpoint["Url"] is { } url && url.StartsWith("https:", StringComparison.OrdinalIgnoreCase)
                && !common.Exists() && !endpoint.GetSection("Sni").Exists()
                && !environment.IsDevelopment()) // .NET's certificate for developers
            {
                return $"The address {url} needs a certificate. Set it with \"configure --certificate <file> --certificate-key <file>\", "
                    + $"or {DefaultCertificate} in {StartSettings.FileName}.";
            }
        }

        return FindProblem(common);
    }

    private string? FindProblem(IConfigurationSection certificate)
    {
        // Without a path, the certificate comes from the certificate store of the operating system.
        if (certificate["Path"] is not { Length: > 0 } configuredPath)
        {
            return null;
        }

        var path = Path.Combine(environment.ContentRootPath, configuredPath);
        var keyPath = certificate["KeyPath"] is { Length: > 0 } configuredKey
            ? Path.Combine(environment.ContentRootPath, configuredKey)
            : null;
        return FindReadingProblem(path)
            ?? (keyPath is null ? null : FindReadingProblem(keyPath))
            ?? FindContentProblem(path, keyPath, certificate["Password"], certificate.Path);
    }

    private static string? FindReadingProblem(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            return null;
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return $"The certificate file {path} does not exist.";
        }
        catch (UnauthorizedAccessException)
        {
            return $"The account \"{Environment.UserName}\", which AgFieldHub runs under, may not read the certificate file {path}.";
        }
        catch (IOException exception)
        {
            return $"The certificate file {path} cannot be read: {exception.Message}";
        }
    }

    private static string? FindContentProblem(string path, string? keyPath, string? password, string setting)
    {
        try
        {
            if (keyPath is not null)
            {
                using var pair = string.IsNullOrEmpty(password)
                    ? X509Certificate2.CreateFromPemFile(path, keyPath)
                    : X509Certificate2.CreateFromEncryptedPemFile(path, password, keyPath);
                return null;
            }

            if (X509Certificate2.GetCertContentType(path) is X509ContentType.Cert)
            {
                return $"The certificate file {path} contains no private key. Set the file of the key with "
                    + $"\"configure --certificate <file> --certificate-key <file>\", or {setting}:KeyPath in {StartSettings.FileName}.";
            }

            using var archive = X509CertificateLoader.LoadPkcs12FromFile(path, password);
            return archive.HasPrivateKey ? null : $"The certificate file {path} contains no private key.";
        }
        catch (Exception exception) when (exception is CryptographicException or ArgumentException)
        {
            return keyPath is not null
                ? $"The certificate file {path} and the key file {keyPath} cannot be used. Both must be PEM files and belong together; "
                    + $"an encrypted key needs its password in {setting}:Password."
                : $"The certificate file {path} cannot be opened. It must be a PFX file, and {setting}:Password must be its password.";
        }
    }
}

/// <summary>The certificate cannot be used; the message says why.</summary>
internal sealed class CertificateException(string message) : Exception(message);
