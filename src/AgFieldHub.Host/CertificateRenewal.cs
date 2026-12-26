namespace AgFieldHub.Host;

/// <summary>
/// Makes the web server use a renewed certificate whose key was replaced last (OPS-07). The web server only watches the file
/// of the certificate: it finds the old key then, keeps the old certificate, and does not try again.
/// </summary>
internal sealed class CertificateRenewal(IConfiguration configuration, IHostEnvironment environment) : BackgroundService
{
    /// <summary>A setting without a meaning. Its change shows the web server that the address has changed.</summary>
    private const string Renewal = "Renewal";

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var keys = KeyFiles();
        if (keys.Count == 0)
        {
            return;
        }

        var used = WriteTimes(keys);
        using var timer = new PeriodicTimer(Interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            // Until the new certificate is there too, the web server could only fail.
            var current = WriteTimes(keys);
            if (current == used || new CertificateCheck(configuration, environment).FindProblem() is not null)
            {
                continue;
            }

            used = current;
            foreach (var endpoint in configuration.GetSection("Kestrel:Endpoints").GetChildren())
            {
                endpoint[Renewal] = current;
            }

            ((IConfigurationRoot)configuration).Reload();
        }
    }

    private List<string> KeyFiles() =>
    [
        .. configuration.GetSection("Kestrel:Endpoints").GetChildren().Select(endpoint => endpoint.GetSection("Certificate"))
            .Append(configuration.GetSection("Kestrel:Certificates:Default"))
            .Where(certificate => certificate["Path"] is { Length: > 0 })
            .Select(certificate => certificate["KeyPath"]).OfType<string>().Where(path => path.Length > 0)
            .Select(path => Path.Combine(environment.ContentRootPath, path)),
    ];

    private static string WriteTimes(IEnumerable<string> files) =>
        string.Join(' ', files.Select(file => File.GetLastWriteTimeUtc(file).Ticks));
}
