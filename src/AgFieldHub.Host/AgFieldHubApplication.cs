using System.Net;
using AgFieldHub.Connectors.AgShare;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;
using AgFieldHub.Formats.AgShareJson;
using AgFieldHub.Formats.Shapefile;
using AgFieldHub.Storage;
using AgFieldHub.Storage.Maintenance;
using AgFieldHub.Storage.Passwords;
using AgFieldHub.WebApi;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.Internal;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;

namespace AgFieldHub.Host;

/// <summary>Connects the adapters to the core (ADR-0014).</summary>
internal static class AgFieldHubApplication
{
    /// <summary>The configuration key of the data folder (ADR-0019).</summary>
    public const string DataFolderKey = "AgFieldHub:DataFolder";

    /// <summary>
    /// The configuration key of the trusted reverse proxies: a list of IP addresses and networks, such as
    /// <c>172.16.0.0/12</c>. Only for requests from there is the client's address taken from <c>X-Forwarded-For</c> and the protocol from <c>X-Forwarded-Proto</c>.
    /// </summary>
    public const string TrustedProxiesKey = "AgFieldHub:TrustedProxies";

    public static WebApplicationBuilder CreateBuilder(string[] args)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = args,
            // Find wwwroot and appsettings.json next to the program, whatever the working directory is.
            ContentRootPath = AppContext.BaseDirectory,
        });

        builder.Configuration.AddSettingsFile(AppContext.BaseDirectory);
        if (!StartSettings.HasAddress(builder.Configuration))
        {
            builder.WebHost.UseUrls(StartSettings.DefaultAddress);
        }

        builder.Configuration.PrepareHttps();

        var services = builder.Services;

        if (!IsOpenApiGeneration)
        {
            services.AddHostedService<StartLog>();
        }

        // Before all services that change something, so that nothing has happened yet when the certificate is wrong.
        services.AddHostedService<CertificateCheck>();
        services.AddHostedService<CertificateRenewal>();

        // Only take effect when Windows or systemd starts the program as a service (OPS-01).
        services.AddWindowsService(options => options.ServiceName = "AgFieldHub");
        services.AddSystemd();
        services.AddSingleton(provider => GetDataFolder(provider.GetRequiredService<IConfiguration>()));
        services.AddAgFieldHubStorage();
        services.AddHostedService<StorageInitializer>();
        if (!IsOpenApiGeneration)
        {
            // Runs after the storage is ready: hosted services start in the order they are added.
            services.AddHostedService<FirstStart>();
            services.AddHostedService<CheckpointService>();
            services.AddHostedService<MaintenanceService>();
            services.AddHostedService(provider => provider.GetRequiredService<UpdateChecker>());
        }

        services.AddIdentityCore<AgFieldHubUser>(options =>
            {
                // ADR-0018: at least 12 characters, no rules about character types.
                options.Password.RequiredLength = 12;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
                options.User.RequireUniqueEmail = true;

                // Repeated failed logins lock the account for a while (NFR-10). Failures are also slowed down per address.
                options.Lockout.MaxFailedAccessAttempts = 10;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
            })
            .AddEntityFrameworkStores<AgFieldHubDbContext>()
            // Password reset links (ACC-05): signed with the keys in the data folder, valid for 24 hours, and bound to the
            // password, so that a link works only until the password changes.
            .AddDefaultTokenProviders()
            .AddPasswordValidator<CommonPasswordValidator>();

        services.Configure<DataProtectionTokenProviderOptions>(options => options.TokenLifespan = IAccountStore.PasswordResetLifetime);
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<WriteLock>();
        services.AddSingleton<FailureThrottle>();
        services.AddSingleton<LoginThrottle>();
        services.AddSingleton<RequestTracker>();
        services.AddSingleton<FormatRegistry>();
        services.AddScoped<StateRebuild>();
        services.AddScoped<FieldOperations>();
        services.AddScoped<FarmWriteLock>();
        services.AddScoped<DeviceOperations>();
        services.AddScoped<AccountAdministration>();
        services.AddScoped<ServerSetup>();
        services.AddScoped<Invitations>();
        services.AddScoped<FarmInvitations>();
        services.AddSingleton<InvitationMailLimit>();
        services.AddSingleton<DeletionMailLimit>();
        services.AddScoped<Registration>();
        services.AddScoped<EmailSetup>();
        services.AddScoped<ServerAddress>();
        services.AddScoped<ServerLanguage>();
        services.AddSingleton<IEmailSender, MailKitEmailSender>();
        services.AddSingleton<ISecretProtector, DataProtectionSecretProtector>();
        services.AddSingleton<ILogFiles, LogFiles>();
        services.AddScoped<LogRetention>();
        services.AddScoped<SiteTexts>();
        services.AddScoped<AccountDeletion>();
        if (!IsOpenApiGeneration)
        {
            // The log files (NFR-12), next to the console; the "Logging" settings decide what both receive.
            services.AddSingleton<ILoggerProvider, LogFileProvider>();
        }

        services.AddSingleton<BackupRunner>();
        services.AddSingleton<IBackups>(provider => provider.GetRequiredService<BackupRunner>());
        services.AddSingleton(provider => new ServerInfo(
            ShortVersion(BackupFile.ProgramVersion), provider.GetRequiredService<DataFolder>().Path));
        services.AddSingleton<IReleaseSource, GitHubReleaseSource>();
        services.AddSingleton<UpdateChecker>();
        services.AddSingleton<IUpdateCheck>(provider => provider.GetRequiredService<UpdateChecker>());
        services.AddSingleton<BackgroundMailer>();
        services.AddSingleton<IBackgroundMailer>(provider => provider.GetRequiredService<BackgroundMailer>());
        services.AddHostedService(provider => provider.GetRequiredService<BackgroundMailer>());
        services.AddScoped<FieldViews>();
        services.AddSingleton<DuplicateCache>();
        services.AddSingleton<AreaCache>();
        services.AddScoped<FarmOperations>();
        services.AddScoped<FarmDeletion>();
        services.AddScoped<FieldUserOperations>();
        services.AddScoped<FieldImport>();
        services.AddSingleton<ImportTurn>();

        services.AddSingleton<IFormatReader, AgShareUploadReader>();
        services.AddSingleton<IFormatReader, AgShareBoundaryReader>();
        services.AddSingleton<IFormatReader, AgShareGuidanceLineReader>();
        services.AddSingleton<IFormatWriter, AgShareWriter>();
        services.AddSingleton<IImportReader, ShapefileReader>();
        services.AddAgShareConnector();
        services.AddAgFieldHubWebApi();

        // Keys that protect session and antiforgery cookies are kept in the data folder, so they survive restarts.
        services.AddDataProtection().SetApplicationName("AgFieldHub");
        services.AddSingleton<IKeyManager>(provider => new XmlKeyManager(
            provider.GetRequiredService<IOptions<KeyManagementOptions>>(),
            provider.GetRequiredService<IActivator>(),
            new KeyManagerLoggers(provider.GetRequiredService<ILoggerFactory>())));
        services.AddOptions<KeyManagementOptions>()
            .Configure<DataFolder, ILoggerFactory>((options, folder, loggers) =>
                options.XmlRepository = new FileSystemXmlRepository(new DirectoryInfo(folder.KeysFolder), loggers));

        services.AddOptions<ForwardedHeadersOptions>().Configure<IConfiguration>(ConfigureTrustedProxies);

        // The OpenAPI description of the web API, from which the web interface's types are generated (ADR-0017).
        // The build writes it to frontend/src/api/openapi.json.
        services.AddOpenApi(options =>
        {
            options.ShouldInclude = description =>
                description.RelativePath?.StartsWith(WebApiEndpoints.PathPrefix[1..], StringComparison.Ordinal) == true;
            options.AddDocumentTransformer((document, _, _) =>
            {
                document.Info.Title = "AgFieldHub web API";
                document.Info.Version = "1";
                return Task.CompletedTask;
            });

            // The check of the farm reads its id from the address, not the single endpoints, so it has to be described here.
            options.AddOperationTransformer((operation, context, _) =>
            {
                if (context.Description.RelativePath?.Contains("{farmId", StringComparison.Ordinal) == true)
                {
                    operation.Parameters ??= [];
                    operation.Parameters.Insert(0, new OpenApiParameter
                    {
                        Name = "farmId",
                        In = ParameterLocation.Path,
                        Required = true,
                        Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = "uuid" },
                    });
                }

                return Task.CompletedTask;
            });

            // Descriptions come from documentation comments, whose line breaks depend on how the source was checked out.
            // They are written with a line feed everywhere, so that the committed description is the same on every platform.
            options.AddSchemaTransformer((schema, _, _) =>
            {
                if (schema.Description is { } text)
                {
                    schema.Description = text.ReplaceLineEndings("\n");
                }

                return Task.CompletedTask;
            });
        });

        return builder;
    }

    public static WebApplication Build(string[] args)
    {
        var app = CreateBuilder(args).Build();

        // Developer tool: records AgShare requests when enabled in the Development environment.
        app.UseRequestRecording();

        // Behind a reverse proxy, the client's address is the one the proxy reports, for example for slowing down failed
        // logins per address (NFR-10). Without trusted proxies, the forwarding headers are ignored.
        var trusted = app.Services.GetRequiredService<IOptions<ForwardedHeadersOptions>>().Value;
        if (trusted.KnownProxies.Count + trusted.KnownIPNetworks.Count > 0)
        {
            app.UseForwardedHeaders();
        }
        else
        {
            app.WarnAboutUntrustedProxies();
        }

        // Knows the client's address by now, and sees the answers to requests that are refused below.
        app.UseRejectedRequestLog();

        app.UseSecurityHeaders();

        // The web interface is built into static files in wwwroot (ADR-0013).
        app.UseDefaultFiles();
        app.UseStaticFiles();

        // Knows by now whether the client uses HTTPS, also behind a trusted proxy.
        app.UseSchemeCookies();
        app.UseAuthentication();
        app.UseAuthorization();

        app.MapAgShareApi();
        app.MapAgFieldHubWebApi();

        // Unknown paths of the AgShare-compatible API and the web API return 404, not the web interface (ADR-0017).
        app.Map("/api/{**path}", () => Results.NotFound());
        app.Map("/app/api/{**path}", () => Results.NotFound());

        // All other paths belong to the web interface, which handles its own routes.
        app.MapFallbackToFile("index.html");

        return app;
    }

    /// <summary>Trusts only the configured proxies; by default, ASP.NET Core would trust the local computer.</summary>
    private static void ConfigureTrustedProxies(ForwardedHeadersOptions options, IConfiguration configuration)
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.KnownProxies.Clear();
        options.KnownIPNetworks.Clear();
        var section = configuration.GetSection(TrustedProxiesKey);
        // A single address may be written without a list, for example in an environment variable.
        foreach (var value in string.IsNullOrEmpty(section.Value) ? section.Get<string[]>() ?? [] : [section.Value])
        {
            if (IPAddress.TryParse(value, out var address))
            {
                options.KnownProxies.Add(address);
            }
            else if (System.Net.IPNetwork.TryParse(value, out var network))
            {
                options.KnownIPNetworks.Add(network);
            }
            else
            {
                throw new SettingsException(
                    $"{TrustedProxiesKey} contains \"{value}\", which is neither an IP address nor a network such as 172.16.0.0/12.");
            }
        }
    }

    /// <summary>The version with the commit it was built from shortened to 7 characters, as Git shows it.</summary>
    internal static string ShortVersion(string version) =>
        version.IndexOf('+', StringComparison.Ordinal) is var plus and >= 0 && version.Length > plus + 8
            ? version[..(plus + 8)]
            : version;

    /// <summary>The configured data folder, or the folder <c>data</c> next to the program (ADR-0027).</summary>
    private static DataFolder GetDataFolder(IConfiguration configuration)
    {
        var configured = configuration[DataFolderKey];
        var path = string.IsNullOrWhiteSpace(configured) ? "data" : configured;
        return new DataFolder(Path.Combine(AppContext.BaseDirectory, path));
    }

    /// <summary>
    /// Whether the build runs the program only to write the OpenAPI description. The data folder is then left alone.
    /// </summary>
    private static bool IsOpenApiGeneration =>
        System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name == "GetDocument.Insider";

    /// <summary>Prepares the data folder and the database before the server accepts requests.</summary>
    private sealed class StorageInitializer(IServiceProvider services) : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken)
        {
            if (IsOpenApiGeneration)
            {
                return Task.CompletedTask;
            }

            // The server holds the instance lock while it runs: no second server and no command migrates its database.
            if (!services.GetRequiredService<InstanceLock>().TryAcquire())
            {
                throw new StorageStartException(
                    $"Another AgFieldHub is already running with the data folder {services.GetRequiredService<DataFolder>().Path}.");
            }

            return services.InitializeAgFieldHubStorageAsync(cancellationToken);
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
