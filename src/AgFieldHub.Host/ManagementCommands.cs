using System.CommandLine;
using System.Globalization;
using System.Security.Cryptography;
using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;
using AgFieldHub.Storage;
using Microsoft.AspNetCore.Identity;

namespace AgFieldHub.Host;

/// <summary>Management commands of the program, for example <c>AgFieldHub user add &lt;email&gt;</c> (ADR-0027).</summary>
internal sealed class ManagementCommands(IServiceProvider services, TextWriter output, TextWriter error)
{
    private static readonly string[] CommandNames = ["user", "device", "--help", "-h", "-?"];

    /// <summary>Whether the arguments start a management command rather than the server.</summary>
    public static bool IsCommand(string[] args) => args.Length > 0 && CommandNames.Contains(args[0]);

    /// <summary>Runs a command against the configured data folder, and returns the exit code.</summary>
    public static async Task<int> RunAsync(string[] args)
    {
        // Operator-facing output is in English (ADR-0010), including the texts of the command-line library.
        CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;

        // The server's configuration (appsettings.json, environment variables) also applies to commands.
        var builder = AgFieldHubApplication.CreateBuilder([]);
        builder.Logging.SetMinimumLevel(LogLevel.Warning);
        await using var app = builder.Build();
        await app.Services.InitializeAgFieldHubStorageAsync();
        return await new ManagementCommands(app.Services, Console.Out, Console.Error).InvokeAsync(args);
    }

    public Task<int> InvokeAsync(string[] args) =>
        CreateRootCommand().Parse(args).InvokeAsync(new InvocationConfiguration { Output = output, Error = error });

    private RootCommand CreateRootCommand()
    {
        var root = new RootCommand("AgFieldHub management commands. Without a command, AgFieldHub starts the server.");
        root.Subcommands.Add(CreateUserCommand());
        root.Subcommands.Add(CreateDeviceCommand());
        return root;
    }

    private Command CreateUserCommand()
    {
        var emails = new Argument<string[]>("email")
        {
            Description = "Email address of the user; several addresses create several users.",
            Arity = ArgumentArity.OneOrMore,
        };
        var add = new Command("add", "Creates user accounts with generated passwords.") { emails };
        add.SetAction(async (parseResult, cancellationToken) =>
        {
            await using var scope = services.CreateAsyncScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<AgFieldHubUser>>();
            var addresses = parseResult.GetRequiredValue(emails);

            // Each address is created on its own: one that fails does not keep the others from being created.
            var created = 0;
            foreach (var address in addresses)
            {
                var password = GeneratePassword();
                var user = new AgFieldHubUser { Id = Guid.CreateVersion7(), UserName = address, Email = address };
                var result = await users.CreateAsync(user, password);
                if (!result.Succeeded)
                {
                    error.WriteLine(
                        $"The user {address} could not be created: {string.Join(" ", result.Errors.Select(e => e.Description))}");
                    continue;
                }

                output.WriteLine($"Created user {address}.");
                output.WriteLine($"Password: {password}");
                created++;
            }

            if (created == 1)
            {
                output.WriteLine("The password is shown only once.");
            }
            else if (created > 1)
            {
                output.WriteLine("The passwords are shown only once.");
            }

            return created == addresses.Length ? 0 : 1;
        });

        var email = new Argument<string>("email") { Description = "Email address of the user." };
        var resetPassword = new Command(
            "reset-password",
            "Gives a user a new generated password, ends all of the user's sessions and lifts a lockout (ACC-06).")
        {
            email,
        };
        resetPassword.SetAction(async (parseResult, cancellationToken) =>
        {
            await using var scope = services.CreateAsyncScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<AgFieldHubUser>>();
            var address = parseResult.GetRequiredValue(email);

            var user = await users.FindByEmailAsync(address);
            if (user is null)
            {
                error.WriteLine($"There is no user with the email address {address}.");
                return 1;
            }

            // A generated password always meets the password rules, so it is hashed directly. The new security stamp
            // invalidates links that depend on the old password; the sessions are ended below.
            var password = GeneratePassword();
            user.PasswordHash = users.PasswordHasher.HashPassword(user, password);
            user.AccessFailedCount = 0;
            user.LockoutEnd = null;
            var result = await users.UpdateSecurityStampAsync(user);
            if (!result.Succeeded)
            {
                error.WriteLine(
                    $"The password of {address} could not be reset: {string.Join(" ", result.Errors.Select(e => e.Description))}");
                return 1;
            }

            await scope.ServiceProvider.GetRequiredService<ISessionStore>()
                .RemoveAllOfUserAsync(user.Id, except: null, CancellationToken.None);

            output.WriteLine($"Reset the password of {address}. All of the user's sessions have ended.");
            output.WriteLine($"Password: {password}");
            output.WriteLine("The password is shown only once.");
            return 0;
        });

        return new Command("user", "Manages user accounts.") { add, resetPassword };
    }

    private Command CreateDeviceCommand()
    {
        var email = new Argument<string>("email") { Description = "Email address of the user who owns the device." };
        var name = new Argument<string>("name") { Description = "Name of the device, for example the tractor." };
        var add = new Command("add", "Creates a device and prints its API key.") { email, name };
        add.SetAction(async (parseResult, cancellationToken) =>
        {
            await using var scope = services.CreateAsyncScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<AgFieldHubUser>>();
            var address = parseResult.GetRequiredValue(email);

            var user = await users.FindByEmailAsync(address);
            if (user is null)
            {
                error.WriteLine($"There is no user with the email address {address}.");
                return 1;
            }

            var deviceName = DeviceOperations.NormaliseName(parseResult.GetRequiredValue(name));
            if (deviceName is null)
            {
                error.WriteLine($"The device name must not be empty or longer than {Core.Domain.Device.MaxNameLength} characters.");
                return 1;
            }

            var device = await scope.ServiceProvider.GetRequiredService<DeviceOperations>()
                .AddAsync(user.Id, deviceName, cancellationToken);

            output.WriteLine($"Created device \"{device.Device.Name}\" for {address}.");
            output.WriteLine($"API key: {device.ApiKey}");
            output.WriteLine("The API key is shown only once. Enter it in the AgShare settings of AgOpenGPS.");
            return 0;
        });

        return new Command("device", "Manages devices.") { add };
    }

    private static string GeneratePassword() =>
        RandomNumberGenerator.GetString("abcdefghijkmnpqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789", 20);
}
