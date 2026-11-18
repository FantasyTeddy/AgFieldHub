using AgFieldHub.Core.Comparison;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Core.Operations;

/// <summary>
/// What a user does with fields in the web interface, such as restoring a version (architecture, section 3.5). Every
/// operation runs in one transaction under the same lock as the uploads of devices, so the two never interleave (ADR-0016).
/// </summary>
public sealed class FieldUserOperations(IFieldStore store, WriteLock writeLock, TimeProvider time)
{
    /// <summary>The connector recorded with versions created in the web interface.</summary>
    public const string WebConnector = "web";

    /// <summary>
    /// Restores an earlier version: a new version takes its state and becomes current. No version is changed or removed, and
    /// devices receive the restored state with their next download (VER-06).
    /// </summary>
    /// <remarks>
    /// The devices' possible bases stay as they are. A device that uploads its own, older state unchanged therefore keeps the
    /// restore; a device that changed a part the restore also changed gets a notice or a conflict, as for any change of
    /// another party (ADR-0031).
    /// </remarks>
    public async Task<RestoreResult> RestoreAsync(Guid userId, Guid fieldId, Guid versionId, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        using var writing = await writeLock.AcquireAsync(cancellationToken);
        await using var transaction = await store.BeginTransactionAsync(cancellationToken);

        var field = await store.FindFieldByIdAsync(userId, fieldId, cancellationToken);
        if (field is null)
        {
            return new RestoreResult(RestoreOutcome.NotFound);
        }

        var versions = await store.GetVersionsAsync([versionId, field.CurrentVersionId], cancellationToken);
        if (!versions.TryGetValue(versionId, out var restored) || restored.FieldId != field.Id)
        {
            return new RestoreResult(RestoreOutcome.NotFound);
        }

        if (field.TrashedAt is not null)
        {
            return new RestoreResult(RestoreOutcome.FieldInTrash);
        }

        var current = versions[field.CurrentVersionId];
        if (FieldDifferences.Compare(restored.State, current.State).Count == 0)
        {
            return new RestoreResult(RestoreOutcome.AlreadyCurrent);
        }

        var version = new FieldVersion
        {
            Id = Guid.CreateVersion7(now),
            FieldId = field.Id,
            Number = current.Number + 1,
            PredecessorId = current.Id,
            CreatedAt = now,
            UserId = userId,
            Connector = WebConnector,
            Kind = VersionKind.Restore,
            RestoredVersionId = restored.Id,
            State = restored.State,
        };
        store.Add(version);
        field.CurrentVersionId = version.Id;
        field.Name = version.State.Name;
        field.Origin = version.State.Origin;
        store.Add(new Activity
        {
            Id = Guid.CreateVersion7(now),
            UserId = field.UserId,
            FieldId = field.Id,
            Time = now,
            Kind = ActivityKind.VersionRestored,
            VersionId = version.Id,
        });

        await store.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new RestoreResult(RestoreOutcome.Restored, version);
    }
}

public enum RestoreOutcome
{
    Restored,

    /// <summary>The user has no such field, or the field has no such version.</summary>
    NotFound,

    /// <summary>The current version already has the content of the version; nothing was created.</summary>
    AlreadyCurrent,

    /// <summary>The field is in the trash; it is restored from the trash first (DEL-01).</summary>
    FieldInTrash,
}

/// <summary>The outcome of a restore, with the new version if one was created.</summary>
public sealed record RestoreResult(RestoreOutcome Outcome, FieldVersion? Version = null);
