using AgFieldHub.Core.Comparison;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Core.Operations;

/// <summary>A field in the list and on the map (UI-04).</summary>
public sealed record FieldListItem(
    Guid Id,
    string Name,
    Boundary? Boundary,
    double Area,
    DateTimeOffset LastChangedAt,
    int OpenConflicts,
    IReadOnlyList<Guid> PossibleDuplicates,
    int OpenEntries);

/// <summary>
/// A field with its history (UI-05). <c>Changes</c> holds, for each version, how it differs from its predecessor; the first
/// version adds every part.
/// </summary>
public sealed record FieldView(
    Field Field,
    FieldVersion Current,
    double Area,
    IReadOnlyList<UploadGroup> History,
    IReadOnlyDictionary<Guid, IReadOnlyList<PartDifference>> Changes,
    int OpenConflicts,
    IReadOnlyDictionary<Guid, Activity?> RestoredFromTrash);

/// <summary>A field in the trash (DEL-01), with its current state.</summary>
public sealed record TrashItem(Field Field, FieldState State, double Area);

/// <summary>A version compared with the current version (UI-05). <c>Differences</c> says how the current version differs from it.</summary>
public sealed record VersionView(FieldVersion Version, FieldVersion Current, IReadOnlyList<PartDifference> Differences)
{
    /// <summary>The area of the version, or 0 without a boundary.</summary>
    public double Area => FieldViews.AreaOf(Version.State);
}

/// <summary>
/// An open conflict in a list, for example for the count of the bell on every page (UI-03), with the conflicting parts and the
/// devices of the upload and of the other variant (null: the web interface).
/// </summary>
public sealed record OpenConflict(
    Guid ConflictId,
    Guid FieldId,
    string FieldName,
    DateTimeOffset CreatedAt,
    IReadOnlyList<string> Parts,
    Guid? UploadDeviceId,
    Guid? OtherDeviceId);

/// <summary>
/// An open conflict with its two variants (CON-04). For each conflicting part, <c>InUse</c> says which variant's value the
/// current version has, or <see cref="ConflictChoice.Current"/> if a later version changed the part again, so that the
/// current value is a third choice.
/// </summary>
public sealed record ConflictView(
    Conflict Conflict,
    Guid CurrentVersionId,
    FieldVersion Upload,
    FieldVersion Other,
    IReadOnlyList<(string Part, ConflictChoice InUse)> Parts);

/// <summary>Views of the user's fields for the web interface. They never change data.</summary>
public sealed class FieldViews(IFieldReadStore store, IOriginalFileStore files, FormatRegistry formats, DuplicateCache duplicateCache)
{
    public async Task<IReadOnlyList<FieldListItem>> ListAsync(Guid userId, CancellationToken cancellationToken)
    {
        var fields = await store.ListFieldsAsync(userId, cancellationToken);
        var stamps = fields.Select(overview => new FieldStamp(overview.Field.Id, overview.State.Name, overview.Field.CurrentVersionId)).ToList();
        var pairs = (await duplicateCache.GetAsync(userId, stamps, () => Task.FromResult(fields)))
            .Without(await store.ListDismissedDuplicatesAsync(userId, cancellationToken));
        var duplicates = new Dictionary<Guid, List<Guid>>();
        foreach (var (first, second) in pairs)
        {
            (duplicates.TryGetValue(first, out var list) ? list : duplicates[first] = []).Add(second);
            (duplicates.TryGetValue(second, out var other) ? other : duplicates[second] = []).Add(first);
        }

        // Open notices and attention entries, for the field list's status and filter (CON-06, UI-04).
        var entries = (await store.CountOpenEntriesAsync(userId, cancellationToken))
            .ToDictionary(count => count.FieldId, count => count.Notices + count.AttentionEntries);

        return [.. fields.Select(overview => new FieldListItem(
            overview.Field.Id,
            overview.State.Name,
            overview.State.Boundary,
            AreaOf(overview.State),
            overview.LastChangedAt,
            overview.OpenConflicts,
            duplicates.GetValueOrDefault(overview.Field.Id) ?? [],
            entries.GetValueOrDefault(overview.Field.Id)))];
    }

