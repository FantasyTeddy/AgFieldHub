using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Core.Operations;

/// <summary>
/// The first start (ACC-01): until an admin exists, AgFieldHub is not set up, and the admin account is created in the web
/// interface or from the configuration.
/// </summary>
public sealed class ServerSetup(IAccountStore accounts, ISetupCodeStore setupCode, ISettingsStore settings, WriteLock writeLock)
{
    public Task<bool> IsRequiredAsync(CancellationToken cancellationToken) => IsRequiredCoreAsync(cancellationToken);

    /// <summary>
    /// Creates the admin account from the web interface, with the set-up code. The code is needed from every computer, the
    /// server itself too: behind a reverse proxy, every request may come from the server.
    /// The address of the server as the admin's browser sees it is stored for links in mails, and
    /// the language of that browser as the main language of the server.
    /// </summary>
    public async Task<SetupOutcome> SetUpAsync(
        string email, string password, string name, string? code, string serverAddress, string language, CancellationToken cancellationToken)
    {
        using var writing = await writeLock.AcquireAsync(cancellationToken);
        if (!await IsRequiredCoreAsync(cancellationToken))
        {
            return new SetupOutcome(SetupResult.AlreadySetUp);
        }

        if (!setupCode.Matches(code))
        {
            return new SetupOutcome(SetupResult.WrongCode);
        }

        var outcome = await CreateAdminAsync(email, password, name, cancellationToken);
        if (outcome.Result == SetupResult.SetUp)
        {
            var current = await settings.GetAsync(cancellationToken);
            current.ServerAddress = ServerAddress.Normalize(serverAddress) ?? current.ServerAddress;
            current.ServerLanguage = language;
            await settings.SaveAsync(current, cancellationToken);
        }

        return outcome;
    }

    /// <summary>Creates the admin account from the configuration, for an automated installation. No code is needed. Its user
    /// is asked for the name in the web interface (FRM-07).</summary>
    public async Task<SetupOutcome> SetUpFromConfigurationAsync(string email, string password, CancellationToken cancellationToken)
    {
        using var writing = await writeLock.AcquireAsync(cancellationToken);
        return await IsRequiredCoreAsync(cancellationToken)
            ? await CreateAdminAsync(email, password, name: null, cancellationToken)
            : new SetupOutcome(SetupResult.AlreadySetUp);
    }

    private async Task<bool> IsRequiredCoreAsync(CancellationToken cancellationToken) =>
        !await accounts.AdminExistsAsync(cancellationToken);

    private async Task<SetupOutcome> CreateAdminAsync(string email, string password, string? name, CancellationToken cancellationToken)
    {
        var creation = await accounts.CreateAsync(email.Trim(), password, name, isAdmin: true, cancellationToken);
        if (creation is not { Result: AccountCreationResult.Created, Account: { } account })
        {
            return new SetupOutcome(SetupResult.Invalid, Creation: creation.Result);
        }

        // The code has served its purpose: once set up, it cannot be used again.
        setupCode.Delete();
        return new SetupOutcome(SetupResult.SetUp, account);
    }
}

/// <summary>The result of setting up; <c>Creation</c> says why the account could not be created.</summary>
public sealed record SetupOutcome(SetupResult Result, Account? Account = null, AccountCreationResult? Creation = null);

public enum SetupResult
{
    SetUp,

    /// <summary>An admin exists already.</summary>
    AlreadySetUp,

    /// <summary>The set-up code is missing or wrong.</summary>
    WrongCode,

    /// <summary>The email address or the password is not accepted; see <see cref="SetupOutcome.Creation"/>.</summary>
    Invalid,
}
