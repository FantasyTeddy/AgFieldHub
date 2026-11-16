using AgFieldHub.Connectors.AgShare;
using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;
using AgFieldHub.Formats.AgShareJson;
using AgFieldHub.Storage;

namespace AgFieldHub.Host;

/// <summary>Connects the adapters to the core (ADR-0014).</summary>
internal static class AgFieldHubApplication
{
    /// <summary>The configuration key of the data folder (ADR-0019).</summary>
    public const string DataFolderKey = "AgFieldHub:DataFolder";

    public static WebApplicationBuilder CreateBuilder(string[] args)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = args,
            // Find wwwroot and appsettings.json next to the program, whatever the working directory is.
            ContentRootPath = AppContext.BaseDirectory,
        });

        var services = builder.Services;
        services.AddSingleton(provider => GetDataFolder(provider.GetRequiredService<IConfiguration>()));
        services.AddAgFieldHubStorage();
        services.AddHostedService<StorageInitializer>();

        services.AddIdentityCore<AgFieldHubUser>(options =>
            {
                // ADR-0018: at least 12 characters, no rules about character types.
                options.Password.RequiredLength = 12;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
                options.User.RequireUniqueEmail = true;
            })
            .AddEntityFrameworkStores<AgFieldHubDbContext>();

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<WriteLock>();
        services.AddSingleton<RequestTracker>();
        services.AddSingleton<FormatRegistry>();
        services.AddScoped<StateRebuild>();
        services.AddScoped<FieldOperations>();
        services.AddScoped<DeviceOperations>();

        services.AddSingleton<IFormatReader, AgShareUploadReader>();
        services.AddSingleton<IFormatReader, AgShareBoundaryReader>();
        services.AddSingleton<IFormatReader, AgShareGuidanceLineReader>();
        services.AddSingleton<IFormatWriter, AgShareWriter>();
        services.AddAgShareConnector();

        return builder;
    }

    public static WebApplication Build(string[] args)
    {
        var app = CreateBuilder(args).Build();

        // Developer tool: records AgShare requests when enabled in the Development environment.
        app.UseRequestRecording();

        // The web interface is built into static files in wwwroot (ADR-0013).
        app.UseDefaultFiles();
        app.UseStaticFiles();

        app.UseAuthentication();
        app.UseAuthorization();

        app.MapAgShareApi();

        // Unknown paths of the AgShare-compatible API and the web API return 404, not the web interface (ADR-0017).
        app.Map("/api/{**path}", () => Results.NotFound());
        app.Map("/app/api/{**path}", () => Results.NotFound());

        // All other paths belong to the web interface, which handles its own routes.
        app.MapFallbackToFile("index.html");

        return app;
    }

    /// <summary>The configured data folder, or the folder <c>data</c> next to the program (ADR-0027).</summary>
    private static DataFolder GetDataFolder(IConfiguration configuration)
    {
        var configured = configuration[DataFolderKey];
        var path = string.IsNullOrWhiteSpace(configured) ? "data" : configured;
        return new DataFolder(Path.Combine(AppContext.BaseDirectory, path));
    }

    /// <summary>Prepares the data folder and the database before the server accepts requests.</summary>
    private sealed class StorageInitializer(IServiceProvider services) : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken) => services.InitializeAgFieldHubStorageAsync(cancellationToken);

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
