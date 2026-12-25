using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace AgFieldHub.WebApi;

/// <summary>
/// The bell in the header of every page (UI-03, user's choice in M4): what needs attention now. Nothing is stored; an entry
/// disappears when it is resolved.
/// </summary>
internal static class AttentionEndpoints
{
    public static void MapAttentionEndpoints(this RouteGroupBuilder api)
    {
        // Polled by the web interface (ADR-0017).
        api.MapGet("/attention", async Task<Ok<AttentionInfo>> (
            HttpContext context, FieldViews views, IAccountStore accounts, IBackups backups, IUpdateCheck updates, TimeProvider time) =>
        {
            var userId = WebApiUser.GetUserId(context);
            var cancellation = context.RequestAborted;
            var (_, pairs) = await views.SummarizeAsync(userId, cancellation);

            // Problems of the server are for admins only.
            BackupStatusInfo? backupProblem = null;
            string? newVersion = null;
            if (await accounts.FindAsync(userId, cancellation) is { IsAdmin: true })
            {
                if (BackupStatusInfo.From(backups.GetStatus(), time.GetUtcNow()) is { Problem: not Core.Domain.BackupProblem.None } status)
                {
                    backupProblem = status;
                }

                if (await updates.GetStatusAsync(cancellation) is { UpdateAvailable: true } update)
                {
                    newVersion = update.LatestVersion;
                }
            }

            return TypedResults.Ok(new AttentionInfo(
                [.. (await views.ListOpenConflictsAsync(userId, cancellation))
                    .Select(conflict => new OpenConflictInfo(conflict.ConflictId, conflict.FieldId, conflict.FieldName, conflict.CreatedAt))],
                [.. (await views.CountOpenEntriesAsync(userId, cancellation))
                    .Select(count => new OpenEntriesInfo(count.FieldId, count.FieldName, count.Notices, count.AttentionEntries))],
                [.. pairs
                    .Select(pair => new DuplicateInfo(pair.First.FieldId, pair.First.Name, pair.Second.FieldId, pair.Second.Name))
                    .OrderBy(pair => pair.Name, StringComparer.CurrentCulture)],
                backupProblem,
                newVersion));
        }).WithTags("Dashboard");
    }
}

/// <summary>What needs attention: the same as on the dashboard, and for admins a problem of the backups and a new version.</summary>
public sealed record AttentionInfo(
    OpenConflictInfo[] Conflicts,
    OpenEntriesInfo[] OpenEntries,
    DuplicateInfo[] PossibleDuplicates,
    BackupStatusInfo? Backups,
    string? NewVersion);
