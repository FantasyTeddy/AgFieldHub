using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using AgFieldHub.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;

namespace AgFieldHub.Host.Tests;

/// <summary>HTTPS with the operator's own certificate (OPS-07).</summary>
public sealed class CertificateTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("agfieldhub-certificate-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Theory]
    [InlineData(null)]
    [InlineData("farm.key")]
    [InlineData("farm.pem")]
    [Requirement("OPS-07")]
    public async Task A_renewed_certificate_is_used_without_a_restart(string? replacedLast)
    {
        var first = WriteCertificate("farm");
        await using (var app = AgFieldHubApplication.Build(
        [
            "--urls", "https://127.0.0.1:0",
            "--Kestrel:Certificates:Default:Path", PathOf("farm.pem"),
            "--Kestrel:Certificates:Default:KeyPath", PathOf("farm.key"),
            "--AgFieldHub:DataFolder", PathOf("data"),
        ]))
        {
            await app.StartAsync(TestContext.Current.CancellationToken);
            Assert.Equal(first, await ServedCertificateAsync(new Uri(app.Urls.Single())));

            string second;
            if (replacedLast is null)
            {
                second = WriteCertificate("farm");
            }
            else
            {
                second = WriteCertificate("new");
                var other = replacedLast == "farm.key" ? "pem" : "key";
                File.Copy(PathOf($"new.{other}"), PathOf($"farm.{other}"), overwrite: true);
                // Longer than the web server and the check for renewals wait.
                await Task.Delay(TimeSpan.FromSeconds(7), TestContext.Current.CancellationToken);
                Assert.Equal(first, await ServedCertificateAsync(new Uri(app.Urls.Single())));
                File.Copy(PathOf($"new{Path.GetExtension(replacedLast)}"), PathOf(replacedLast), overwrite: true);
            }

            var end = DateTime.UtcNow.AddSeconds(30);
            string? served;
            do
            {
                await Task.Delay(250, TestContext.Current.CancellationToken);
                // The port is a new one, because the test lets the system choose it.
                served = app.Urls.Count == 1 ? await ServedCertificateAsync(new Uri(app.Urls.Single())) : null;
            }
            while (served != second && DateTime.UtcNow < end);

            Assert.Equal(second, served);
            await app.StopAsync(TestContext.Current.CancellationToken);
        }

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
    }

    [Theory]
    [InlineData("farm.pem", "farm.key", null, null)]
    [InlineData("farm.pfx", null, "secret", null)]
    [InlineData("missing.pem", "farm.key", null, "missing.pem does not exist")]
    [InlineData("farm.pem", "missing.key", null, "missing.key does not exist")]
    [InlineData("farm.pem", "other.key", null, "belong together")]
    [InlineData("farm.key", "farm.pem", null, "belong together")]
    [InlineData("farm.pem", null, null, "contains no private key")]
    [InlineData("farm.pfx", null, "wrong", "must be its password")]
    [InlineData("farm.pfx", null, null, "must be its password")]
    public void A_certificate_that_cannot_be_used_is_explained(string path, string? key, string? password, string? expected)
    {
        WriteCertificate("farm");
        WriteCertificate("other");

        var problem = FindProblem(new()
        {
            ["Urls"] = "https://*:443",
            ["Kestrel:Certificates:Default:Path"] = path,
            ["Kestrel:Certificates:Default:KeyPath"] = key,
            ["Kestrel:Certificates:Default:Password"] = password,
        });

        if (expected is null)
        {
            Assert.Null(problem);
        }
        else
        {
            Assert.Contains(expected, problem, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("Urls", "https://*:443", true)]
    [InlineData("Urls", "http://*:80;https://*:443", true)]
    [InlineData("HTTPS_PORTS", "443", true)]
    [InlineData("Kestrel:Endpoints:Web:Url", "https://*:443", true)]
    [InlineData("Urls", "http://*:5080", false)]
    public void An_address_with_HTTPS_needs_a_certificate(string key, string address, bool needed)
    {
        var problem = FindProblem(new() { [key] = address });

        Assert.Equal(needed, problem?.Contains("needs a certificate", StringComparison.Ordinal) ?? false);
    }

    [Fact]
    public void The_certificate_of_an_address_is_checked_too()
    {
        var problem = FindProblem(new()
        {
            ["Kestrel:Endpoints:Web:Url"] = "https://*:443",
            ["Kestrel:Endpoints:Web:Certificate:Path"] = "missing.pfx",
        });

        Assert.Contains("missing.pfx does not exist", problem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_server_does_not_start_with_a_wrong_certificate()
    {
        await using var app = AgFieldHubApplication.Build(
        [
            "--urls", "https://127.0.0.1:0",
            "--Kestrel:Certificates:Default:Path", PathOf("missing.pem"),
            "--AgFieldHub:DataFolder", PathOf("data"),
        ]);

        await Assert.ThrowsAsync<CertificateException>(() => app.StartAsync(TestContext.Current.CancellationToken));

        Assert.False(File.Exists(PathOf("data/agfieldhub.db")));
    }

    [Theory]
    [InlineData("--urls", "http://127.0.0.1:0")]
    [InlineData("--Kestrel:Endpoints:Web:Url", "http://127.0.0.1:0")]
    public async Task Without_HTTPS_the_certificate_is_ignored(string option, string address)
    {
        await using (var app = AgFieldHubApplication.Build(
        [
            option, address,
            "--Kestrel:Certificates:Default:Path", PathOf("missing.pem"),
            "--AgFieldHub:DataFolder", PathOf("data"),
        ]))
        {
            await app.StartAsync(TestContext.Current.CancellationToken);
            Assert.StartsWith("http://127.0.0.1:", app.Urls.Single(), StringComparison.Ordinal);
            await app.StopAsync(TestContext.Current.CancellationToken);
        }

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
    }

    private string? FindProblem(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationManager();
        configuration.AddInMemoryCollection(settings);
        configuration.PrepareHttps();
        return new CertificateCheck(configuration, new HostingEnvironment
        {
            EnvironmentName = Environments.Production,
            ContentRootPath = _folder,
            ContentRootFileProvider = new NullFileProvider(),
        }).FindProblem();
    }

    private string PathOf(string file) => Path.Combine(_folder, file);

    /// <summary>Writes a new certificate as PEM and PFX files, and returns its thumbprint.</summary>
    private string WriteCertificate(string name)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=fields.example.com", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        File.WriteAllText(PathOf($"{name}.pem"), certificate.ExportCertificatePem());
        File.WriteAllText(PathOf($"{name}.key"), key.ExportPkcs8PrivateKeyPem());
        File.WriteAllBytes(PathOf($"{name}.pfx"), certificate.Export(X509ContentType.Pfx, "secret"));
        return certificate.Thumbprint;
    }

    private static async Task<string?> ServedCertificateAsync(Uri address)
    {
        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Loopback, address.Port, TestContext.Current.CancellationToken);
            // The test compares the certificate itself, which no authority has signed.
            string? served = null;
            await using var stream = new SslStream(
                client.GetStream(), false, (_, certificate, _, _) => (served = certificate?.GetCertHashString()) is not null);
            await stream.AuthenticateAsClientAsync("fields.example.com");
            return served;
        }
        catch (Exception exception) when (exception is IOException or SocketException)
        {
            // While the server changes the certificate.
            return null;
        }
    }
}
