using System.Text;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Storage.Tests;

/// <summary>A real SQLite database and data folder in a temporary directory, with the core operations.</summary>
internal sealed class StorageTestContext : IAsyncDisposable
{
    private readonly ServiceProvider _services;

    private StorageTestContext(DataFolder dataFolder, ServiceProvider services)
    {
        DataFolder = dataFolder;
        _services = services;
    }

    public DataFolder DataFolder { get; }

    public static async Task<StorageTestContext> CreateAsync(Action<IServiceCollection>? configure = null, bool initialize = true)
    {
        var dataFolder = new DataFolder(Path.Combine(Path.GetTempPath(), "agfieldhub-tests", Guid.NewGuid().ToString("N")));
        var services = new ServiceCollection()
            .AddSingleton(dataFolder)
            .AddAgFieldHubStorage()
            .AddSingleton(TimeProvider.System)
            .AddSingleton<WriteLock>()
            .AddSingleton<RequestTracker>()
            .AddSingleton<IFormatReader, TestFormat>()
            .AddSingleton<FormatRegistry>()
            .AddScoped<StateRebuild>()
            .AddScoped<FieldOperations>()
            .AddScoped<FarmWriteLock>()
            .AddScoped<DeviceOperations>();
        configure?.Invoke(services);
        var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

        if (initialize)
        {
            await provider.InitializeAgFieldHubStorageAsync(TestContext.Current.CancellationToken);
        }

        return new StorageTestContext(dataFolder, provider);
    }

    public AsyncServiceScope CreateScope() => _services.CreateAsyncScope();

    /// <summary>Creates the data folder and brings the database up to date, for a context created without initialising.</summary>
    public Task InitializeAsync() => _services.InitializeAgFieldHubStorageAsync(TestContext.Current.CancellationToken);

    public async Task<Guid> AddUserAsync()
    {
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
        var user = new AgFieldHubUser { Id = Guid.CreateVersion7(), UserName = $"{Guid.NewGuid():N}@example.com" };
        var (farm, owner) = Farm.CreateFor(user.Id, DateTimeOffset.UtcNow);
        db.Users.Add(user);
        db.Farms.Add(farm);
        db.FarmMembers.Add(owner);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return user.Id;
    }

    /// <summary>Creates a device in the user's farm.</summary>
    public async Task<Device> AddDeviceAsync(Guid userId)
    {
        await using var scope = CreateScope();
        var farms = await scope.ServiceProvider.GetRequiredService<IFarmStore>().ListAsync(userId, TestContext.Current.CancellationToken);
        var result = await scope.ServiceProvider.GetRequiredService<DeviceOperations>()
            .AddAsOperatorAsync(farms[0].Farm.Id, "Test device", TestContext.Current.CancellationToken);
        return result.Device;
    }

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
        SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(DataFolder.Path, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Best effort: a lingering handle (for example a virus scanner) must not fail the test. The folder is temporary.
        }
    }

    /// <summary>A format whose data is simply the field name, so that tests can control the content.</summary>
    public sealed class TestFormat : IFormatReader
    {
        public const string Name = "test";

        public string Format => Name;

        public FieldReading Read(ReadOnlySpan<byte> data, FieldState? previous) =>
            new(new FieldState(Encoding.UTF8.GetString(data), new GeoPoint(1, 2), null, []), IsPublic: null);
    }
}
