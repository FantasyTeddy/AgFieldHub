using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace AgFieldHub.WebApi;

/// <summary>
/// Why a request failed. The web interface shows a translated text for each code, so the server sends no texts (ADR-0010).
/// </summary>
public enum ProblemCode
{
    /// <summary>A request that changes data had no valid antiforgery token.</summary>
    Antiforgery,

    /// <summary>The email address or password is wrong, or the account is locked after too many failures.</summary>
    InvalidLogin,

    /// <summary>The email address and password are right, but an admin disabled the account (ACC-07).</summary>
    AccountDisabled,

    /// <summary>The email address and password are right, but the address of the new account is not confirmed yet (ACC-02).</summary>
    EmailNotConfirmed,

    /// <summary>
    /// The email address and password are right, but the account is to be deleted; the time follows in the detail, and the
    /// login can cancel the deletion (ACC-09).
    /// </summary>
    DeletionScheduled,

    /// <summary>The log retention is outside 1 to 30 days (NFR-12).</summary>
    InvalidLogRetention,

    /// <summary>A text of the operator is longer than allowed (ACC-10).</summary>
    TextTooLong,

    /// <summary>The server address is not an http or https address without query or fragment.</summary>
    InvalidServerAddress,

    /// <summary>The set-up code is missing or wrong (ACC-01).</summary>
    WrongSetupCode,

    /// <summary>AgFieldHub is set up already: an admin account exists (ACC-01).</summary>
    AlreadySetUp,

    /// <summary>The email settings are incomplete: a server, a port from 1 to 65535 and a valid sender address are needed.</summary>
    InvalidEmailSettings,

    /// <summary>Sending a mail failed; <c>Detail</c> has the mail server's reason (ACC-05).</summary>
    EmailFailed,

    /// <summary>Accounts are created by invitation only on this server (ACC-02).</summary>
    RegistrationClosed,

    /// <summary>The invitation to a farm is only for people who have an account already (ACC-02).</summary>
    AccountNeeded,

    /// <summary>The change would leave the server without an active admin (ACC-03).</summary>
    LastAdmin,

    /// <summary>Admins cannot disable their own account or take away their own role in the admin area.</summary>
    OwnAccount,

    /// <summary>The link is unknown, has expired, or was used already.</summary>
    InvalidLink,

    /// <summary>The request is incomplete or has invalid values.</summary>
    InvalidRequest,

    /// <summary>The name of a person or a farm is empty or longer than 100 characters (FRM-07).</summary>
    InvalidName,

    /// <summary>The account has no name yet; everything else has to wait for it (FRM-07).</summary>
    NameRequired,

    /// <summary>Only owners of the farm can do this (FRM-02).</summary>
    OwnerRequired,

    /// <summary>The farm would be left without an owner (FRM-02).</summary>
    LastOwner,

    /// <summary>The farm is to be deleted; until then, nothing in it can be opened (FRM-08).</summary>
    FarmLocked,

    /// <summary>
    /// Deleting the account would leave a farm without an owner, or the choices for the farms no longer fit them (FRM-05).
    /// </summary>
    FarmsNeedChoice,

    /// <summary>The person is not a member of the farm, for example because another owner removed them before.</summary>
    NotAMember,

    /// <summary>A member of the farm has this email address, or the user is a member already (FRM-03).</summary>
    AlreadyMember,

    /// <summary>The user owns the highest number of farms (FRM-01).</summary>
    TooManyFarms,

    /// <summary>The farm has the highest number of open invitations (FRM-03).</summary>
    TooManyInvitations,

    /// <summary>The invitation to the farm was used or cancelled (FRM-03).</summary>
    InvitationGone,

    /// <summary>A device name is empty or longer than 100 characters.</summary>
    InvalidDeviceName,

    /// <summary>The device sent something, so the history refers to it and it cannot be deleted (DEV-01).</summary>
    DeviceInHistory,

    /// <summary>The current version of the field already has this content; nothing was restored.</summary>
    AlreadyCurrent,

    /// <summary>The field changed since the page was loaded; the choice may rest on outdated values.</summary>
    FieldChanged,

    /// <summary>The conflict was resolved before, for example in another browser tab.</summary>
    AlreadyResolved,

    /// <summary>The notice or attention entry was handled before, or all its parts were changed again since.</summary>
    AlreadyHandled,

