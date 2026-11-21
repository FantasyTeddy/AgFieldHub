using AgFieldHub.Core.Ports;
using AgFieldHub.Storage.Maintenance;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Storage;

public static class StorageServiceCollectionExtensions
{
    /// <summary>
    /// Registers the database and the file store. They are kept in the <see cref="DataFolder"/>, which the caller
    /// registers.
    /// </summary>
    public static IServiceCollection AddAgFieldHubStorage(this IServiceCollection services)
    {
        services.AddDbContext<AgFieldHubDbContext>((provider, options) =>
            options
                .UseSqlite(new SqliteConnectionStringBuilder
                {
                    DataSource = provider.GetRequiredService<DataFolder>().DatabaseFile,
                }.ToString())
                .AddInterceptors(provider.GetServices<IInterceptor>()));
        services.AddScoped<IFieldStore, EfFieldStore>();
        services.AddScoped<IDeviceStore, EfDeviceStore>();
        services.AddScoped<IAccountStore, EfAccountStore>();
        services.AddScoped<IFieldReadStore, EfFieldReadStore>();
        services.AddScoped<ISessionStore, EfSessionStore>();
        services.AddSingleton<IOriginalFileStore, OriginalFileStore>();
        services.AddSingleton<MaintenanceLock>();
        services.AddSingleton<BackupWriter>();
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
