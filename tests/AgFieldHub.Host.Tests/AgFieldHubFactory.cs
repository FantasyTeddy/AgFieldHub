using AgFieldHub.Core.Operations;
using AgFieldHub.Storage;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Host.Tests;

/// <summary>The whole server in memory, with its own empty data folder.</summary>
public sealed class AgFieldHubFactory : WebApplicationFactory<Program>
{
    public string DataFolderPath { get; } = Path.Combine(Path.GetTempPath(), "agfieldhub-tests", Guid.NewGuid().ToString("N"));

    /// <summary>The hosting environment. WebApplicationFactory uses Development unless told otherwise.</summary>
    public string Environment { get; init; } = "Development";

    /// <summary>Additional configuration settings.</summary>
    public Dictionary<string, string> Settings { get; init; } = [];

    /// <summary>The server's clock. It only moves when a test advances it.</summary>
    public TestClock Clock { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(Environment);
        builder.UseSetting("AgFieldHub:DataFolder", DataFolderPath);
        foreach (var (key, value) in Settings)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(Clock));
    }

    /// <summary>Creates a user with one device, and returns the device's API key.</summary>
    public async Task<TestDevice> AddUserWithDeviceAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AgFieldHubUser>>();
        var email = $"{Guid.NewGuid():N}@example.com";
        var user = new AgFieldHubUser { Id = Guid.CreateVersion7(), UserName = email, Email = email };
        var result = await users.CreateAsync(user, "correct horse battery staple");
        Assert.True(result.Succeeded);

        var device = await scope.ServiceProvider.GetRequiredService<DeviceOperations>()
            .AddAsync(user.Id, "Tractor", TestContext.Current.CancellationToken);
        return new TestDevice(user.Id, device.Device.Id, device.ApiKey);
    }

    /// <summary>Creates another device for an existing user.</summary>
    public async Task<TestDevice> AddDeviceAsync(Guid userId, string name)
    {
        await using var scope = Services.CreateAsyncScope();
        var device = await scope.ServiceProvider.GetRequiredService<DeviceOperations>()
            .AddAsync(userId, name, TestContext.Current.CancellationToken);
        return new TestDevice(userId, device.Device.Id, device.ApiKey);
    }

    /// <summary>A client that sends the device's API key, as AgOpenGPS does.</summary>
    public HttpClient CreateClient(TestDevice device)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add("Authorization", $"ApiKey {device.ApiKey}");
        return client;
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

public sealed record TestDevice(Guid UserId, Guid DeviceId, string ApiKey);
