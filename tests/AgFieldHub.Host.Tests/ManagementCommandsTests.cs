using AgFieldHub.Core.Operations;
using AgFieldHub.Storage;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.Host.Tests;

public sealed class ManagementCommandsTests(AgFieldHubFactory factory) : IClassFixture<AgFieldHubFactory>
{
    [Fact]
    public async Task User_add_creates_a_user_with_the_printed_password()
    {
        var email = $"{Guid.NewGuid():N}@example.com";

        var (exitCode, output, _) = await RunAsync("user", "add", email);

        Assert.Equal(0, exitCode);
        var password = GetValue(output, "Password: ");
        await using var scope = factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AgFieldHubUser>>();
        var user = await users.FindByEmailAsync(email);
        Assert.NotNull(user);
        Assert.True(await users.CheckPasswordAsync(user, password));
    }

    [Fact]
    public async Task User_add_fails_for_an_existing_email_address()
    {
        var email = $"{Guid.NewGuid():N}@example.com";
        await RunAsync("user", "add", email);

        var (exitCode, _, error) = await RunAsync("user", "add", email);

        Assert.Equal(1, exitCode);
        Assert.Contains("could not be created", error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Device_add_prints_a_working_API_key()
    {
        var email = $"{Guid.NewGuid():N}@example.com";
        await RunAsync("user", "add", email);

        var (exitCode, output, _) = await RunAsync("device", "add", email, "Tractor 1");

        Assert.Equal(0, exitCode);
        var key = GetValue(output, "API key: ");
        Assert.Matches("^AgFieldHub-[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$", key);
        await using var scope = factory.Services.CreateAsyncScope();
        var device = await scope.ServiceProvider.GetRequiredService<DeviceOperations>()
            .AuthenticateAsync(key, TestContext.Current.CancellationToken);
        Assert.NotNull(device);
        Assert.Equal("Tractor 1", device.Name);
    }

    [Fact]
    public async Task Device_add_fails_for_an_unknown_user()
    {
        var (exitCode, _, error) = await RunAsync("device", "add", "nobody@example.com", "Tractor");

        Assert.Equal(1, exitCode);
        Assert.Contains("no user", error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(new[] { "user", "add" }, true)]
    [InlineData(new[] { "device" }, true)]
    [InlineData(new[] { "--help" }, true)]
    [InlineData(new[] { "--urls", "http://localhost:5000" }, false)]
    [InlineData(new string[0], false)]
    public void Only_command_names_start_a_command(string[] args, bool isCommand)
    {
        Assert.Equal(isCommand, ManagementCommands.IsCommand(args));
    }

    private async Task<(int ExitCode, string Output, string Error)> RunAsync(params string[] args)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var exitCode = await new ManagementCommands(factory.Services, output, error).InvokeAsync(args);
        return (exitCode, output.ToString(), error.ToString());
    }

    private static string GetValue(string output, string prefix) =>
        output.Split(Environment.NewLine).Single(line => line.StartsWith(prefix, StringComparison.Ordinal))[prefix.Length..];
}
