using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using AgFieldHub.Storage;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Host.Tests;

/// <summary>The whole server in memory, with its own empty data folder.</summary>
public sealed class AgFieldHubFactory : WebApplicationFactory<Program>
{
    public string DataFolderPath { get; init; } = Path.Combine(Path.GetTempPath(), "agfieldhub-tests", Guid.NewGuid().ToString("N"));

    /// <summary>The hosting environment. WebApplicationFactory uses Development unless told otherwise.</summary>
    public string Environment { get; init; } = "Development";

    /// <summary>Additional configuration settings.</summary>
    public Dictionary<string, string> Settings { get; init; } = [];

    /// <summary>The server's clock. It only moves when a test advances it.</summary>
    public TestClock Clock { get; } = new();

    /// <summary>
    /// The address every request comes from, for example a reverse proxy. The in-memory server has none unless one is set.
    /// </summary>
    public System.Net.IPAddress? ConnectionAddress { get; init; }

    /// <summary>
    /// Whether the daily backup and cleanup run. They are off by default, as they would run in the middle of tests that
    /// take longer than a minute and change the data folder.
    /// </summary>
    public bool RunMaintenance { get; init; }

    /// <summary>
    /// Answers the update check. Without one, the server has no release source: no test asks GitHub.
    /// </summary>
    public AgFieldHub.Core.Ports.IReleaseSource Releases { get; init; } = new NoReleases();

    /// <summary>
    /// Whether the server writes log files. Off by default: a test that moves the clock ahead would otherwise delete the
    /// file the server is writing today.
    /// </summary>
    public bool WriteLogFiles { get; init; }

    /// <summary>
    /// Whether the server creates its database itself, as on a real first start. Otherwise a new data folder starts with a copy
    /// of <see cref="TemplateDatabase"/>. A folder that exists already is left as it is.
    /// </summary>
    public bool CreateDatabase { get; init; }

    /// <summary>
    /// Whether passwords are hashed as in production. Off by default: the hash is slow on purpose, and most tests create accounts
    /// and log in.
    /// </summary>
    public bool HashPasswordsAsInProduction { get; init; }

    /// <summary>Replaces services of the server for a test.</summary>
    public Action<IServiceCollection>? TestServices { get; init; }

    /// <summary>The password of users created by the factory.</summary>
    public const string Password = "correct horse battery staple";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(Environment);
        builder.UseSetting("AgFieldHub:DataFolder", DataFolderPath);
        foreach (var (key, value) in Settings)
        {
            builder.UseSetting(key, value);
        }

        if (!CreateDatabase && !Directory.Exists(DataFolderPath))
        {
            TemplateDatabase.CopyTo(DataFolderPath);
        }

        builder.ConfigureTestServices(services =>
        {
            if (!HashPasswordsAsInProduction)
            {
                services.Configure<PasswordHasherOptions>(options => options.IterationCount = 1000);
            }

            services.AddSingleton<TimeProvider>(Clock);
            services.AddSingleton(Releases);
            if (!RunMaintenance)
            {
                services.Remove(services.Single(service => service.ImplementationType == typeof(MaintenanceService)));
            }

            if (!WriteLogFiles)
            {
                services.Remove(services.Single(service => service.ImplementationType == typeof(LogFileProvider)));
            }

            if (ConnectionAddress is not null)
            {
                services.AddSingleton<IStartupFilter>(new ConnectionAddressFilter(ConnectionAddress));
            }

            TestServices?.Invoke(services);
        });
    }

    /// <summary>Creates a user with one device, and returns the device's API key.</summary>
    public async Task<TestDevice> AddUserWithDeviceAsync()
    {
        var user = await AddUserAsync();
        return await AddDeviceAsync(user.Id, "Tractor");
    }

    /// <summary>Creates a user with <see cref="Password"/>; without a name, as version 0.9 did, if it is null.</summary>
    public async Task<TestUser> AddUserAsync(string? name = "Test Farmer")
    {
        await using var scope = Services.CreateAsyncScope();
        var accounts = scope.ServiceProvider.GetRequiredService<NewAccounts>();
        var email = $"{Guid.NewGuid():N}@example.com";
        var user = new AgFieldHubUser { Id = Guid.CreateVersion7(), UserName = email, Email = email };
        if (name is not null)
        {
            user.SetName(name);
        }

        var result = await accounts.CreateAsync(user, Password);
        Assert.True(result.Succeeded);
        return new TestUser(user.Id, email);
    }

    /// <summary>A browser of the web interface.</summary>
    public WebClient CreateWebClient() => new(this);

    /// <summary>A browser of the web interface in which the user is logged in.</summary>
    public async Task<WebClient> CreateLoggedInClientAsync(TestUser user)
    {
        var client = CreateWebClient();
        using var response = await client.LoginAsync(user.Email, Password);
        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
        return client;
    }

    /// <summary>The farm of a user who is in one farm.</summary>
    public async Task<Guid> FarmOfAsync(Guid userId)
    {
        await using var scope = Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>().FarmMembers
            .Where(member => member.UserId == userId).Select(member => member.FarmId)
            .SingleAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Makes a user a member of a farm.</summary>
    public async Task AddMemberAsync(Guid farmId, Guid userId, FarmRole role = FarmRole.Member)
    {
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>();
        db.FarmMembers.Add(new FarmMember { FarmId = farmId, UserId = userId, Role = role, JoinedAt = Clock.GetUtcNow() });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Creates another device for an existing user, in their farm.</summary>
    public async Task<TestDevice> AddDeviceAsync(Guid userId, string name)
    {
        var device = await AddDeviceToFarmAsync(await FarmOfAsync(userId), name);
        return device with { UserId = userId };
    }

    /// <summary>Creates a device in a farm, not on behalf of a user.</summary>
    public async Task<TestDevice> AddDeviceToFarmAsync(Guid farmId, string name)
    {
        await using var scope = Services.CreateAsyncScope();
        var device = await scope.ServiceProvider.GetRequiredService<DeviceOperations>()
            .AddAsOperatorAsync(farmId, name, TestContext.Current.CancellationToken);
        return new TestDevice(Guid.Empty, farmId, device.Device.Id, device.ApiKey);
    }

    /// <summary>A client that sends the device's API key, as AgOpenGPS does.</summary>
    public HttpClient CreateClient(TestDevice device)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add("Authorization", $"ApiKey {device.ApiKey}");
        return client;
    }

    /// <summary>Stops the server but keeps the data folder.</summary>
    public async Task DisposeServerAsync()
    {
        await base.DisposeAsync();
        SqliteConnection.ClearAllPools();
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(DataFolderPath, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Best effort: a lingering handle (for example a virus scanner) must not fail the test. The folder is temporary.
        }
    }
}

/// <summary>A release source without releases.</summary>
internal sealed class NoReleases : AgFieldHub.Core.Ports.IReleaseSource
{
    public Task<string?> GetLatestTagAsync(CancellationToken cancellationToken) => Task.FromResult<string?>(null);
}

public sealed record TestDevice(Guid UserId, Guid FarmId, Guid DeviceId, string ApiKey);

public sealed record TestUser(Guid Id, string Email);

/// <summary>Gives every request a client address, before the server's own middleware runs.</summary>
internal sealed class ConnectionAddressFilter(System.Net.IPAddress address) : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) =>
        app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                context.Connection.RemoteIpAddress = address;
                return nextMiddleware(context);
            });
            next(app);
        };
}
