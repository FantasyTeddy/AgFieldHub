using AgFieldHub.Core.Comparison;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Core.Operations;

/// <summary>
/// What a user does with fields in the web interface, such as restoring a version (architecture, section 3.5). Every
/// operation runs in one transaction under the same lock as the uploads of devices, so the two never interleave (ADR-0016).
/// </summary>
public sealed class FieldUserOperations(
    IFieldStore store, FarmWriteLock writeLock, TimeProvider time, IOriginalFileStore files, FormatRegistry formats)
{
    /// <summary>
    /// Resolves a conflict: for each conflicting part, the chosen value becomes current. The resolution is applied to the
    /// current version, so changes made after the conflict are kept (CON-05, architecture section 3.5). It is refused if the
    /// current version is not the one the user saw.
    /// </summary>
    public async Task<ResolveResult> ResolveConflictAsync(
        FarmAccess access,
        Guid fieldId,
        Guid conflictId,
        Guid expectedCurrentVersionId,
        IReadOnlyDictionary<string, ConflictChoice> choices,
        CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        using var writing = await writeLock.AcquireAsync(access, FarmRole.Member, cancellationToken);
        await using var transaction = await store.BeginTransactionAsync(cancellationToken);

        var field = await store.FindFieldByIdAsync(access.FarmId, fieldId, cancellationToken);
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
            AddActivity(access, field, ActivityKind.ConflictResolved, now, current.Id);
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
            UserId = access.UserId,
            Connector = WebConnector,
            Kind = VersionKind.Resolution,
            ResolvedConflictId = conflict.Id,
            ResolutionChoices = resolution,
            State = state,
        };
        store.Add(version);
        await OpenEntries.MarkChangedAsync(store, field.Id, current.State, state, now, cancellationToken);
        field.SetCurrent(version);
        conflict.ResolutionVersionId = version.Id;
        AddActivity(access, field, ActivityKind.ConflictResolved, now, version.Id);

        await store.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new ResolveResult(ResolveOutcome.Resolved, version);
    }

    /// <summary>
    /// Handles a notice or an attention entry (CON-06). Confirming a notice or dismissing an attention entry changes nothing.
    /// Restoring a notice's replaced variant, or applying an attention entry, creates a version that takes the entry's parts
    /// not changed again since; it is refused if the current version is not the one the user saw.
    /// </summary>
    public async Task<EntryResult> HandleEntryAsync(
        FarmAccess access,
        Guid fieldId,
        Guid receiptId,
        EntryKind kind,
        EntryAction action,
        Guid expectedCurrentVersionId,
        CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        using var writing = await writeLock.AcquireAsync(access, FarmRole.Member, cancellationToken);
        await using var transaction = await store.BeginTransactionAsync(cancellationToken);

        var field = await store.FindFieldByIdAsync(access.FarmId, fieldId, cancellationToken);
        var receipt = field is null ? null : (await store.GetReceiptsAsync(field.Id, [receiptId], cancellationToken)).SingleOrDefault();
        if (field is null || receipt is null || (kind == EntryKind.Notice ? receipt.NoticeParts : receipt.AttentionParts).Count == 0)
        {
            return new EntryResult(EntryOutcome.NotFound);
        }

        var current = await store.GetVersionAsync(field.CurrentVersionId, cancellationToken);
        var entry = await DescribeAsync(receipt, kind, cancellationToken);
        if (entry is not { IsOpen: true })
        {
            return new EntryResult(EntryOutcome.AlreadyHandled);
        }

        var allowed = (kind, action) switch
        {
            (EntryKind.Notice, EntryAction.Confirmed) => true,
            (EntryKind.Notice, EntryAction.MovedToTrash) => entry.CanMoveToTrash,
            (EntryKind.Notice, EntryAction.VariantRestored) => entry.CanRestoreVariant,
            (EntryKind.Attention, EntryAction.Dismissed) => true,
            (EntryKind.Attention, EntryAction.Applied) => entry.CanApply,
            _ => false,
        };
        if (!allowed)
        {
            return new EntryResult(EntryOutcome.InvalidAction);
        }

        FieldVersion? version = null;
        IReadOnlyList<string> parts = entry.OpenParts;
        // Actions that change the field rest on what the user saw: refused if it changed since, or is in the trash.
        if (action is EntryAction.VariantRestored or EntryAction.Applied or EntryAction.MovedToTrash)
        {
            if (field.TrashedAt is not null)
            {
                return new EntryResult(EntryOutcome.FieldInTrash);
            }

            if (field.CurrentVersionId != expectedCurrentVersionId)
            {
                return new EntryResult(EntryOutcome.FieldChanged);
            }
        }

        if (action is EntryAction.VariantRestored or EntryAction.Applied)
        {

            version = action == EntryAction.VariantRestored
                ? await RestoreVariantAsync(entry, current, access.UserId, now, cancellationToken)
                : await ApplyAsync(entry, current, access.UserId, now, cancellationToken);
            if (action == EntryAction.VariantRestored)
            {
                parts = entry.RestorableParts;
            }

            if (version is not null)
            {
                store.Add(version);
                await OpenEntries.MarkChangedAsync(store, field.Id, current.State, version.State, now, cancellationToken);
                field.SetCurrent(version);
            }
        }

        Handle(receipt, kind, new EntryHandling(action, now, access.UserId, parts, version?.Id));
        if (action == EntryAction.MovedToTrash)
        {
            Trash(access, field, now);
        }
        else
        {
            AddActivity(access, field, ActivityOf(action), now, version?.Id ?? current.Id);
        }
        await store.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new EntryResult(EntryOutcome.Handled, version);
    }

    /// <summary>
    /// Confirms the given notices and dismisses the given attention entries of a field, all at once ("Confirm all"). Only the
    /// entries the user saw are handled; entries that are handled or moot by now are left out. Returns the number handled, or
    /// null if the farm has no such field.
    /// </summary>
    public async Task<int?> ConfirmAllAsync(
        FarmAccess access, Guid fieldId, IReadOnlyCollection<(Guid ReceiptId, EntryKind Kind)> entries, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        using var writing = await writeLock.AcquireAsync(access, FarmRole.Member, cancellationToken);
        await using var transaction = await store.BeginTransactionAsync(cancellationToken);

        var field = await store.FindFieldByIdAsync(access.FarmId, fieldId, cancellationToken);
        if (field is null)
        {
            return null;
        }

        var current = await store.GetVersionAsync(field.CurrentVersionId, cancellationToken);
        var receipts = (await store.GetReceiptsAsync(field.Id, [.. entries.Select(entry => entry.ReceiptId).Distinct()], cancellationToken))
            .ToDictionary(receipt => receipt.Id);
        var handled = 0;
        foreach (var (receiptId, kind) in entries.Distinct())
        {
            if (!receipts.TryGetValue(receiptId, out var receipt)
                || await DescribeAsync(receipt, kind, cancellationToken) is not { IsOpen: true } entry)
            {
                continue;
            }

            var action = kind == EntryKind.Notice ? EntryAction.Confirmed : EntryAction.Dismissed;
            Handle(receipt, kind, new EntryHandling(action, now, access.UserId, entry.OpenParts, null));
            AddActivity(access, field, ActivityOf(action), now, current.Id);
            handled++;
        }

        await store.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return handled;
    }

    private async Task<FieldEntry?> DescribeAsync(Receipt receipt, EntryKind kind, CancellationToken cancellationToken) =>
        receipt.CurrentVersionId is { } id ? FieldEntry.Describe(receipt, kind, await store.GetVersionAsync(id, cancellationToken)) : null;

    /// <summary>A version that takes the notice's open parts from the variant the upload replaced, or null if nothing changes.</summary>
    private async Task<FieldVersion?> RestoreVariantAsync(
        FieldEntry entry, FieldVersion current, Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var other = await store.GetVersionAsync(entry.OtherVersionId!.Value, cancellationToken);
        var choices = entry.RestorableParts.Select(part => new ResolutionChoice(part, other.Id)).ToList();
        var state = VersionStates.Resolve(current.State, choices, _ => other.State);
        return FieldDifferences.Compare(current.State, state).Count == 0
            ? null
            : NewVersion(current, userId, now, VersionKind.VariantRestored, state, choices: choices);
    }

    /// <summary>
    /// A version that takes the attention entry's open parts from the uploaded original, like an upload's combination record,
    /// or null if nothing changes.
    /// </summary>
    private async Task<FieldVersion?> ApplyAsync(
        FieldEntry entry, FieldVersion current, Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var hash = entry.Receipt.OriginalHash!;
        var format = await store.FindOriginalFormatAsync(hash, cancellationToken)
            ?? throw new InvalidOperationException($"The original {hash} of receipt {entry.Receipt.Id} is missing.");
        var received = formats.GetReader(format).Read(await files.ReadAsync(hash, cancellationToken), current.State).State;
        var state = VersionStates.Compose(received, current.State, entry.OpenParts);
        return FieldDifferences.Compare(current.State, state).Count == 0
            ? null
            : NewVersion(current, userId, now, VersionKind.AttentionApplied, state, originalHash: hash, takenParts: entry.OpenParts);
    }

    private static FieldVersion NewVersion(
        FieldVersion current,
        Guid userId,
        DateTimeOffset now,
        VersionKind kind,
        FieldState state,
        IReadOnlyList<ResolutionChoice>? choices = null,
        string? originalHash = null,
        IReadOnlyList<string>? takenParts = null) => new()
        {
            ResolutionChoices = choices,
            OriginalHash = originalHash,
            TakenParts = takenParts,
            Id = Guid.CreateVersion7(now),
            FieldId = current.FieldId,
            Number = current.Number + 1,
            PredecessorId = current.Id,
            CreatedAt = now,
            UserId = userId,
            Connector = WebConnector,
            Kind = kind,
            State = state,
        };

    private static void Handle(Receipt receipt, EntryKind kind, EntryHandling handling)
    {
        if (kind == EntryKind.Notice)
        {
            receipt.NoticeHandling = handling;
        }
        else
        {
            receipt.AttentionHandling = handling;
        }

        receipt.UpdateOpenEntries();
    }

    private static ActivityKind ActivityOf(EntryAction action) => action switch
    {
        EntryAction.Confirmed => ActivityKind.NoticeConfirmed,
        EntryAction.VariantRestored => ActivityKind.VariantRestored,
        EntryAction.Applied => ActivityKind.AttentionApplied,
        _ => ActivityKind.AttentionDismissed,
    };

    /// <summary>
    /// Moves a field to the trash in the web interface (DEL-01). Devices no longer list or download it; an upload restores it
    /// (DEL-02).
    /// </summary>
    public async Task<TrashOutcome> MoveToTrashAsync(FarmAccess access, Guid fieldId, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        using var writing = await writeLock.AcquireAsync(access, FarmRole.Member, cancellationToken);
        await using var transaction = await store.BeginTransactionAsync(cancellationToken);

        var field = await store.FindFieldByIdAsync(access.FarmId, fieldId, cancellationToken);
        if (field is null)
        {
            return TrashOutcome.NotFound;
        }

        if (field.TrashedAt is not null)
        {
            return TrashOutcome.AlreadyInTrash;
        }

        Trash(access, field, now);
        await store.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return TrashOutcome.Done;
    }

    /// <summary>Restores a field from the trash (DEL-01). It comes back with its full history; no version is created.</summary>
    public async Task<TrashOutcome> RestoreFromTrashAsync(FarmAccess access, Guid fieldId, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        using var writing = await writeLock.AcquireAsync(access, FarmRole.Member, cancellationToken);
        await using var transaction = await store.BeginTransactionAsync(cancellationToken);

        var field = await store.FindFieldByIdAsync(access.FarmId, fieldId, cancellationToken);
        if (field is null)
        {
            return TrashOutcome.NotFound;
        }

        if (field.TrashedAt is null)
        {
            return TrashOutcome.NotInTrash;
        }

        field.TrashedAt = null;
        field.TrashedByDeviceId = null;
        AddActivity(access, field, ActivityKind.TrashRestored, now, field.CurrentVersionId);
        await store.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return TrashOutcome.Done;
    }

    /// <summary>
    /// Removes a field in the trash permanently, with everything that belongs to it (DEL-03). Only fields in the trash can be
    /// removed, so that removing always takes two steps, and only if it is still the trash entry the user saw: a field that an
    /// upload restored and a device deleted again meanwhile may hold work the user has not seen.
    /// </summary>
    public async Task<TrashOutcome> DeletePermanentlyAsync(
        FarmAccess access, Guid fieldId, DateTimeOffset seenTrashedAt, CancellationToken cancellationToken)
    {
        using var writing = await writeLock.AcquireAsync(access, FarmRole.Owner, cancellationToken);
        await using var transaction = await store.BeginTransactionAsync(cancellationToken);

        var field = await store.FindFieldByIdAsync(access.FarmId, fieldId, cancellationToken);
        if (field is null)
        {
            return TrashOutcome.NotFound;
        }

        if (field.TrashedAt is null)
        {
            return TrashOutcome.NotInTrash;
        }

        if (field.TrashedAt != seenTrashedAt)
        {
            return TrashOutcome.TrashChanged;
        }

        await store.DeleteFieldPermanentlyAsync(field.Id, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return TrashOutcome.Done;
    }

    /// <summary>
    /// Empties the trash: removes the given fields permanently, if they are still the trash entries the user saw (DEL-03).
    /// A field a device deleted meanwhile, or one restored and deleted again, is not removed unseen. Returns how many were
    /// removed.
    /// </summary>
    public async Task<int> EmptyTrashAsync(
        FarmAccess access, IReadOnlyDictionary<Guid, DateTimeOffset> seen, CancellationToken cancellationToken)
    {
        using var writing = await writeLock.AcquireAsync(access, FarmRole.Owner, cancellationToken);
        await using var transaction = await store.BeginTransactionAsync(cancellationToken);

        var removed = 0;
        foreach (var field in await store.ListTrashedFieldsAsync(access.FarmId, cancellationToken))
        {
            if (seen.TryGetValue(field.Id, out var trashedAt) && field.TrashedAt == trashedAt)
            {
                await store.DeleteFieldPermanentlyAsync(field.Id, cancellationToken);
                removed++;
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return removed;
    }

    /// <summary>
    /// Marks two of the farm's fields as not the same field (VER-07). They are no longer shown as possible duplicates until one
    /// of them changes its name or boundary. Returns false if the farm has no such two fields outside the trash.
    /// </summary>
    public async Task<bool> DismissDuplicateAsync(FarmAccess access, Guid fieldId, Guid otherFieldId, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        using var writing = await writeLock.AcquireAsync(access, FarmRole.Member, cancellationToken);
        await using var transaction = await store.BeginTransactionAsync(cancellationToken);

        var (first, second) = fieldId.CompareTo(otherFieldId) < 0 ? (fieldId, otherFieldId) : (otherFieldId, fieldId);
        var a = await store.FindFieldByIdAsync(access.FarmId, first, cancellationToken);
        var b = await store.FindFieldByIdAsync(access.FarmId, second, cancellationToken);
        if (first == second || a is null || b is null || a.TrashedAt is not null || b.TrashedAt is not null)
        {
            return false;
        }

        var states = await store.GetVersionsAsync([a.CurrentVersionId, b.CurrentVersionId], cancellationToken);
        await store.RemoveDismissedDuplicateAsync(first, second, cancellationToken);
        store.Add(new DismissedDuplicate
        {
            Id = Guid.CreateVersion7(now),
            FarmId = access.FarmId,
            FieldId = first,
            OtherFieldId = second,
            FieldFingerprint = DuplicateFingerprint.Of(states[a.CurrentVersionId].State),
            OtherFingerprint = DuplicateFingerprint.Of(states[b.CurrentVersionId].State),
            DismissedAt = now,
        });
        await store.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private void Trash(FarmAccess access, Field field, DateTimeOffset now)
    {
        // TrashedByDeviceId stays null: the user moves the field, and a field outside the trash has no deleting device.
        field.TrashedAt = now;
        store.Add(new Activity
        {
            Id = Guid.CreateVersion7(now),
            FarmId = field.FarmId,
            UserId = access.UserId,
            FieldId = field.Id,
            Time = now,
            Kind = ActivityKind.Deletion,
        });
    }

    private void AddActivity(FarmAccess access, Field field, ActivityKind kind, DateTimeOffset at, Guid versionId) =>
        store.Add(new Activity
        {
            Id = Guid.CreateVersion7(at),
            FarmId = field.FarmId,
            UserId = access.UserId,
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
    public async Task<RestoreResult> RestoreAsync(FarmAccess access, Guid fieldId, Guid versionId, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        using var writing = await writeLock.AcquireAsync(access, FarmRole.Member, cancellationToken);
        await using var transaction = await store.BeginTransactionAsync(cancellationToken);

        var field = await store.FindFieldByIdAsync(access.FarmId, fieldId, cancellationToken);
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
            UserId = access.UserId,
            Connector = WebConnector,
            Kind = VersionKind.Restore,
            RestoredVersionId = restored.Id,
            State = restored.State,
        };
        store.Add(version);
        await OpenEntries.MarkChangedAsync(store, field.Id, current.State, restored.State, now, cancellationToken);
        field.SetCurrent(version);
        AddActivity(access, field, ActivityKind.VersionRestored, now, version.Id);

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

    /// <summary>The farm has no such field, or the field no such conflict.</summary>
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

    /// <summary>The farm has no such field, or the field has no such version.</summary>
    NotFound,

    /// <summary>The current version already has the content of the version; nothing was created.</summary>
    AlreadyCurrent,

    /// <summary>The field is in the trash; it is restored from the trash first (DEL-01).</summary>
    FieldInTrash,
}

/// <summary>The outcome of a restore, with the new version if one was created.</summary>
public sealed record RestoreResult(RestoreOutcome Outcome, FieldVersion? Version = null);

/// <summary>The outcome of handling a notice or an attention entry.</summary>
public enum EntryOutcome
{
    /// <summary>The entry was handled, with a new version if the action created one.</summary>
    Handled,

    /// <summary>The farm has no such field, or the field no such entry.</summary>
    NotFound,

    /// <summary>The entry was handled before, or all its parts were changed again since, so it is closed.</summary>
    AlreadyHandled,

    /// <summary>The action does not fit the entry, for example applying a notice.</summary>
    InvalidAction,

    /// <summary>The field changed since the user saw it; the action may rest on outdated values.</summary>
    FieldChanged,

    FieldInTrash,
}

/// <summary>The outcome of handling an entry, with the new version if one was created.</summary>
public sealed record EntryResult(EntryOutcome Outcome, FieldVersion? Version = null);

/// <summary>The outcome of moving a field to or from the trash, or of removing it.</summary>
public enum TrashOutcome
{
    Done,

    /// <summary>The farm has no such field.</summary>
    NotFound,

    AlreadyInTrash,

    NotInTrash,

    /// <summary>The field left the trash and came back since the user saw it, so it may hold work the user has not seen.</summary>
    TrashChanged,
}
