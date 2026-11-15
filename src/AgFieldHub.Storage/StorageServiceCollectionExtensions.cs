using AgFieldHub.Core.Ports;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Storage;

public static class StorageServiceCollectionExtensions
{
    /// <summary>Registers the database and the file store in the given data folder.</summary>
    public static IServiceCollection AddAgFieldHubStorage(this IServiceCollection services, DataFolder dataFolder)
    {
        services.AddSingleton(dataFolder);
        services.AddDbContext<AgFieldHubDbContext>(options => options.UseSqlite($"Data Source={dataFolder.DatabaseFile}"));
        services.AddScoped<IFieldStore, EfFieldStore>();
        services.AddScoped<IDeviceStore, EfDeviceStore>();
        services.AddSingleton<IOriginalFileStore, OriginalFileStore>();
        return services;
    }

    /// <summary>Creates the data folder and brings the database up to date.</summary>
    public static async Task InitializeAgFieldHubStorageAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        services.GetRequiredService<DataFolder>().Create();

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
        await db.Database.MigrateAsync(cancellationToken);

        // Write-ahead logging lets reads continue while a write is in progress. The setting is stored in the database.
        await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;", cancellationToken);
    }
}