    public async Task<FieldView?> GetAsync(Guid userId, Guid fieldId, CancellationToken cancellationToken)
    {
        var field = await store.FindFieldAsync(userId, fieldId, cancellationToken);
        if (field is null)
        {
            return null;
        }

        var versions = await store.GetVersionsAsync(field.Id, cancellationToken);
        var byId = versions.ToDictionary(version => version.Id);
        // Reads take no lock: if the field is removed permanently between the reads, it is not found.
        if (!byId.TryGetValue(field.CurrentVersionId, out var current))
        {
            return null;
        }

        var changes = versions.ToDictionary(
            version => version.Id,
            version => version.PredecessorId is { } predecessor
                ? FieldDifferences.Compare(byId[predecessor].State, version.State)
                : FieldDifferences.Added(version.State));

        // Versions with which an upload restored the field from the trash, each with the deletion it undid (DEL-02).
        var trashActivities = await store.GetActivitiesAsync(
            field.Id, [ActivityKind.Deletion, ActivityKind.Restoration], cancellationToken);
        var restoredFromTrash = new Dictionary<Guid, Activity?>();
        Activity? lastDeletion = null;
        foreach (var activity in trashActivities)
        {
            if (activity.Kind == ActivityKind.Deletion)
            {
                lastDeletion = activity;
            }
            else if (activity.VersionId is { } restoringVersion)
            {
                restoredFromTrash[restoringVersion] = lastDeletion;
                lastDeletion = null;
            }
        }

        return new FieldView(
            field,
            current,
            AreaOf(current.State),
            VersionHistory.Group(versions),
            changes,
            await store.CountOpenConflictsAsync(field.Id, cancellationToken),
            restoredFromTrash);
    }

    /// <summary>
    /// The number of the user's fields outside the trash and the pairs of possible duplicates the user has not dismissed, with
    /// their names; cheap while the fields do not change (NFR-03, UI-02).
    /// </summary>
    public async Task<(int FieldCount, IReadOnlyList<(FieldStamp First, FieldStamp Second)> Duplicates)> SummarizeAsync(
        Guid userId, CancellationToken cancellationToken)
    {
        var stamps = await store.ListFieldStampsAsync(userId, cancellationToken);
        var byId = stamps.ToDictionary(stamp => stamp.FieldId);
        var pairs = (await duplicateCache.GetAsync(userId, stamps, () => store.ListFieldsAsync(userId, cancellationToken)))
            .Without(await store.ListDismissedDuplicatesAsync(userId, cancellationToken));
        return (stamps.Count, [.. pairs
            .Where(pair => byId.ContainsKey(pair.First) && byId.ContainsKey(pair.Second))
            .Select(pair => (byId[pair.First], byId[pair.Second]))]);
    }

    /// <summary>The open notices and attention entries of the user's fields, per field (CON-06, UI-02).</summary>
    public Task<IReadOnlyList<OpenEntryCount>> CountOpenEntriesAsync(Guid userId, CancellationToken cancellationToken) =>
        store.CountOpenEntriesAsync(userId, cancellationToken);

    /// <summary>The user's most recent activity, newest first (UI-02).</summary>
    public Task<IReadOnlyList<ActivityEntry>> ListRecentActivityAsync(Guid userId, int limit, CancellationToken cancellationToken) =>
        store.ListRecentActivityAsync(userId, limit, cancellationToken);

    /// <summary>The fields one of the user's devices changed most recently, each with the last change, newest first (DEV-06).</summary>
    public Task<IReadOnlyList<ActivityEntry>> ListLastChangesAsync(Guid userId, Guid deviceId, int limit, CancellationToken cancellationToken) =>
        store.ListLastChangesAsync(userId, deviceId, limit, cancellationToken);

    /// <summary>The user's fields in the trash, most recently deleted first (DEL-01).</summary>
    public async Task<IReadOnlyList<TrashItem>> ListTrashAsync(Guid userId, CancellationToken cancellationToken) =>
        [.. (await store.ListTrashAsync(userId, cancellationToken))
            .Select(row => new TrashItem(row.Field, row.State, AreaOf(row.State)))];

    public async Task<VersionView?> GetVersionAsync(Guid userId, Guid fieldId, Guid versionId, CancellationToken cancellationToken)
    {
        var field = await store.FindFieldAsync(userId, fieldId, cancellationToken);
        if (field is null)
        {
            return null;
        }

        var version = await store.FindVersionAsync(field.Id, versionId, cancellationToken);
        if (version is null)
        {
            return null;
        }

        var current = await store.FindVersionAsync(field.Id, field.CurrentVersionId, cancellationToken)
            ?? throw new InvalidOperationException($"The current version of field {field.Id} is missing.");
        return new VersionView(version, current, FieldDifferences.Compare(version.State, current.State));
    }

    public async Task<IReadOnlyList<OpenConflict>> ListOpenConflictsAsync(Guid userId, CancellationToken cancellationToken) =>
        [.. (await store.ListOpenConflictsAsync(userId, cancellationToken))
            .Select(row => new OpenConflict(
                row.Conflict.Id,
                row.Conflict.FieldId,
                row.FieldName,
                row.Conflict.CreatedAt,
                row.Conflict.Parts,
                row.UploadDeviceId,
                row.OtherDeviceId))];

    /// <summary>The area of a state, or 0 without a boundary.</summary>
    public static double AreaOf(FieldState state) => state.Boundary is null ? 0 : FieldGeometry.Area(state.Boundary);

