using System.Text;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;

namespace AgFieldHub.WebApi;

/// <summary>The admin area: accounts (ACC-03, ACC-05, ACC-07). Admins see accounts, never other users' fields.</summary>
internal static class AdminEndpoints
{
    public static void MapAdminEndpoints(this RouteGroupBuilder api)
    {
        var admin = api.MapGroup("/admin").WithTags("Admin").RequireAuthorization(WebApiServiceCollectionExtensions.AdminPolicy);

        // An installation from before the server address, or one set up from the configuration, takes it from the first
        // admin who opens the admin area: an admin's browser shows the right address. The same goes for the main language.
        admin.AddEndpointFilter(async (invocation, next) =>
        {
            var context = invocation.HttpContext;
            await context.RequestServices.GetRequiredService<ServerAddress>().GetOrStoreAsync(Origin(context), context.RequestAborted);
            await StoreLanguageIfMissingAsync(context);
            return await next(invocation);
        });

        // A page of 25 accounts, newest first; the search finds names and addresses that contain it.
        admin.MapGet("/users", async Task<Ok<AdminUserPage>> (HttpContext context, IAccountStore accounts, string? search, int? page) =>
        {
            var you = WebApiUser.GetUserId(context);
            var number = Math.Max(page ?? 1, 1);
            var (list, total) = await accounts.ListAsync(search, (number - 1) * AdminUserPage.Size, AdminUserPage.Size, context.RequestAborted);
            return TypedResults.Ok(new AdminUserPage(
                list.Select(account => ToUser(account, you)).ToArray(), number, AdminUserPage.Size, total));
        });

        admin.MapGet("/users/{id:guid}", async Task<Results<Ok<AdminUser>, NotFound>> (Guid id, HttpContext context, IAccountStore accounts) =>
            await accounts.FindSummaryAsync(id, context.RequestAborted) is { } account
                ? TypedResults.Ok(ToUser(account, WebApiUser.GetUserId(context)))
                : TypedResults.NotFound());

        admin.MapPut("/users/{id:guid}/disabled", async Task<Results<NoContent, NotFound, JsonHttpResult<ApiError>>> (
            Guid id, DisabledRequest request, HttpContext context, AccountAdministration administration) =>
        {
            if (id == WebApiUser.GetUserId(context))
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.OwnAccount);
            }

            var result = request.Disabled
                ? await administration.DisableAsync(id, context.RequestAborted)
                : await administration.EnableAsync(id, context.RequestAborted);
            return ToResult(result);
        })
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict);

        // Deleting an account (ACC-09): locked at once, deleted after 7 days; cancelled until then. An admin's own account is
        // deleted in the settings, as for its other changes.
        admin.MapPost("/users/{id:guid}/deletion", async Task<Results<Ok<DeletionInfo>, NotFound, JsonHttpResult<ApiError>>> (
            Guid id, HttpContext context, AccountDeletion deletion, IAccountStore accounts, IBackgroundMailer mailer, TimeProvider time) =>
        {
            if (id == WebApiUser.GetUserId(context))
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.OwnAccount);
            }

            var (result, dueAt) = await deletion.ScheduleByAdminAsync(id, context.RequestAborted);
            switch (result)
            {
                case AccountDeletionResult.NotFound:
                    return TypedResults.NotFound();
                case AccountDeletionResult.LastAdmin:
                    return Problems.Create(StatusCodes.Status409Conflict, ProblemCode.LastAdmin);
                case AccountDeletionResult.Unchanged:
                    return Problems.Create(StatusCodes.Status409Conflict, ProblemCode.DeletionScheduled);
            }

            await DeletionMails.SendAsync(context, id, dueAt!.Value, accounts, mailer, time, byAdmin: true);
            return TypedResults.Ok(new DeletionInfo(dueAt.Value));
        })
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict);

        admin.MapDelete("/users/{id:guid}/deletion", async Task<Results<NoContent, NotFound>> (
            Guid id, HttpContext context, AccountDeletion deletion) =>
            await deletion.CancelAsync(id, context.RequestAborted) == RoleChangeResult.NotFound
                ? TypedResults.NotFound()
                : TypedResults.NoContent());

        admin.MapPut("/users/{id:guid}/admin", async Task<Results<NoContent, NotFound, JsonHttpResult<ApiError>>> (
            Guid id, AdminRoleRequest request, HttpContext context, AccountAdministration administration) =>
        {
            if (id == WebApiUser.GetUserId(context))
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.OwnAccount);
            }

            return ToResult(await administration.SetAdminAsync(id, request.IsAdmin, context.RequestAborted));
        })
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict);

        admin.MapGet("/invitations", async Task<Ok<InvitationInfo[]>> (
            HttpContext context, Invitations invitations, TimeProvider time, string? search) =>
        {
            var now = time.GetUtcNow();
            var list = await invitations.ListAsync(search, context.RequestAborted);
            return TypedResults.Ok(list.Select(invitation => InvitationInfo.From(invitation, now)).ToArray());
        });

        // With email set up, the invitation is sent (ACC-05); otherwise, or with send=false ("Show link instead"), the link
        // is returned to pass on. A failed mail returns the link too, with the mail server's reason.
        admin.MapPost("/invitations", async Task<Results<Ok<NewInvitation>, JsonHttpResult<ApiError>>> (
            InvitationRequest request, HttpContext context, Invitations invitations, EmailSetup email, IAccountStore accounts,
            TimeProvider time) =>
        {
            if (string.IsNullOrWhiteSpace(request.Email))
            {
                return Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidEmail);
            }

            var outcome = await invitations.InviteAsync(request.Email, WebApiUser.GetUserId(context), context.RequestAborted);
            return outcome switch
            {
                { Result: InvitationResult.Invited, Invitation: { } invitation, Token: { } token } =>
                    TypedResults.Ok(await DeliverInvitationAsync(context, invitation, token, send: true, email, accounts, time)),
                { Result: InvitationResult.EmailTaken } => Problems.Create(StatusCodes.Status409Conflict, ProblemCode.EmailTaken),
                _ => Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidEmail),
            };
        })
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict);

        admin.MapPost("/invitations/{id:guid}/renew", async Task<Results<Ok<NewInvitation>, NotFound>> (
            Guid id, HttpContext context, Invitations invitations, EmailSetup email, IAccountStore accounts, TimeProvider time,
            bool? send) =>
        {
            var outcome = await invitations.RenewAsync(id, context.RequestAborted);
            return outcome is { Invitation: { } invitation, Token: { } token }
                ? TypedResults.Ok(await DeliverInvitationAsync(context, invitation, token, send ?? true, email, accounts, time))
                : TypedResults.NotFound();
        });

        admin.MapDelete("/invitations/{id:guid}", async Task<Results<NoContent, NotFound>> (
            Guid id, HttpContext context, Invitations invitations) =>
            await invitations.CancelAsync(id, context.RequestAborted) ? TypedResults.NoContent() : TypedResults.NotFound());

        // The backups (OPS-03): their state, and "Back up now", which runs in the background so that a long backup does not
        // end with the timeout of a reverse proxy.
        admin.MapGet("/backups", Ok<BackupStatusInfo> (IBackups backups, TimeProvider time) =>
            TypedResults.Ok(BackupStatusInfo.From(backups.GetStatus(), time.GetUtcNow())));

        admin.MapPost("/backups", NoContent (IBackups backups) =>
        {
            // If one is being made already, that one is the answer.
            backups.Start();
            return TypedResults.NoContent();
        });

        admin.MapGet("/about", Ok<ServerInfo> (ServerInfo info) => TypedResults.Ok(info));

        // The update notice (OPS-06).
        admin.MapGet("/updates", async Task<Ok<UpdateStatus>> (HttpContext context, IUpdateCheck updates) =>
            TypedResults.Ok(await updates.GetStatusAsync(context.RequestAborted)));

        admin.MapPut("/settings/update-check", async Task<NoContent> (
            UpdateCheckSetting request, HttpContext context, IUpdateCheck updates) =>
        {
            await updates.SetEnabledAsync(request.Enabled, context.RequestAborted);
            return TypedResults.NoContent();
        });

        // The server settings of the admin area (ACC-07, ADR-0019).
        admin.MapGet("/settings", async Task<Ok<ServerSettingsInfo>> (HttpContext context, EmailSetup email) =>
            TypedResults.Ok(ServerSettingsInfo.From(await email.GetAsync(context.RequestAborted))));

        admin.MapSiteTextAdministration();

        // How long log files are kept (NFR-12): 1 to 30 days. Older files are deleted at once.
        admin.MapPut("/settings/log-retention", async Task<Results<NoContent, JsonHttpResult<ApiError>>> (
            LogRetentionRequest request, HttpContext context, LogRetention retention) =>
            await retention.SetDaysAsync(request.Days, context.RequestAborted)
                ? TypedResults.NoContent()
                : Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidLogRetention))
            .ProducesProblems(StatusCodes.Status400BadRequest);

        admin.MapPut("/settings/server-address", async Task<Results<NoContent, JsonHttpResult<ApiError>>> (
            ServerAddressRequest request, HttpContext context, ServerAddress address) =>
            await address.SetAsync(request.Address, context.RequestAborted)
                ? TypedResults.NoContent()
                : Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidServerAddress))
            .ProducesProblems(StatusCodes.Status400BadRequest);

        admin.MapPut("/settings/server-language", async Task<Results<NoContent, JsonHttpResult<ApiError>>> (
            ServerLanguageRequest request, HttpContext context, ServerLanguage language) =>
            await language.SetAsync(request.Language, context.RequestAborted)
                ? TypedResults.NoContent()
                : Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidRequest))
            .ProducesProblems(StatusCodes.Status400BadRequest);

        // Email (ACC-05): the SMTP server, switched off, and a test mail to the admin.
        admin.MapPut("/settings/email", async Task<Results<NoContent, JsonHttpResult<ApiError>>> (
            EmailSettingsRequest request, HttpContext context, EmailSetup email) =>
            await email.SaveAsync(
                new EmailInput(request.Host, request.Port, request.Security, request.User, request.Password, request.SenderAddress, request.SenderName),
                context.RequestAborted)
                ? TypedResults.NoContent()
                : Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidEmailSettings))
            .ProducesProblems(StatusCodes.Status400BadRequest);

        admin.MapDelete("/settings/email", async Task<NoContent> (HttpContext context, EmailSetup email) =>
        {
            await email.ClearAsync(context.RequestAborted);
            return TypedResults.NoContent();
        });

        admin.MapPost("/settings/email/test", async Task<Results<NoContent, JsonHttpResult<ApiError>>> (
            HttpContext context, EmailSetup email, IAccountStore accounts, ServerLanguage language) =>
        {
            var admin = (await accounts.FindAsync(WebApiUser.GetUserId(context), context.RequestAborted))!;
            try
            {
                return await email.SendAsync(EmailTexts.TestMail(admin.Email, await ServerAsync(context), admin.Language ?? await language.GetAsync(context.RequestAborted)), context.RequestAborted)
                    ? TypedResults.NoContent()
                    : Problems.Create(StatusCodes.Status400BadRequest, ProblemCode.InvalidEmailSettings);
            }
            catch (EmailException exception)
            {
                return Problems.EmailFailed(exception);
            }
        })
            .ProducesProblems(StatusCodes.Status400BadRequest, StatusCodes.Status502BadGateway);

        admin.MapPut("/settings/registration", async Task<NoContent> (
            RegistrationSetting request, HttpContext context, Registration registration) =>
        {
            await registration.SetOpenAsync(request.Open, context.RequestAborted);
            return TypedResults.NoContent();
        });

        // Whether owners of farms can bring in people without an account (FRM-03).
        admin.MapPut("/settings/owners-invite", async Task<NoContent> (
            OwnersInviteSetting request, HttpContext context, Registration registration) =>
        {
            await registration.SetOwnersInviteAsync(request.NewAccounts, context.RequestAborted);
            return TypedResults.NoContent();
        });

        // Without email, the admin passes the link on (ACC-05). It is shown once; a new one can be made at any time.
        // As invitations: sent with email set up, unless send=false; otherwise the link is returned.
        admin.MapPost("/users/{id:guid}/password-reset-link", async Task<Results<Ok<LinkInfo>, NotFound>> (
            Guid id, HttpContext context, IAccountStore accounts, EmailSetup email, ServerLanguage language, TimeProvider time, bool? send) =>
        {
            if (await accounts.FindAsync(id, context.RequestAborted) is not { } account
                || await accounts.CreatePasswordResetTokenAsync(id, context.RequestAborted, replaceEarlier: true) is not { } token)
            {
                return TypedResults.NotFound();
            }

            var expires = time.GetUtcNow() + IAccountStore.PasswordResetLifetime;
            var server = await ServerAsync(context);
            var link = PasswordResetLink(server, id, token);
            if (send ?? true)
            {
                var message = EmailTexts.PasswordResetMail(
                    account.Email, server, link, expires, time.LocalTimeZone, account.Language ?? await language.GetAsync(context.RequestAborted));
                try
                {
                    if (await email.SendAsync(message, context.RequestAborted))
                    {
                        return TypedResults.Ok(new LinkInfo(null, expires, Sent: true, SendError: null));
                    }
                }
                catch (EmailException exception)
                {
                    return TypedResults.Ok(new LinkInfo(link, expires, Sent: false, SendError: exception.Message));
                }
            }

            return TypedResults.Ok(new LinkInfo(link, expires, Sent: false, SendError: null));
        });
    }

    /// <summary>
    /// Sends an invitation with email set up, unless <paramref name="send"/> is false. Returns the link when it was not sent,
    /// so that the admin passes it on; a sent link is not returned, as the mail has it.
    /// </summary>
    private static async Task<NewInvitation> DeliverInvitationAsync(
        HttpContext context, Invitation invitation, string token, bool send, EmailSetup email, IAccountStore accounts, TimeProvider time)
    {
        var info = InvitationInfo.From(invitation, time.GetUtcNow());
        var server = await ServerAsync(context);
        var link = InvitationLink(server, token);
        if (send)
        {
            var admin = await accounts.FindAsync(WebApiUser.GetUserId(context), context.RequestAborted);
            var message = EmailTexts.InvitationMail(
                invitation.Email, admin?.Email ?? "AgFieldHub", server, link, invitation.ExpiresAt, time.LocalTimeZone,
                // The language of someone without an account is not known.
                await context.RequestServices.GetRequiredService<ServerLanguage>().GetAsync(context.RequestAborted));
            try
            {
                if (await email.SendAsync(message, context.RequestAborted))
                {
                    return new NewInvitation(info, null, Sent: true, SendError: null);
                }
            }
            catch (EmailException exception)
            {
                return new NewInvitation(info, link, Sent: false, SendError: exception.Message);
            }
        }

        return new NewInvitation(info, link, Sent: false, SendError: null);
    }

    /// <summary>
    /// The address of the page that sets a new password. The account and the token follow "#": browsers never send that
    /// part to a server, so it does not end up in the log of a reverse proxy. The page sends them in its request instead.
    /// </summary>
    /// <summary>The server address for links made in the admin area: stored, or taken from the admin's request first.</summary>
    private static Task<string> ServerAsync(HttpContext context) =>
        context.RequestServices.GetRequiredService<ServerAddress>().GetOrStoreAsync(Origin(context), context.RequestAborted);

    private static async Task StoreLanguageIfMissingAsync(HttpContext context)
    {
        if ((await context.RequestServices.GetRequiredService<ISettingsStore>().GetAsync(context.RequestAborted)).ServerLanguage is not null)
        {
            return;
        }

        await context.RequestServices.GetRequiredService<ServerLanguage>()
            .StoreIfMissingAsync(BrowserLanguage.Of(context.Request), context.RequestAborted);
    }

    internal static string PasswordResetLink(string server, Guid id, string token) =>
        $"{server}/reset-password#user={id}&token={WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token))}";

    /// <summary>The address of the page that accepts an invitation, with the token after "#" as for reset links.</summary>
    internal static string InvitationLink(string server, string token) => $"{server}/invitation#token={token}";

    /// <summary>
    /// The address of this server as the browser sees it; behind a trusted reverse proxy, the public one. Its Host header is
    /// chosen by the client, so it is used only for admins and at set-up; mails use <see cref="ServerAddress"/>.
    /// </summary>
    internal static string Origin(HttpContext context) =>
        $"{context.Request.Scheme}://{context.Request.Host}{context.Request.PathBase}";

    private static AdminUser ToUser(AccountSummary account, Guid you) => new(
        account.Id,
        account.Email,
        account.Name,
        account.IsAdmin,
        account.DisabledAt,
        CreatedAt(account.Id),
        account.Devices,
        account.Fields,
        account.Id == you,
        account.ConfirmationPending,
        account.DeletionDueAt);

    /// <summary>When an account was created: its id is a version 7 GUID, which begins with the time in milliseconds.</summary>
    private static DateTimeOffset CreatedAt(Guid id)
    {
        Span<byte> bytes = stackalloc byte[16];
        id.TryWriteBytes(bytes, bigEndian: true, out _);
        var milliseconds = 0L;
        for (var i = 0; i < 6; i++)
        {
            milliseconds = (milliseconds << 8) | bytes[i];
        }

        return DateTimeOffset.FromUnixTimeMilliseconds(milliseconds);
    }

    private static Results<NoContent, NotFound, JsonHttpResult<ApiError>> ToResult(RoleChangeResult result) => result switch
    {
        RoleChangeResult.Changed or RoleChangeResult.Unchanged => TypedResults.NoContent(),
        RoleChangeResult.LastAdmin => Problems.Create(StatusCodes.Status409Conflict, ProblemCode.LastAdmin),
        _ => TypedResults.NotFound(),
    };
}

