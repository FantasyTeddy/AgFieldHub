using System.Globalization;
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

    /// <summary>The request item that holds the waiting time of a refused request.</summary>
    private static readonly object RetryAfterItem = new();

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        string? header = Request.Headers.Authorization;
        if (header is null || !header.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
        {
            RejectedRequests.SetReason(Context, "The request has no API key.");
            return AuthenticateResult.NoResult();
        }

        var key = header[Prefix.Length..].Trim();
        var check = await devices.AuthenticateAsync(key, Context.RequestAborted);
        if (check.OwnerDisabled)
        {
            RejectedRequests.SetReason(Context, "The account of this device is disabled.", check.Refused);
            // A known key of a disabled account is refused, but not counted as a guess: the devices of other accounts behind
            // the same address must not be slowed down because of it (NFR-10).
            return AuthenticateResult.Fail("The account of this device is disabled.");
        }

        if (check.Device is not { } device)
        {
            RejectedRequests.SetReason(
                Context, check.Refused is null ? "The API key is unknown." : "The API key of this device is revoked.", check.Refused);
            // Repeated invalid keys from the same address are refused with 429 until their waiting time has passed.
            // Keys are checked first, so a valid key is never affected (NFR-10); keys cannot be guessed, so checking an
            // invalid key costs an attacker nothing.
            var source = FailureThrottle.Source("apikey", Context.Connection.RemoteIpAddress);
            if (throttle.WaitingTime(source) is { } wait)
            {
                Context.Items[RetryAfterItem] = wait;
                return AuthenticateResult.Fail("Too many invalid API keys.");
            }

            throttle.RecordFailure(source);
            return AuthenticateResult.Fail("Unknown or revoked API key.");
        }

        // First, so that the log names the device if recording the contact fails.
        Context.Items[typeof(Device)] = device;

        // Shown as "last seen", and confirms a new device's first contact in the web interface (DEV-02, DEV-03).
        await devices.RecordContactAsync(device, Context.RequestAborted);

        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, device.Id.ToString()), new Claim(UserIdClaim, device.UserId.ToString())],
            SchemeName);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        if (Context.Items[RetryAfterItem] is TimeSpan wait)
        {
            Response.StatusCode = StatusCodes.Status429TooManyRequests;
            Response.Headers.RetryAfter = ((int)Math.Ceiling(wait.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
            return Task.CompletedTask;
        }

        Response.StatusCode = StatusCodes.Status401Unauthorized;
        Response.Headers.WWWAuthenticate = "ApiKey";
        return Task.CompletedTask;
    }
}
