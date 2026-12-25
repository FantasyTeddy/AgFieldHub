using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Core.Operations;

/// <summary>
/// The main language of this server (user's choice, M4): the operator's texts are shown in it to visitors whose own
/// language is not written (ACC-10), and mails go out in it to people whose language is not known, such as invited ones.
/// </summary>
public sealed class ServerLanguage(ISettingsStore settings, WriteLock writeLock)
{
    /// <summary>The stored language, or English while there is none.</summary>
    public async Task<string> GetAsync(CancellationToken cancellationToken) =>
        (await settings.GetAsync(cancellationToken)).ServerLanguage ?? Languages.English;

    /// <summary>
    /// Stores the language of an admin if there is none yet: on an installation from before this setting, or one set up from
    /// the configuration.
    /// </summary>
    public async Task StoreIfMissingAsync(string language, CancellationToken cancellationToken)
    {
        using var writing = await writeLock.AcquireAsync(cancellationToken);
        var current = await settings.GetAsync(cancellationToken);
        if (current.ServerLanguage is null)
        {
            current.ServerLanguage = language;
            await settings.SaveAsync(current, cancellationToken);
        }
    }

    /// <summary>Changes the language. False if AgFieldHub does not have it.</summary>
    public async Task<bool> SetAsync(string? language, CancellationToken cancellationToken)
    {
        if (language is null || !Languages.IsSupported(language))
        {
            return false;
        }

        using var writing = await writeLock.AcquireAsync(cancellationToken);
        var current = await settings.GetAsync(cancellationToken);
        current.ServerLanguage = language;
        await settings.SaveAsync(current, cancellationToken);
        return true;
    }
}