/// <summary>
/// An account in the admin area: the number of its fields (not in the trash) and devices, never the fields themselves
/// (ACC-03). <c>IsYou</c> marks the admin's own account, which cannot be disabled here.
/// </summary>
public sealed record AdminUser(
    Guid Id, string Email, string? Name, bool IsAdmin, DateTimeOffset? DisabledAt, DateTimeOffset CreatedAt, int Devices, int Fields, bool IsYou,
    bool ConfirmationPending, DateTimeOffset? DeletionDueAt);

/// <summary>A page of the account list and the number of all matching accounts.</summary>
public sealed record AdminUserPage(AdminUser[] Users, int Page, int PageSize, int Total)
{
    /// <summary>Accounts per page.</summary>
    public const int Size = 25;
}

/// <summary>The server settings. The SMTP password is never sent back; <c>PasswordSet</c> says whether there is one.</summary>
public sealed record ServerSettingsInfo(
    bool RegistrationOpen, bool OwnersInviteNewAccounts, bool EmailConfigured, EmailSettingsInfo? Email, string? ServerAddress, string ServerLanguage, int LogRetentionDays)
{
    internal static ServerSettingsInfo From(ServerSettings settings) => new(
        settings.RegistrationOpen,
        settings.OwnersInviteNewAccounts,
        settings.EmailConfigured,
        settings.EmailConfigured
            ? new EmailSettingsInfo(
                settings.SmtpHost!, settings.SmtpPort, settings.SmtpSecurity, settings.SmtpUser, settings.SmtpPasswordProtected is not null,
                settings.SenderAddress!, settings.SenderName)
            : null,
        settings.ServerAddress,
        settings.ServerLanguage ?? Languages.English,
        settings.LogRetentionDays);
}

