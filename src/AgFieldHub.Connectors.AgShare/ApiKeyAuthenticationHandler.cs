using System.Security.Claims;
using System.Text.Encodings.Web;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AgFieldHub.Connectors.AgShare;

/// <summary>Authenticates devices by the header <c>Authorization: ApiKey &lt;key&gt;</c> (API-01).</summary>
internal sealed class ApiKeyAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    DeviceOperations devices,
    FailureThrottle throttle)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "AgShareApiKey";

    /// <summary>The claim that holds the id of the device's user.</summary>
    public const string UserIdClaim = "agfieldhub:user";

    private const string Prefix = "ApiKey ";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        string? header = Request.Headers.Authorization;
        if (header is null || !header.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
        {
            return AuthenticateResult.NoResult();
        }

        var key = header[Prefix.Length..].Trim();
        var device = await devices.AuthenticateAsync(key, Context.RequestAborted);
        if (device is null)
        {
            // Repeated invalid keys from the same address are slowed down; valid keys never wait (NFR-10).
            await throttle.OnFailureAsync(
                "apikey:" + (Context.Connection.RemoteIpAddress?.ToString() ?? "unknown"),
                Context.RequestAborted);
            return AuthenticateResult.Fail("Unknown or revoked API key.");
        }

        // Shown as "last seen", and confirms a new device's first contact in the web interface (DEV-02, DEV-03).
        await devices.RecordContactAsync(device, Context.RequestAborted);

        Context.Items[typeof(Device)] = device;
        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, device.Id.ToString()), new Claim(UserIdClaim, device.UserId.ToString())],
            SchemeName);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        Response.Headers.WWWAuthenticate = "ApiKey";
        return Task.CompletedTask;
    }
}
