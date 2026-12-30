using AgFieldHub.Core.Ports;
using AgFieldHub.Storage.Maintenance;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AgFieldHub.Storage;

public static partial class StorageServiceCollectionExtensions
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
                // For a migration that rebuilds a table, Entity Framework warns that an interruption would have to be undone by
                // hand. That does not apply here: InitializeAgFieldHubStorageAsync puts the previous database back, or starts
                // a new one over.
                .ConfigureWarnings(warnings => warnings.Log((RelationalEventId.NonTransactionalMigrationOperationWarning, LogLevel.Debug)))
                .AddInterceptors([ConnectionSettings.Instance, .. provider.GetServices<IInterceptor>()]));
        services.AddScoped<IFieldStore, EfFieldStore>();
        services.AddScoped<IDeviceStore, EfDeviceStore>();
        services.AddScoped<NewAccounts>();
        services.AddScoped<IFarmStore, EfFarmStore>();
        services.AddScoped<IAccountStore, EfAccountStore>();
        services.AddScoped<IFieldReadStore, EfFieldReadStore>();
        services.AddScoped<ISessionStore, EfSessionStore>();
        services.AddScoped<IInvitationStore, EfInvitationStore>();
        services.AddScoped<IFarmInvitationStore, EfFarmInvitationStore>();
        services.AddScoped<ISettingsStore, EfSettingsStore>();
        services.AddScoped<ISiteTextStore, EfSiteTextStore>();
        services.AddSingleton<ISetupCodeStore, SetupCodeFile>();
        services.AddSingleton<IOriginalFileStore, OriginalFileStore>();
        services.AddSingleton<MaintenanceLock>();
        services.AddSingleton<InstanceLock>();
        services.AddSingleton<BackupWriter>();
        services.AddSingleton<DatabaseCheckpoint>();
        services.AddScoped<OriginalCleanup>();
        return services;
    }

    /// <summary>
    /// Creates the data folder and brings the database up to date (OPS-05). Before an existing database is migrated, a
    /// backup is made and the database file is copied aside; if the migration fails, the copy is put back and the start
    /// stops. A migration or a put-back needs the <see cref="InstanceLock"/>: it never happens while another AgFieldHub
    /// uses the data folder. A new database whose creation was interrupted is created again.
    /// </summary>
    /// <exception cref="StorageStartException">The data folder cannot be used now. The message tells the operator why.</exception>
    public static async Task InitializeAgFieldHubStorageAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        var dataFolder = services.GetRequiredService<DataFolder>();
        if (BackupRestore.IsUnfinished(dataFolder))
        {
            throw new StorageStartException(
                $"A restore into the data folder {dataFolder.Path} was interrupted. Run the restore command again; it starts over.");
        }

        dataFolder.Create();
        DeleteInterruptedCopies(dataFolder);

        IDisposable? maintenance = null;
        try
        {
            if (File.Exists(GetAsidePath(dataFolder)))
            {
                maintenance = await AcquireForUpgradeAsync(services, dataFolder, cancellationToken);
                PutBackAfterInterruptedUpgrade(dataFolder);
            }

            if (File.Exists(GetCreatingPath(dataFolder)))
            {
                maintenance ??= await AcquireForCreationAsync(services, dataFolder, cancellationToken);

                // Another process may have completed the creation in the meantime; its database must not be touched.
                if (File.Exists(GetCreatingPath(dataFolder)))
                {
                    await DeleteInterruptedCreationAsync(dataFolder, cancellationToken);
                }
            }

            await using var scope = services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
            var applied = (await db.Database.GetAppliedMigrationsAsync(cancellationToken)).ToList();
            var known = db.Database.GetMigrations().ToList();
            if (applied.Except(known).Any())
            {
                throw new StorageStartException(
                    "The database was last used by a newer version of AgFieldHub. Downgrades are not supported: start that version or a later one, or restore a backup made with this version into an empty data folder.");
            }

            if (applied.Count > 0 && known.Except(applied).Any())
            {
                maintenance ??= await AcquireForUpgradeAsync(services, dataFolder, cancellationToken);
                await UpgradeAsync(services, db, dataFolder, cancellationToken);
            }
            else if (applied.Count == 0)
            {
                maintenance ??= await AcquireForCreationAsync(services, dataFolder, cancellationToken);
                if (!(await db.Database.GetAppliedMigrationsAsync(cancellationToken)).Any())
                {
                    await File.WriteAllTextAsync(GetCreatingPath(dataFolder), string.Empty, cancellationToken);
                    await db.Database.MigrateAsync(cancellationToken);
                    File.Delete(GetCreatingPath(dataFolder));
                }
            }

            // Write-ahead logging lets reads continue while a write is in progress. The setting is stored in the database.
            await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;", cancellationToken);
        }
        finally
        {
            maintenance?.Dispose();
        }
    }

    /// <summary>
    /// Takes the instance lock, which the server holds while it runs, and the maintenance lock, so that no backup copies the
    /// database while it is migrated or put back.
    /// </summary>
    private static Task<IDisposable> AcquireForUpgradeAsync(IServiceProvider services, DataFolder dataFolder, CancellationToken cancellationToken) =>
        AcquireAsync(
            services,
            $"The database in {dataFolder.Path} needs to be updated, but AgFieldHub is running with this data folder. Stop it and start the new version; the database is updated when it starts.",
            cancellationToken);

    /// <summary>Takes the same locks to create a new database.</summary>
    private static Task<IDisposable> AcquireForCreationAsync(IServiceProvider services, DataFolder dataFolder, CancellationToken cancellationToken) =>
        AcquireAsync(
            services,
            $"The database in {dataFolder.Path} is just being created by another AgFieldHub. Try again in a moment.",
            cancellationToken);

    private static async Task<IDisposable> AcquireAsync(IServiceProvider services, string refusal, CancellationToken cancellationToken)
    {
        if (!services.GetRequiredService<InstanceLock>().TryAcquire())
        {
            throw new StorageStartException(refusal);
        }

        return await services.GetRequiredService<MaintenanceLock>().AcquireAsync(cancellationToken);
    }

    private static async Task UpgradeAsync(
        IServiceProvider services, AgFieldHubDbContext db, DataFolder dataFolder, CancellationToken cancellationToken)
    {
        var logger = services.GetService<ILoggerFactory>()?.CreateLogger(typeof(StorageServiceCollectionExtensions).FullName!);
        var backup = await services.GetRequiredService<BackupWriter>()
            .WriteHeldAsync(dataFolder.BackupsFolder, BackupKind.BeforeUpdate, applyRetention: true, cancellationToken);
        if (logger is not null)
        {
            LogUpgrade(logger, backup);
        }

        // The database file is also copied aside: after a failure it is put back, so the previous version can run again. The
        // copy gets its name only when complete, so an interrupted copy is never put back.
        BackupWriter.CopyDatabase(dataFolder.DatabaseFile, GetAsidePath(dataFolder), cancellationToken: cancellationToken);
        try
        {
            await db.Database.MigrateAsync(cancellationToken);
        }
        catch (Exception exception)
        {
            await db.Database.CloseConnectionAsync();
            SqliteConnection.ClearAllPools();
            PutBackAfterInterruptedUpgrade(dataFolder);
            if (exception is OperationCanceledException)
            {
                throw;
            }

            throw new StorageStartException(
                $"The database could not be updated to this version of AgFieldHub ({exception.Message}). It was left as it was before, so the previous version of AgFieldHub can be started again. A backup was made before the update: {backup}",
                exception);
        }

        File.Delete(GetAsidePath(dataFolder));
    }

    /// <summary>
    /// Puts the database copied aside before a migration back, if there is one: the migration failed or was interrupted,
    /// for example by a power loss.
    /// </summary>
    private static void PutBackAfterInterruptedUpgrade(DataFolder dataFolder)
    {
        var aside = GetAsidePath(dataFolder);
        if (!File.Exists(aside))
        {
            return;
        }

        // The write-ahead log with its index, or the rollback journal, belong to the failed state of the database. SQLite would apply
        // them to the one put back.
        File.Delete(dataFolder.DatabaseFile + "-wal");
        File.Delete(dataFolder.DatabaseFile + "-shm");
        File.Delete(dataFolder.DatabaseFile + "-journal");
        File.Move(aside, dataFolder.DatabaseFile, overwrite: true);
    }

    /// <summary>
    /// Deletes a database whose creation was interrupted, for example by a power loss: some migrations cannot be continued
    /// halfway. A database with an account is never deleted; its creation was complete, and only the mark was left.
    /// </summary>
    private static async Task DeleteInterruptedCreationAsync(DataFolder dataFolder, CancellationToken cancellationToken)
    {
        if (File.Exists(dataFolder.DatabaseFile) && !await HasAccountsAsync(dataFolder, cancellationToken))
        {
            SqliteConnection.ClearAllPools();
            File.Delete(dataFolder.DatabaseFile + "-wal");
            File.Delete(dataFolder.DatabaseFile + "-shm");
            File.Delete(dataFolder.DatabaseFile + "-journal");
            File.Delete(dataFolder.DatabaseFile);
        }

        File.Delete(GetCreatingPath(dataFolder));
    }

    private static async Task<bool> HasAccountsAsync(DataFolder dataFolder, CancellationToken cancellationToken)
    {
        await using var connection = new SqliteConnection(
            new SqliteConnectionStringBuilder { DataSource = dataFolder.DatabaseFile, Pooling = false }.ToString());
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'AspNetUsers'";
        if ((long)(await command.ExecuteScalarAsync(cancellationToken))! == 0)
        {
            return false;
        }

        command.CommandText = "SELECT EXISTS (SELECT 1 FROM AspNetUsers)";
        return (long)(await command.ExecuteScalarAsync(cancellationToken))! == 1;
    }

    /// <summary>Removes what an interrupted copy of the database aside left: an incomplete file that is never used.</summary>
    private static void DeleteInterruptedCopies(DataFolder dataFolder)
    {
        foreach (var path in Directory.EnumerateFiles(dataFolder.Path, Path.GetFileName(GetAsidePath(dataFolder)) + BackupWriter.CopySuffix + "*"))
        {
            File.Delete(path);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The database is updated to this version of AgFieldHub. A backup was made first: {Backup}")]
    private static partial void LogUpgrade(ILogger logger, string backup);

    private static string GetAsidePath(DataFolder dataFolder) => dataFolder.DatabaseFile + ".before-upgrade";

    /// <summary>The mark that a new database is being created. It holds nothing yet.</summary>
    private static string GetCreatingPath(DataFolder dataFolder) => dataFolder.DatabaseFile + ".creating";
}

/// <summary>The data folder cannot be used now, for example by this version of AgFieldHub. The message tells the operator what to do.</summary>
public sealed class StorageStartException(string message, Exception? innerException = null) : Exception(message, innerException);