/// <summary>Whether AgFieldHub asks once a day for new releases (OPS-06).</summary>
public sealed record UpdateCheckSetting(bool Enabled);

public sealed record LogRetentionRequest(int Days);

public sealed record ServerAddressRequest(string? Address);

/// <summary>The main language of the server, one of the web interface's.</summary>
public sealed record ServerLanguageRequest(string? Language);

public sealed record EmailSettingsInfo(
    string Host, int Port, SmtpSecurity Security, string? User, bool PasswordSet, string SenderAddress, string? SenderName);

/// <summary>The email settings to save. A null password keeps the stored one; an empty one removes it.</summary>
public sealed record EmailSettingsRequest(
    string? Host, int Port, SmtpSecurity Security, string? User, string? Password, string? SenderAddress, string? SenderName);

/// <summary>Whether anyone can sign up (ACC-02).</summary>
public sealed record RegistrationSetting(bool Open);

/// <summary>Whether someone without an account can create one with an invitation to a farm (ACC-02, FRM-03).</summary>
public sealed record OwnersInviteSetting(bool NewAccounts);

public sealed record DisabledRequest(bool Disabled);

public sealed record AdminRoleRequest(bool IsAdmin);

/// <summary>
/// A link and until when it works. With email set up it is sent and not returned (<c>Sent</c>); otherwise the link is
/// returned to pass on, with the mail server's reason in <c>SendError</c> if sending failed.
/// </summary>
public sealed record LinkInfo(string? Link, DateTimeOffset ExpiresAt, bool Sent, string? SendError);

