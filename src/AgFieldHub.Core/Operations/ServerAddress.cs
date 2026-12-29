using AgFieldHub.Core.Ports;

namespace AgFieldHub.Core.Operations;

/// <summary>
/// The address of the server for links in mails (ACC-05). Mails sent on behalf of anonymous requests use only the stored
/// address: their Host header could lead the link, with its token, to another site.
/// </summary>
public sealed class ServerAddress(ISettingsStore settings, WriteLock writeLock)
{
    /// <summary>The stored address, or null if no admin has opened the admin area yet.</summary>
    public async Task<string?> GetAsync(CancellationToken cancellationToken) =>
        (await settings.GetAsync(cancellationToken)).ServerAddress;

    /// <summary>
    /// The stored address; if there is none, the given one, as an admin's browser sees the server, is stored first.
    /// </summary>
    public async Task<string> GetOrStoreAsync(string fromAdmin, CancellationToken cancellationToken)
    {
        if (await GetAsync(cancellationToken) is { } stored)
        {
            return stored;
        }

        using var writing = await writeLock.AcquireAsync(cancellationToken);
        var current = await settings.GetAsync(cancellationToken);
        if (current.ServerAddress is null && Normalize(fromAdmin) is { } address)
        {
            current.ServerAddress = address;
            await settings.SaveAsync(current, cancellationToken);
        }

        return current.ServerAddress ?? fromAdmin;
    }

    /// <summary>Changes the address. False if it is not an http or https address without query or fragment.</summary>
    public async Task<bool> SetAsync(string? value, CancellationToken cancellationToken)
    {
        if (Normalize(value) is not { } address)
        {
            return false;
        }

        using var writing = await writeLock.AcquireAsync(cancellationToken);
        var current = await settings.GetAsync(cancellationToken);
        current.ServerAddress = address;
        await settings.SaveAsync(current, cancellationToken);
        return true;
    }

    /// <summary>The address as it is stored, for example "https://hub.example.com/farm"; null if it is not one.</summary>
    public static string? Normalize(string? value) =>
        Uri.TryCreate(value?.Trim(), UriKind.Absolute, out var uri)
        && uri.Scheme is "http" or "https"
        && uri.UserInfo.Length == 0
        && uri.Query.Length == 0
        && uri.Fragment.Length == 0
        && uri.Host.Length > 0
            ? uri.GetLeftPart(UriPartial.Path).TrimEnd('/')
            : null;
}
