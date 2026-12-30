using System.CommandLine;
using System.CommandLine.Invocation;
using System.Globalization;
using System.Security.Cryptography;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;
using AgFieldHub.Storage;
using AgFieldHub.Storage.Maintenance;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace AgFieldHub.Host;

/// <summary>Management commands of the program, for example <c>AgFieldHub user add &lt;email&gt;</c> (ADR-0027).</summary>
internal sealed class ManagementCommands(IServiceProvider services, TextWriter output, TextWriter error)
{
    private static readonly string[] CommandNames = ["user", "device", "backup", "restore", "configure", "status", "--version", "--help", "-h", "-?"];

    /// <summary>Commands that work on the data folder as it is: a backup copies it unchanged, a restore needs it empty.</summary>
    private static readonly string[] CommandsWithoutInitialization = ["backup", "restore", "configure", "status", "--version"];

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
        if (!CommandsWithoutInitialization.Contains(args[0]))
        {
            try
            {
                await app.Services.InitializeAgFieldHubStorageAsync();
            }
            catch (StorageStartException exception)
            {
                await Console.Error.WriteLineAsync(exception.Message);
                return 1;
            }
        }

        return await new ManagementCommands(app.Services, Console.Out, Console.Error).InvokeAsync(args);
    }

    public Task<int> InvokeAsync(string[] args) =>
        CreateRootCommand().Parse(args).InvokeAsync(new InvocationConfiguration { Output = output, Error = error });

    private RootCommand CreateRootCommand()
    {
        var root = new RootCommand("AgFieldHub management commands. Without a command, AgFieldHub starts the server.");
        root.Options.OfType<VersionOption>().Single().Action = new ShowVersion(output);
        root.Subcommands.Add(CreateUserCommand());
        root.Subcommands.Add(CreateDeviceCommand());
        root.Subcommands.Add(CreateBackupCommand());
        root.Subcommands.Add(CreateRestoreCommand());
        root.Subcommands.Add(CreateConfigureCommand());
        root.Subcommands.Add(CreateStatusCommand());
        return root;
    }

    /// <summary>Shows the same version as the admin area.</summary>
    private sealed class ShowVersion(TextWriter output) : SynchronousCommandLineAction
    {
        public override int Invoke(ParseResult parseResult)
        {
            output.WriteLine(AgFieldHubApplication.ShortVersion(BackupFile.ProgramVersion));
            return 0;
        }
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
            var accounts = scope.ServiceProvider.GetRequiredService<NewAccounts>();
            var addresses = parseResult.GetRequiredValue(emails);

            // Each address is created on its own: one that fails does not keep the others from being created.
            var created = 0;
            foreach (var address in addresses)
            {
                var password = GeneratePassword();
                var user = new AgFieldHubUser { Id = Guid.CreateVersion7(), UserName = address, Email = address };
                var result = await accounts.CreateAsync(user, password);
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
        // ACC-06
        var resetPassword = new Command(
            "reset-password",
            "Gives a user a new generated password, ends all of the user's sessions and lifts a lockout.")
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
        var email = new Argument<string>("email") { Description = "Email address of a member of the farm the device belongs to." };
        var name = new Argument<string>("name") { Description = "Name of the device, for example the tractor." };
        var farm = new Option<string>("--farm")
        {
            Description = "Name or id of the farm the device belongs to. Needed only if the user is a member of several farms.",
        };
        var add = new Command("add", "Creates a device and prints its API key.") { email, name, farm };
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

            var farms = await scope.ServiceProvider.GetRequiredService<FarmOperations>().ListAsync(user.Id, cancellationToken);
            if (FindFarm(farms, address, parseResult.GetValue(farm)) is not { } farmId)
            {
                return 1;
            }

            var device = await scope.ServiceProvider.GetRequiredService<DeviceOperations>()
                .AddAsOperatorAsync(farmId, deviceName, cancellationToken);

            output.WriteLine($"Created device \"{device.Device.Name}\" for {address}.");
            output.WriteLine($"API key: {device.ApiKey}");
            output.WriteLine("The API key is shown only once. Enter it in the AgShare settings of AgOpenGPS.");
            return 0;
        });

        return new Command("device", "Manages devices.") { add };
    }

    /// <summary>The farm the user means, or null after saying why it is not clear.</summary>
    private Guid? FindFarm(IReadOnlyList<(Farm Farm, FarmRole Role)> farms, string address, string? wanted)
    {
        if (farms.Count == 0)
        {
            error.WriteLine($"The user {address} is not a member of a farm.");
            return null;
        }

        var found = farms.Select(row => row.Farm)
            .Where(farm => wanted is null
                || string.Equals(farm.Name, wanted.Trim(), StringComparison.OrdinalIgnoreCase)
                || (Guid.TryParse(wanted, out var id) && farm.Id == id))
            .ToList();
        if (found is [{ DeletionDueAt: not null }])
        {
            error.WriteLine($"The farm {found[0].Name ?? $"{found[0].Id}"} is to be deleted. An owner can cancel that in the web interface.");
            return null;
        }

        if (found.Count == 1)
        {
            return found[0].Id;
        }

        error.WriteLine(wanted is null
            ? $"The user {address} is a member of several farms. Choose one with --farm:"
            : $"The name \"{wanted}\" does not fit exactly one farm of the user {address}. Choose one with --farm and its id:");
        foreach (var (farm, _) in farms)
        {
            error.WriteLine($"  {farm.Id}  {farm.Name ?? "(without a name)"}");
        }

        return null;
    }

    private Command CreateBackupCommand()
    {
        var to = new Option<string>("--to")
        {
            Description = "Folder to write the backup to. Without it, the backup goes to the backup folder, where old backups are deleted by the retention policy.",
        };
        // OPS-03
        var backup = new Command("backup", "Creates a backup of the data folder while AgFieldHub may keep running.") { to };
        backup.SetAction(async (parseResult, cancellationToken) =>
        {
            var dataFolder = services.GetRequiredService<DataFolder>();
            if (!File.Exists(dataFolder.DatabaseFile))
            {
                error.WriteLine($"There is no AgFieldHub database in the data folder {dataFolder.Path}.");
                return 1;
            }

            var folder = parseResult.GetValue(to);
            try
            {
                var path = await services.GetRequiredService<BackupWriter>().WriteAsync(
                    folder is null ? dataFolder.BackupsFolder : Path.GetFullPath(folder), applyRetention: folder is null, cancellationToken);
                output.WriteLine($"Created the backup: {path}");
                return 0;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                error.WriteLine($"The backup could not be created: {exception.Message}");
                return 1;
            }
        });
        return backup;
    }

    private Command CreateConfigureCommand()
    {
        var address = new Option<string>("--address")
        {
            Description = "Address to listen on, for example http://*:5080 for all networks or http://localhost:5080 for this computer only.",
        };
        address.Validators.Add(result =>
        {
            if (result.GetValueOrDefault<string>() is { } value && !StartSettings.AreAddresses(value))
            {
                result.AddError($"\"{value}\" is not an address such as http://*:5080. Its host must be *, localhost or an IP address of this computer.");
            }
        });
        var dataFolder = new Option<string>("--data-folder") { Description = "Folder for all data. Existing data is not moved." };
        // PEM files, as from Let's Encrypt. A PFX file needs a password, which does not belong into a command line.
        var certificate = new Option<FileInfo>("--certificate") { Description = "Certificate for an address with https://, a PEM file with all intermediate certificates." };
        var key = new Option<FileInfo>("--certificate-key") { Description = "Private key of the certificate, a PEM file." };
        certificate.AcceptExistingOnly();
        key.AcceptExistingOnly();
        var configure = new Command(
            "configure",
            $"Changes the settings file {StartSettings.FileName} next to the program and keeps its other settings. Takes effect when AgFieldHub starts again.")
        {
            address, dataFolder, certificate, key,
        };
        configure.Validators.Add(result =>
        {
            if (result.GetResult(certificate) is null != result.GetResult(key) is null)
            {
                result.AddError("--certificate and --certificate-key belong together.");
            }
        });
        configure.SetAction(parseResult =>
        {
            var folder = parseResult.GetValue(dataFolder);
            try
            {
                StartSettings.Save(
                    AppContext.BaseDirectory,
                    parseResult.GetValue(address),
                    folder is null ? null : Path.GetFullPath(folder),
                    parseResult.GetValue(certificate) is { } file ? (file.FullName, parseResult.GetValue(key)!.FullName) : null);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SettingsException)
            {
                error.WriteLine($"The settings could not be saved: {exception.Message}");
                return 1;
            }

            output.WriteLine($"Saved {Path.Combine(AppContext.BaseDirectory, StartSettings.FileName)}.");
            return 0;
        });
        return configure;
    }

    private Command CreateStatusCommand()
    {
        var wait = new Option<int>("--wait") { Description = "Seconds to wait for AgFieldHub to answer, for example after starting it." };
        var status = new Command("status", "Checks whether AgFieldHub is running and answers. The exit code is 0 if it does.") { wait };
        status.SetAction(async (parseResult, cancellationToken) =>
        {
            var configuration = services.GetRequiredService<IConfiguration>();
            var addresses = ServerStatus.LocalAddresses(configuration);
            var answered = await ServerStatus.WaitAsync(
                addresses, ServerStatus.AllowedHost(configuration), TimeSpan.FromSeconds(parseResult.GetValue(wait)), cancellationToken);
            if (answered is not null)
            {
                output.WriteLine($"AgFieldHub answers at {answered.GetLeftPart(UriPartial.Authority)}.");
                return 0;
            }

            error.WriteLine($"AgFieldHub does not answer at {string.Join(", ", addresses.Select(address => address.GetLeftPart(UriPartial.Authority)))}.");
            return 1;
        });
        return status;
    }

    private Command CreateRestoreCommand()
    {
        var file = new Argument<string>("file") { Description = "The backup file to restore." };
        // OPS-04
        var restore = new Command(
            "restore",
            "Restores a backup into the data folder, which must be empty except for its folder \"backups\". AgFieldHub must not be running.")
        {
            file,
        };
        restore.SetAction(async (parseResult, cancellationToken) =>
        {
            var dataFolder = services.GetRequiredService<DataFolder>();
            IReadOnlyCollection<string> migrations;
            await using (var scope = services.CreateAsyncScope())
            {
                migrations = [.. scope.ServiceProvider.GetRequiredService<AgFieldHubDbContext>().Database.GetMigrations()];
            }

            try
            {
                var restored = await BackupRestore.RestoreAsync(
                    Path.GetFullPath(parseResult.GetRequiredValue(file)), dataFolder, migrations,
                    services.GetRequiredService<TimeProvider>().GetUtcNow(), cancellationToken);
                var description = restored.Description;
                output.WriteLine(
                    $"Restored the backup of {description.CreatedAt:u} (AgFieldHub {description.AgFieldHubVersion}, {description.Originals} original files) into {dataFolder.Path}.");
                if (description.Migration is { } migration && migration != migrations.Last())
                {
                    output.WriteLine("The backup was made by an older version. Its data is updated when AgFieldHub starts.");
                }

                if (restored.Postponed > 0)
                {
                    output.WriteLine(
                        $"Farms and accounts whose deletion is overdue: {restored.Postponed}. They are deleted on {restored.DeletionDueAt:u}, unless the deletion is cancelled before.");
                }

                return 0;
            }
            catch (BackupRestoreException exception)
            {
                error.WriteLine(exception.Message);
                return 1;
            }
        });
        return restore;
    }

    private static string GeneratePassword() =>
        RandomNumberGenerator.GetString("abcdefghijkmnpqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789", 20);
}