    /// <summary>The open conflicts of a field with their variants, or null if the user has no such field.</summary>
    public async Task<IReadOnlyList<ConflictView>?> GetConflictsAsync(Guid userId, Guid fieldId, CancellationToken cancellationToken)
    {
        var field = await store.FindFieldAsync(userId, fieldId, cancellationToken);
        if (field is null)
        {
            return null;
        }

        var conflicts = await store.GetOpenConflictsAsync(field.Id, cancellationToken);
        if (conflicts.Count == 0)
        {
            return [];
        }

        // Only the versions the conflicts refer to, and the current one: a field can have many versions.
        var versions = await store.GetVersionsAsync(
            field.Id,
            [.. conflicts.SelectMany(conflict => new[] { conflict.VersionId, conflict.OtherVersionId }).Append(field.CurrentVersionId).Distinct()],
            cancellationToken);
        var current = versions[field.CurrentVersionId].State;
        return [.. conflicts.Select(conflict =>
        {
            var upload = versions[conflict.VersionId];
            var other = versions[conflict.OtherVersionId];
            return new ConflictView(
                conflict,
                field.CurrentVersionId,
                upload,
                other,
                [.. conflict.Parts.Select(part => (part,
                    Equal(part, current, upload.State) ? ConflictChoice.Upload
                    : Equal(part, current, other.State) ? ConflictChoice.Other
                    : ConflictChoice.Current))]);
        })];
    }

    /// <summary>Whether two states have the same value of a part, including both lacking it.</summary>
    private static bool Equal(string part, FieldState first, FieldState second) => FieldEntry.SameValue(part, first, second);

    /// <summary>
    /// The open notices and attention entries of a field, newest first, with the current version they were evaluated against;
    /// or null if the user has no such field (CON-06).
    /// </summary>
    public async Task<(Guid CurrentVersionId, IReadOnlyList<FieldEntry> Entries)?> GetEntriesAsync(
        Guid userId, Guid fieldId, CancellationToken cancellationToken)
    {
        var field = await store.FindFieldAsync(userId, fieldId, cancellationToken);
        if (field is null)
        {
            return null;
        }

        var entries = new List<FieldEntry>();
        foreach (var receipt in await store.GetReceiptsWithOpenEntriesAsync(field.Id, cancellationToken))
        {
            if (receipt.CurrentVersionId is not { } referenceId
                || await store.FindVersionAsync(field.Id, referenceId, cancellationToken) is not { } reference)
            {
                continue;
            }

            foreach (var kind in (EntryKind[])[EntryKind.Notice, EntryKind.Attention])
            {
                if (FieldEntry.Describe(receipt, kind, reference) is { IsOpen: true } entry)
                {
                    entries.Add(await WithChangesAsync(entry, cancellationToken));
                }
            }
        }

        return (field.CurrentVersionId, [.. entries.OrderByDescending(entry => entry.Receipt.ReceivedAt)]);
    }

    /// <summary>
    /// The entry with what the upload did to each part: for a notice compared with the replaced variant, for an attention
    /// entry compared with the value that stayed.
    /// </summary>
    private async Task<FieldEntry> WithChangesAsync(FieldEntry entry, CancellationToken cancellationToken)
    {
        var (from, to) = entry.Kind == EntryKind.Notice
            ? (entry.OtherVersionId is { } other ? (await store.FindVersionAsync(entry.Receipt.FieldId, other, cancellationToken))?.State : null,
                entry.Reference.State)
            : (entry.Reference.State, await ReceivedStateAsync(entry, cancellationToken));
        if (from is null || to is null)
        {
            return entry;
        }

        var differences = FieldDifferences.Compare(from, to).ToDictionary(difference => difference.Part, difference => difference.Kind);
        return entry with
        {
            Parts = [.. entry.Parts.Select(part => part with { Change = differences.TryGetValue(part.Part, out var kind) ? kind : null })],
        };
    }

    /// <summary>The state the device uploaded with an attention entry, read from the receipt's original.</summary>
    private async Task<FieldState?> ReceivedStateAsync(FieldEntry entry, CancellationToken cancellationToken)
    {
        if (entry.Receipt.OriginalHash is not { } hash || await store.FindOriginalFormatAsync(hash, cancellationToken) is not { } format)
        {
            return null;
        }

        var original = await files.ReadAsync(hash, cancellationToken);
        return formats.GetReader(format).Read(original, entry.Reference.State).State;
    }

    /// <summary>
    /// The state an entry offers instead of the current one, to show on a map: for a notice the replaced variant, for an
    /// attention entry the state the device uploaded. Null if the user has no such field or entry, or there is none.
    /// </summary>
    public async Task<FieldState?> GetEntryStateAsync(
        Guid userId, Guid fieldId, Guid receiptId, EntryKind kind, CancellationToken cancellationToken)
    {
        var entries = await GetEntriesAsync(userId, fieldId, cancellationToken);
        var entry = entries?.Entries.SingleOrDefault(entry => entry.Receipt.Id == receiptId && entry.Kind == kind);
        if (entry is null)
        {
            return null;
        }

        if (entry.Kind == EntryKind.Notice)
        {
            return entry.OtherVersionId is { } other ? (await store.FindVersionAsync(fieldId, other, cancellationToken))?.State : null;
        }

        return await ReceivedStateAsync(entry, cancellationToken);
    }
}
