using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;
using AgFieldHub.Core.Ports;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace AgFieldHub.WebApi;

/// <summary>
/// The bell in the header of every page (UI-03): what needs attention now, in all farms of the user (FRM-06). Nothing is
/// stored; an entry disappears when it is resolved.
/// </summary>
internal static class AttentionEndpoints
{
    public static void MapAttentionEndpoints(this RouteGroupBuilder api)
    {
        // Polled by the web interface (ADR-0017).
        api.MapGet("/attention", async Task<Ok<AttentionInfo>> (
            HttpContext context, FarmOperations farms, FieldViews views, IAccountStore accounts, IBackups backups, IUpdateCheck updates, TimeProvider time) =>
        {
            var userId = WebApiUser.GetUserId(context);
            var cancellation = context.RequestAborted;
            var ofFarms = new List<FarmAttentionInfo>();
            foreach (var (farm, role) in await farms.ListAsync(userId, cancellation))
            {
                // Nothing in it can be opened, so nothing in it needs attention.
                if (farm.DeletionDueAt is not null)
                {
                    ofFarms.Add(new FarmAttentionInfo(farm.Id, farm.Name, role, Locked: true, [], [], []));
                    continue;
                }

                var (_, pairs) = await views.SummarizeAsync(farm.Id, cancellation);
                ofFarms.Add(new FarmAttentionInfo(
                    farm.Id,
                    farm.Name,
                    role,
                    Locked: false,
                    [.. (await views.ListOpenConflictsAsync(farm.Id, cancellation))
                        .Select(conflict => new OpenConflictInfo(conflict.ConflictId, conflict.FieldId, conflict.FieldName, conflict.CreatedAt))],
                    [.. (await views.CountOpenEntriesAsync(farm.Id, cancellation))
                        .Select(count => new OpenEntriesInfo(count.FieldId, count.FieldName, count.Notices, count.AttentionEntries))],
                    DuplicateInfo.ListOf(pairs)));
            }

            // Problems of the server are for admins only.
            BackupStatusInfo? backupProblem = null;
            string? newVersion = null;
            if (await accounts.FindAsync(userId, cancellation) is { IsAdmin: true })
            {
                if (BackupStatusInfo.From(backups.GetStatus(), time.GetUtcNow()) is { Problem: not BackupProblem.None } status)
                {
                    backupProblem = status;
                }

                if (await updates.GetStatusAsync(cancellation) is { UpdateAvailable: true } update)
                {
                    newVersion = update.LatestVersion;
                }
            }

            return TypedResults.Ok(new AttentionInfo([.. ofFarms], backupProblem, newVersion));
        }).WithTags("Dashboard");
    }
}

/// <summary>
/// What needs attention: in each farm of the user the same as on its dashboard, and for admins a problem of the backups and a
/// new version.
/// </summary>
public sealed record AttentionInfo(FarmAttentionInfo[] Farms, BackupStatusInfo? Backups, string? NewVersion);

/// <summary>
/// What needs attention in a farm. Its name is null while no owner has given it one. The name, the role and whether it is
/// to be deleted tell the web interface that someone else changed them.
/// </summary>
public sealed record FarmAttentionInfo(
    Guid FarmId,
    string? FarmName,
    FarmRole Role,
    bool Locked,
    OpenConflictInfo[] Conflicts,
    OpenEntriesInfo[] OpenEntries,
    DuplicateInfo[] PossibleDuplicates);
