using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;
using AgFieldHub.Storage;

namespace AgFieldHub.Host;

/// <summary>
/// After the storage is ready: creates the admin account from the configuration, or, while AgFieldHub is not set up, shows
/// the set-up code in the console and the log (ACC-01).
/// </summary>
internal sealed partial class FirstStart(IServiceProvider services, IConfiguration configuration, ILogger<FirstStart> logger) : IHostedService
{
    public const string AdminEmailKey = "AgFieldHub:Admin:Email";

    public const string AdminPasswordKey = "AgFieldHub:Admin:Password";

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var setup = scope.ServiceProvider.GetRequiredService<ServerSetup>();
        var setupCode = services.GetRequiredService<ISetupCodeStore>();
        if (!await setup.IsRequiredAsync(cancellationToken))
        {
            // A code left from before, for example after a restore, is of no use any more.
            setupCode.Delete();
            return;
        }

        var email = configuration[AdminEmailKey];
        var password = configuration[AdminPasswordKey];
        if (!string.IsNullOrWhiteSpace(email) || !string.IsNullOrEmpty(password))
        {
            await SetUpFromConfigurationAsync(setup, email, password, cancellationToken);
            return;
        }

        LogNotSetUp(logger, setupCode.GetOrCreate(), setupCode.Location);
    }

    private async Task SetUpFromConfigurationAsync(ServerSetup setup, string? email, string? password, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrEmpty(password))
        {
            throw new StorageStartException(
                "To create the admin account from the configuration, both the email address (AgFieldHub__Admin__Email) and the password (AgFieldHub__Admin__Password) are needed.");
        }

        var outcome = await setup.SetUpFromConfigurationAsync(email, password, cancellationToken);
        if (outcome.Result != SetupResult.SetUp)
        {
            var reason = outcome.Creation switch
            {
                AccountCreationResult.InvalidEmail => "the email address is not valid",
                AccountCreationResult.EmailTaken => "another account already has this email address",
                AccountCreationResult.PasswordTooShort => "the password needs at least 12 characters",
                AccountCreationResult.PasswordTooCommon => "the password is too common",
                _ => outcome.Result.ToString(),
            };
            throw new StorageStartException($"The admin account from the configuration could not be created: {reason}.");
        }

        LogAdminCreated(logger, outcome.Account!.Email);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "AgFieldHub is not set up yet. Open the web interface in a browser to create the admin account. On another computer, it asks for the set-up code {Code}, which is also in the file {File}.")]
    private static partial void LogNotSetUp(ILogger logger, string code, string file);

    [LoggerMessage(Level = LogLevel.Information, Message = "Created the admin account {Email} from the configuration.")]
    private static partial void LogAdminCreated(ILogger logger, string email);
}