/// <summary>An invitation in the admin area. An expired one can be given a new link or be cancelled.</summary>
public sealed record InvitationInfo(Guid Id, string Email, DateTimeOffset ExpiresAt, bool Expired)
{
    internal static InvitationInfo From(Core.Domain.Invitation invitation, DateTimeOffset now) =>
        new(invitation.Id, invitation.Email, invitation.ExpiresAt, invitation.ExpiresAt <= now);
}

public sealed record InvitationRequest(string Email);

/// <summary>A new invitation or a new link for one: sent, or with the link that is shown once (see <see cref="LinkInfo"/>).</summary>
public sealed record NewInvitation(InvitationInfo Invitation, string? Link, bool Sent, string? SendError);

/// <summary>The state of the backups, with what needs attention (OPS-03).</summary>
public sealed record BackupStatusInfo(
    DateTimeOffset? LastBackupAt,
    int Kept,
    long TotalBytes,
    string Folder,
    bool Running,
    DateTimeOffset? FailedAt,
    string? FailureReason,
    int FailuresInARow,
    BackupProblem Problem,
    int OldAfterDays)
{
    public static BackupStatusInfo From(BackupStatus status, DateTimeOffset now) => new(
        status.LastBackupAt, status.Kept, status.TotalBytes, status.Folder, status.Running, status.FailedAt, status.FailureReason,
        status.FailuresInARow, status.Problem(now), (int)BackupStatus.OldAfter.TotalDays);
}
