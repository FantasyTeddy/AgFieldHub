using AgFieldHub.Core.Operations;
using AgFieldHub.Storage;
using AgFieldHub.Testing;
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
    public async Task User_add_creates_one_user_per_address_each_with_its_own_password()
    {
        string[] emails = [$"{Guid.NewGuid():N}@example.com", $"{Guid.NewGuid():N}@example.com"];

        var (exitCode, output, _) = await RunAsync(["user", "add", .. emails]);

        Assert.Equal(0, exitCode);
        var passwords = GetValues(output, "Password: ");
        Assert.Equal(2, passwords.Count);
        Assert.NotEqual(passwords[0], passwords[1]);
        await using var scope = factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AgFieldHubUser>>();
        for (var i = 0; i < emails.Length; i++)
        {
            // The password follows the line that names its user.
            Assert.Contains($"Created user {emails[i]}.{Environment.NewLine}Password: {passwords[i]}", output, StringComparison.Ordinal);
            var user = await users.FindByEmailAsync(emails[i]);
            Assert.NotNull(user);
            Assert.True(await users.CheckPasswordAsync(user, passwords[i]));
        }
    }

    [Fact]
    public async Task User_add_creates_the_other_users_when_one_address_fails()
    {
        var existing = $"{Guid.NewGuid():N}@example.com";
        var fresh = $"{Guid.NewGuid():N}@example.com";
        await RunAsync("user", "add", existing);

        var (exitCode, output, error) = await RunAsync("user", "add", existing, fresh);

        Assert.Equal(1, exitCode);
        Assert.Contains($"The user {existing} could not be created", error, StringComparison.Ordinal);
        Assert.Contains($"Created user {fresh}.", output, StringComparison.Ordinal);
        await using var scope = factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AgFieldHubUser>>();
        Assert.NotNull(await users.FindByEmailAsync(fresh));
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
            .AuthenticateAsync(key, TestContext.Current.CancellationToken) is { Device: { } found } ? found : null;
        Assert.NotNull(device);
        Assert.Equal("Tractor 1", device.Name);
    }

    [Fact]
    [Requirement("FRM-01")]
    public async Task Device_add_asks_for_the_farm_only_when_the_user_has_several()
    {
        var user = await factory.AddUserAsync();
        var first = await factory.FarmOfAsync(user.Id);
        Guid second;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var farms = scope.ServiceProvider.GetRequiredService<FarmOperations>();
            second = (await farms.CreateAsync(user.Id, "Baker & Sons", TestContext.Current.CancellationToken))!.Id;
            await farms.CreateAsync(user.Id, "Twin", TestContext.Current.CancellationToken);
            await farms.CreateAsync(user.Id, "Twin", TestContext.Current.CancellationToken);
        }

        foreach (string[] unclear in new[] { Array.Empty<string>(), ["--farm", "Twin"], ["--farm", "Unknown"], ["--farm", $"{Guid.NewGuid()}"] })
        {
            var (refused, _, error) = await RunAsync(["device", "add", user.Email, "Tractor", .. unclear]);
            Assert.Equal(1, refused);
            Assert.Contains($"{first}  (without a name)", error, StringComparison.Ordinal);
            Assert.Contains($"{second}  Baker & Sons", error, StringComparison.Ordinal);
        }

        Assert.Equal(0, (await RunAsync("device", "add", user.Email, "By name", "--farm", "baker & sons")).ExitCode);
        Assert.Equal(0, (await RunAsync("device", "add", user.Email, "By id", "--farm", $"{first}")).ExitCode);

        await using var check = factory.Services.CreateAsyncScope();
        var devices = check.ServiceProvider.GetRequiredService<DeviceOperations>();
        Assert.Equal("By name", Assert.Single(await devices.ListAsync(second, TestContext.Current.CancellationToken)).Name);
        Assert.Equal("By id", Assert.Single(await devices.ListAsync(first, TestContext.Current.CancellationToken)).Name);
    }

    [Fact]
    public async Task Device_add_fails_for_an_unknown_user()
    {
        var (exitCode, _, error) = await RunAsync("device", "add", "nobody@example.com", "Tractor");

        Assert.Equal(1, exitCode);
        Assert.Contains("no user", error, StringComparison.Ordinal);
    }

    [Fact]
    [Requirement("ACC-06")]
    public async Task User_reset_password_sets_a_new_password_and_ends_all_sessions()
    {
        var user = await factory.AddUserAsync();
        using var browser = await factory.CreateLoggedInClientAsync(user);

        var (exitCode, output, _) = await RunAsync("user", "reset-password", user.Email);

        Assert.Equal(0, exitCode);
        var password = GetValue(output, "Password: ");
        Assert.Null((await browser.OpenAsync()).Account);
        using var oldLogin = factory.CreateWebClient();
        using (var response = await oldLogin.LoginAsync(user.Email, AgFieldHubFactory.Password))
        {
            Assert.Equal(System.Net.HttpStatusCode.Unauthorized, response.StatusCode);
        }

        using var newLogin = factory.CreateWebClient();
        using (var response = await newLogin.LoginAsync(user.Email, password))
        {
            Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
        }
    }

    [Fact]
    [Requirement("ACC-06")]
    public async Task User_reset_password_lifts_a_lockout()
    {
        var user = await factory.AddUserAsync();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<AgFieldHubUser>>();
            var stored = await users.FindByIdAsync(user.Id.ToString());
            Assert.NotNull(stored);
            Assert.True((await users.SetLockoutEndDateAsync(stored, DateTimeOffset.UtcNow.AddYears(1))).Succeeded);
        }

        var (exitCode, output, _) = await RunAsync("user", "reset-password", user.Email);

        Assert.Equal(0, exitCode);
        using var browser = factory.CreateWebClient();
        using var response = await browser.LoginAsync(user.Email, GetValue(output, "Password: "));
        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    [Requirement("ACC-06")]
    public async Task User_reset_password_fails_for_an_unknown_user()
    {
        var (exitCode, output, error) = await RunAsync("user", "reset-password", "nobody@example.com");

        Assert.Equal(1, exitCode);
        Assert.Contains("no user", error, StringComparison.Ordinal);
        Assert.DoesNotContain("Password:", output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(new[] { "user", "add" }, true)]
    [InlineData(new[] { "device" }, true)]
    [InlineData(new[] { "--help" }, true)]
    [InlineData(new[] { "--version" }, true)]
    [InlineData(new[] { "--urls", "http://localhost:5000" }, false)]
    [InlineData(new string[0], false)]
    public void Only_command_names_start_a_command(string[] args, bool isCommand)
    {
        Assert.Equal(isCommand, ManagementCommands.IsCommand(args));
    }

    [Theory]
    [InlineData("5080")]
    [InlineData("localhost:5080")]
    [InlineData("ftp://*:5080")]
    [InlineData("http://*:99999")]
    [InlineData("")]
    public async Task Configure_refuses_what_is_not_an_address(string address)
    {
        var (exitCode, _, error) = await RunAsync("configure", "--address", address);

        Assert.Equal(1, exitCode);
        Assert.Contains("is not an address", error, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(AppContext.BaseDirectory, StartSettings.FileName)));
    }

    [Theory]
    [InlineData("--certificate")]
    [InlineData("--certificate-key")]
    public async Task Configure_needs_the_certificate_and_its_key(string option)
    {
        var file = Path.GetTempFileName();
        try
        {
            var (exitCode, _, error) = await RunAsync("configure", option, file);

            Assert.Equal(1, exitCode);
            Assert.Contains("belong together", error, StringComparison.Ordinal);
            Assert.False(File.Exists(Path.Combine(AppContext.BaseDirectory, StartSettings.FileName)));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public async Task Backup_says_why_it_cannot_write_to_a_folder()
    {
        var file = Path.GetTempFileName();
        try
        {
            var (exitCode, _, error) = await RunAsync("backup", "--to", file);

            Assert.Equal(1, exitCode);
            Assert.StartsWith("The backup could not be created: ", error, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public async Task Version_shows_the_version_and_nothing_else()
    {
        var (exitCode, output, _) = await RunAsync("--version");

        Assert.Equal(0, exitCode);
        Assert.Matches(@"^0\.0\.0-dev(\+[0-9a-f]{7})?\s*$", output);
    }

    [Theory]
    [InlineData]
    [InlineData("user")]
    [InlineData("user", "reset-password")]
    [InlineData("device")]
    public async Task Help_does_not_show_the_numbers_of_requirements(params string[] command)
    {
        var (exitCode, output, _) = await RunAsync([.. command, "--help"]);

        Assert.Equal(0, exitCode);
        Assert.DoesNotMatch("[A-Z]{2,}-[0-9]{2}", output);
    }

    private async Task<(int ExitCode, string Output, string Error)> RunAsync(params string[] args)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var exitCode = await new ManagementCommands(factory.Services, output, error).InvokeAsync(args);
        return (exitCode, output.ToString(), error.ToString());
    }

    private static string GetValue(string output, string prefix) => Assert.Single(GetValues(output, prefix));

    private static List<string> GetValues(string output, string prefix) =>
    [
        .. output.Split(Environment.NewLine)
            .Where(line => line.StartsWith(prefix, StringComparison.Ordinal))
            .Select(line => line[prefix.Length..]),
    ];
}
