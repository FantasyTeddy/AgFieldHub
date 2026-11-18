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
    /// <summary>
    /// Resolves a conflict: for each conflicting part, the chosen value becomes current. The resolution is applied to the
    /// current version, so changes made after the conflict are kept (CON-05, architecture section 3.5). It is refused if the
    /// current version is not the one the user saw.
    /// </summary>
    public async Task<ResolveResult> ResolveConflictAsync(
        Guid userId,
        Guid fieldId,
        Guid conflictId,
        Guid expectedCurrentVersionId,
        IReadOnlyDictionary<string, ConflictChoice> choices,
        CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        using var writing = await writeLock.AcquireAsync(cancellationToken);
        await using var transaction = await store.BeginTransactionAsync(cancellationToken);

        var field = await store.FindFieldByIdAsync(userId, fieldId, cancellationToken);
        var conflict = field is null ? null : await store.FindConflictAsync(field.Id, conflictId, cancellationToken);
        if (field is null || conflict is null)
        {
            return new ResolveResult(ResolveOutcome.NotFound);
        }

        if (conflict.ResolutionVersionId is not null)
        {
            return new ResolveResult(ResolveOutcome.AlreadyResolved);
        }

        if (field.TrashedAt is not null)
        {
            return new ResolveResult(ResolveOutcome.FieldInTrash);
        }

        if (field.CurrentVersionId != expectedCurrentVersionId)
        {
            return new ResolveResult(ResolveOutcome.FieldChanged);
        }

        if (!choices.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(conflict.Parts))
        {
            return new ResolveResult(ResolveOutcome.InvalidChoices);
        }

        var versions = await store.GetVersionsAsync([conflict.VersionId, conflict.OtherVersionId, field.CurrentVersionId], cancellationToken);
        var current = versions[field.CurrentVersionId];
        var resolution = conflict.Parts
            .Select(part => new ResolutionChoice(part, choices[part] switch
            {
                ConflictChoice.Upload => conflict.VersionId,
                ConflictChoice.Other => conflict.OtherVersionId,
                _ => current.Id,
            }))
            .ToList();
        var state = VersionStates.Resolve(current.State, resolution, id => versions[id].State);

        if (FieldDifferences.Compare(current.State, state).Count == 0)
        {
            // Nothing changes: the conflict is closed with the current version, and no identical version is created.
            conflict.ResolutionVersionId = current.Id;
            AddActivity(field, ActivityKind.ConflictResolved, now, current.Id);
            await store.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new ResolveResult(ResolveOutcome.ClosedWithoutChange);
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
            Kind = VersionKind.Resolution,
            ResolvedConflictId = conflict.Id,
            ResolutionChoices = resolution,
            State = state,
        };
        store.Add(version);
        field.CurrentVersionId = version.Id;
        field.Name = state.Name;
        field.Origin = state.Origin;
        conflict.ResolutionVersionId = version.Id;
        AddActivity(field, ActivityKind.ConflictResolved, now, version.Id);

        await store.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new ResolveResult(ResolveOutcome.Resolved, version);
    }

    private void AddActivity(Field field, ActivityKind kind, DateTimeOffset at, Guid versionId) =>
        store.Add(new Activity
        {
            Id = Guid.CreateVersion7(at),
            UserId = field.UserId,
            FieldId = field.Id,
            Time = at,
            Kind = kind,
            VersionId = versionId,
        });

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
        AddActivity(field, ActivityKind.VersionRestored, now, version.Id);

        await store.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new RestoreResult(RestoreOutcome.Restored, version);
    }
}

/// <summary>Which value of a conflicting part a resolution keeps.</summary>
public enum ConflictChoice
{
    /// <summary>The value of the conflicting upload.</summary>
    Upload,

    /// <summary>The value of the other variant: the current version before the conflicting upload.</summary>
    Other,

    /// <summary>The current value, if a later version changed the part again.</summary>
    Current,
}

public enum ResolveOutcome
{
    /// <summary>A new version takes the chosen values; the conflict is closed.</summary>
    Resolved,

    /// <summary>The chosen values are the current ones; the conflict is closed without a new version.</summary>
    ClosedWithoutChange,

    /// <summary>The user has no such field, or the field no such conflict.</summary>
    NotFound,

    /// <summary>The conflict was resolved before, for example in another browser tab.</summary>
    AlreadyResolved,

    /// <summary>The field changed since the user chose; the choices may rest on outdated values.</summary>
    FieldChanged,

    /// <summary>The choices do not cover exactly the conflicting parts.</summary>
    InvalidChoices,

    FieldInTrash,
}

/// <summary>The outcome of a resolution, with the new version if one was created.</summary>
public sealed record ResolveResult(ResolveOutcome Outcome, FieldVersion? Version = null);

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