    /// <summary>The current password is wrong (or the account is locked after too many wrong passwords).</summary>
    WrongPassword,

    /// <summary>The email address is not valid.</summary>
    InvalidEmail,

    /// <summary>Another account has this email address.</summary>
    EmailTaken,

    /// <summary>The new password has fewer than 12 characters (ADR-0018).</summary>
    PasswordTooShort,

    /// <summary>The new password is on the list of commonly used passwords (ADR-0018).</summary>
    PasswordTooCommon,

    /// <summary>The field is not in the trash; only fields in the trash can be restored from it or removed permanently.</summary>
    NotInTrash,

    /// <summary>The field was restored and deleted again since the page was loaded; it may hold work the user has not seen.</summary>
    TrashChanged,

    /// <summary>The field is in the trash; it has to be restored from the trash first.</summary>
    FieldInTrash,

    /// <summary>Too many failed attempts from this address; <c>RetryAfterSeconds</c> says when to try again (NFR-10).</summary>
    TooManyAttempts,

    /// <summary>The file to import is damaged or has another format (IO-07).</summary>
    ImportNotReadable,

    /// <summary>A part of the shapefile is missing; <c>Detail</c> is its ending, for example ".prj" (IO-09).</summary>
    ImportPartMissing,

    /// <summary>The zip file contains more than one shapefile (IO-09).</summary>
    ImportSeveralFiles,

    /// <summary>The coordinate system of the file is not supported; <c>Detail</c> is its name (IO-09).</summary>
    ImportCoordinateSystem,

    /// <summary>The file to import contains no areas (IO-07).</summary>
    ImportNoAreas,

    /// <summary>The file to import is larger than allowed, also when unpacked (IO-07).</summary>
    ImportTooLarge,
}

/// <summary>
/// The body of a failed request. <c>RetryAfterSeconds</c> is set for <see cref="ProblemCode.TooManyAttempts"/>;
/// <c>Detail</c> for <see cref="ProblemCode.EmailFailed"/>: the mail server's reason, which is technical and not translated, and for
/// problems with a file to import: what the texts name.
/// <c>Farms</c> for <see cref="ProblemCode.DeletionScheduled"/>: the names of the farms deleted together with the account.
/// </summary>
public sealed record ApiError(ProblemCode Code, int? RetryAfterSeconds = null, string? Detail = null, string?[]? Farms = null);

internal static class Problems
{
    public static JsonHttpResult<ApiError> Create(int statusCode, ProblemCode code) =>
        TypedResults.Json(new ApiError(code), statusCode: statusCode);

    /// <summary>403: the account is to be deleted at the given time, together with the farms (ACC-09).</summary>
    public static JsonHttpResult<ApiError> DeletionScheduled(DateTimeOffset dueAt, string?[] farms) =>
        TypedResults.Json(
            new ApiError(ProblemCode.DeletionScheduled, Detail: dueAt.ToString("O", System.Globalization.CultureInfo.InvariantCulture), Farms: farms),
            statusCode: StatusCodes.Status403Forbidden);

    /// <summary>502: the mail server refused or could not be reached; the reason is passed on for the admin.</summary>
    public static JsonHttpResult<ApiError> EmailFailed(Core.Ports.EmailException exception) =>
        TypedResults.Json(new ApiError(ProblemCode.EmailFailed, Detail: exception.Message), statusCode: StatusCodes.Status502BadGateway);

    /// <summary>429 with the waiting time, also in the Retry-After header.</summary>
    public static JsonHttpResult<ApiError> TooManyAttempts(HttpContext context, TimeSpan wait)
    {
        var seconds = (int)Math.Ceiling(wait.TotalSeconds);
        context.Response.Headers.RetryAfter = seconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return TypedResults.Json(new ApiError(ProblemCode.TooManyAttempts, seconds), statusCode: StatusCodes.Status429TooManyRequests);
    }

    /// <summary>Describes the failures of an endpoint in the OpenAPI description.</summary>
    public static RouteHandlerBuilder ProducesProblems(this RouteHandlerBuilder builder, params int[] statusCodes)
    {
        foreach (var statusCode in statusCodes)
        {
            builder.Produces<ApiError>(statusCode);
        }

        return builder;
    }
}
