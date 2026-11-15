using AgFieldHub.Core.Comparison;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Core.Operations;

/// <summary>
/// The operations of devices on fields: reading, uploading, changing and deleting (ADR-0008; architecture, section 3).
/// Every operation that writes runs in one transaction, one after another (ADR-0016).
/// </summary>
public sealed class FieldOperations(
    IFieldStore store,
    IOriginalFileStore files,
    FormatRegistry formats,
    WriteLock writeLock,
    TimeProvider time)
{
    /// <summary>
    /// Before every full upload, clients read the field to obtain its public flag. A read followed by a full upload from the
    /// same device within this time is therefore not counted as a download (CON-01).
    /// </summary>
    public static readonly TimeSpan PublicFlagCheck = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Stores a complete upload from a device. The field is identified by its external id within the device user's fields,
    /// and created if it does not exist (ADR-0008). An upload to a field in the trash restores it (DEL-02).
    /// </summary>
    /// <exception cref="InvalidFieldDataException">The data cannot be read in the given format.</exception>
    public Task<WriteResult> StoreUploadAsync(
        Device device,
        Guid externalId,
        ReadOnlyMemory<byte> data,
        string format,
        string connector,
        CancellationToken cancellationToken)
    {
        // A complete upload does not depend on the stored data, so it is read before waiting for other writes.
        var reading = formats.GetReader(format).Read(data.Span, previous: null);
        return WriteAsync(device, externalId, new Received(VersionKind.Upload, _ => reading, data, format, null), connector, cancellationToken);
    }

    /// <summary>
    /// Stores a change-only upload, such as a new boundary or guidance line (API-05). It is applied to what the device last knew
    /// of the field. Returns <see cref="WriteResult.NotFound"/> for unknown fields and fields in the trash.
    /// </summary>
    /// <exception cref="InvalidFieldDataException">The data cannot be read in the given format.</exception>
    public Task<WriteResult> StoreChangeAsync(
        Device device,
        Guid externalId,
        ReadOnlyMemory<byte> data,
        string format,
        string connector,
        CancellationToken cancellationToken)
    {
        var reader = formats.GetReader(format);
        return WriteAsync(
            device,
            externalId,
            new Received(VersionKind.Change, previous => reader.Read(data.Span, previous), data, format, null),
            connector,
            cancellationToken);
    }

    /// <summary>
    /// Deletes the guidance lines of a name (API-05). The request has no body, so the version records the name instead of an
    /// original (ADR-0028). Returns <see cref="WriteResult.NotFound"/> for unknown fields and fields in the trash.
    /// </summary>
    public Task<WriteResult> DeleteGuidanceLineAsync(
        Device device, Guid externalId, string name, string connector, CancellationToken cancellationToken)
    {
        var change = new RecordedChange(name);
        return WriteAsync(
            device,
            externalId,
            new Received(VersionKind.Change, previous => new FieldReading(change.ApplyTo(previous), IsPublic: null), null, null, change),
            connector,
            cancellationToken);
    }

    /// <summary>
    /// Moves a field to the trash (API-06). Nothing is removed. Returns false for unknown fields and fields already in the trash.
    /// </summary>
    public async Task<bool> MoveToTrashAsync(Device device, Guid externalId, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        using var writing = await writeLock.AcquireAsync(cancellationToken);
        await using var transaction = await store.BeginTransactionAsync(cancellationToken);

        var field = await store.FindFieldAsync(device.UserId, externalId, cancellationToken);
        if (field is null || field.TrashedAt is not null)
        {
            return false;
        }

        field.TrashedAt = now;
        field.TrashedByDeviceId = device.Id;
        AddActivity(field, ActivityKind.Deletion, now, device.Id, versionId: null);

        await store.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>Writes the list of the device user's fields in the given format. Fields in the trash are not listed.</summary>
    public async Task<byte[]> ListFieldsAsync(Device device, string format, CancellationToken cancellationToken)
    {
        var fields = await store.ListFieldsAsync(device.UserId, cancellationToken);
        var summaries = fields
            .Select(field => new FieldSummary(field.ExternalId, field.Name, field.Origin, field.IsPublic, field.CreatedAt))
            .ToList();
        return formats.GetWriter(format).WriteFieldList(summaries);
    }

    /// <summary>
    /// Writes the current version of a field for a device in the given format, or returns null if the device's user has no such
    /// field or it is in the trash. The read is recorded for the device's base (CON-01).
    /// </summary>
    public async Task<byte[]?> GetFieldAsync(Device device, Guid externalId, string format, CancellationToken cancellationToken)
    {
        // The time a request arrives, not the time it gets its turn, counts for the 10-second rule (CON-01).
        var now = time.GetUtcNow();
        using var writing = await writeLock.AcquireAsync(cancellationToken);
        await using var transaction = await store.BeginTransactionAsync(cancellationToken);

        var field = await store.FindFieldAsync(device.UserId, externalId, cancellationToken);
        if (field is null || field.TrashedAt is not null)
        {
            return null;
        }

        var version = await store.GetVersionAsync(field.CurrentVersionId, cancellationToken);
        var deviceBase = await GetDeviceBaseAsync(device, field, cancellationToken);

        // The previous read was followed by another read, not by an upload, so it was a download.
        ConfirmRead(deviceBase, field);
        deviceBase.UnconfirmedReadVersionId = version.Id;
        deviceBase.UnconfirmedReadAt = now;

        await store.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return formats.GetWriter(format).WriteField(new FieldSnapshot(field.ExternalId, field.IsPublic, field.CreatedAt, version.State));
    }

    private async Task<WriteResult> WriteAsync(
        Device device, Guid externalId, Received received, string connector, CancellationToken cancellationToken)
    {
        // The time a request arrives, not the time it gets its turn, counts for the 10-second rule (CON-01).
        var now = time.GetUtcNow();
        using var writing = await writeLock.AcquireAsync(cancellationToken);
        await using var transaction = await store.BeginTransactionAsync(cancellationToken);

        var field = await store.FindFieldAsync(device.UserId, externalId, cancellationToken);
        var isFullUpload = received.Kind == VersionKind.Upload;
        if (!isFullUpload && (field is null || field.TrashedAt is not null))
        {
            // The client falls back to a full upload (API-05).
            return WriteResult.NotFound;
        }

        WriteResult result;
        if (field is null)
        {
            var reading = received.Read(FieldState.Empty);
            field = new Field
            {
                Id = Guid.CreateVersion7(now),
                UserId = device.UserId,
                ExternalId = externalId,
                CreatedAt = now,
                IsPublic = reading.IsPublic ?? false,
                Name = reading.State.Name,
                Origin = reading.State.Origin,
            };
            store.Add(field);

            var version = await AddVersionAsync(field, null, reading.State, [], received, device, connector, now, cancellationToken);
            AddActivity(field, ActivityKind.Upload, now, device.Id, version.Id);

            var deviceBase = await GetDeviceBaseAsync(device, field, cancellationToken);
            deviceBase.BaseVersionId = version.Id;
            result = WriteResult.Created;
        }
        else
        {
            result = await WriteToExistingFieldAsync(field, device, received, connector, now, cancellationToken);
        }

        await store.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    private async Task<WriteResult> WriteToExistingFieldAsync(
        Field field, Device device, Received received, string connector, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var current = await store.GetVersionAsync(field.CurrentVersionId, cancellationToken);
        var deviceBase = await GetDeviceBaseAsync(device, field, cancellationToken);

        // The read just before a full upload was the client's check of the public flag, not a download (CON-01).
        if (received.Kind == VersionKind.Upload && now - deviceBase.UnconfirmedReadAt <= PublicFlagCheck)
        {
            deviceBase.UnconfirmedReadVersionId = null;
            deviceBase.UnconfirmedReadAt = null;
        }

        ConfirmRead(deviceBase, field);
        var baseVersionId = deviceBase.BaseVersionId;
        var baseState = await GetBaseStateAsync(deviceBase, current, cancellationToken);

        // A change applies to what the device knows. A device that knows nothing of the field claims only the change itself:
        // it is applied to the current state, and the device's base records that it knows nothing of the other parts.
        var knewNothing = baseState is null;
        if (received.Kind == VersionKind.Change)
        {
            baseState ??= current.State;
        }

        var reading = received.Read(baseState ?? FieldState.Empty);
        var combination = PartCombination.Combine(baseState, reading.State, current.State);

        // A client that uploads to a field in the trash could not read its public flag (404) and sends false. The stored flag
        // is kept.
        var restoring = field.TrashedAt is not null;
        if (reading.IsPublic is { } isPublic && !restoring)
        {
            field.IsPublic = isPublic;
        }

        var resultingVersionId = current.Id;
        if (combination.HasChanges || restoring)
        {
            var version = await AddVersionAsync(
                field, current, reading.State, combination.TakenParts, received, device, connector, now, cancellationToken);
            resultingVersionId = version.Id;

            if (restoring)
            {
                field.TrashedAt = null;
                field.TrashedByDeviceId = null;
            }

            AddActivity(field, restoring ? ActivityKind.Restoration : ActivityKind.Upload, now, device.Id, version.Id);

            if (combination.ConflictingParts.Count > 0)
            {
                store.Add(new Conflict
                {
                    Id = Guid.CreateVersion7(now),
                    FieldId = field.Id,
                    CreatedAt = now,
                    VersionId = version.Id,
                    OtherVersionId = current.Id,
                    BaseVersionId = baseVersionId,
                    Parts = combination.ConflictingParts,
                });
                AddActivity(field, ActivityKind.Conflict, now, device.Id, version.Id);
            }
        }

        // The device now holds the resulting version, except for parts in which another device's change was kept: for these, it
        // still holds the value it knew before (architecture, section 3.2).
        var olderParts = combination.KeptParts.ToDictionary(
            part => part,
            part => deviceBase.OlderParts.TryGetValue(part, out var older) ? older : baseVersionId,
            StringComparer.Ordinal);
        if (knewNothing && received.Kind == VersionKind.Change)
        {
            foreach (var part in FieldParts.All(combination.State).Concat(FieldParts.All(current.State)))
            {
                if (!combination.TakenParts.Contains(part))
                {
                    olderParts[part] = null;
                }
            }
        }

        deviceBase.OlderParts = olderParts;
        deviceBase.BaseVersionId = resultingVersionId;

        return combination.HasChanges || restoring ? WriteResult.Updated : WriteResult.Unchanged;
    }

    /// <summary>Creates a version and makes it the field's current version. Its original, if any, is stored first.</summary>
    private async Task<FieldVersion> AddVersionAsync(
        Field field,
        FieldVersion? predecessor,
        FieldState receivedState,
        IReadOnlyList<string> takenParts,
        Received received,
        Device device,
        string connector,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        string? hash = null;
        if (received.Data is { } data)
        {
            hash = ContentHash.Compute(data.Span);
            if (!await store.OriginalExistsAsync(hash, cancellationToken))
            {
                await files.StoreAsync(hash, data, cancellationToken);
                store.Add(new Original { Hash = hash, Size = data.Length, Format = received.Format! });
            }
        }

        var version = new FieldVersion
        {
            Id = Guid.CreateVersion7(now),
            FieldId = field.Id,
            Number = (predecessor?.Number ?? 0) + 1,
            PredecessorId = predecessor?.Id,
            CreatedAt = now,
            DeviceId = device.Id,
            Connector = connector,
            Kind = predecessor is null ? VersionKind.Upload : received.Kind,
            OriginalHash = hash,
            TakenParts = predecessor is null ? null : takenParts,
            Change = received.Change,
            State = VersionStates.Compose(receivedState, predecessor?.State, takenParts),
        };
        store.Add(version);

        field.CurrentVersionId = version.Id;
        field.Name = version.State.Name;
        field.Origin = version.State.Origin;
        return version;
    }

    private async Task<DeviceBase> GetDeviceBaseAsync(Device device, Field field, CancellationToken cancellationToken)
    {
        var deviceBase = await store.FindDeviceBaseAsync(device.Id, field.Id, cancellationToken);
        if (deviceBase is null)
        {
            deviceBase = new DeviceBase { DeviceId = device.Id, FieldId = field.Id };
            store.Add(deviceBase);
        }

        return deviceBase;
    }

    /// <summary>An unconfirmed read that is not the client's check of the public flag was a download (CON-01).</summary>
    private void ConfirmRead(DeviceBase deviceBase, Field field)
    {
        if (deviceBase.UnconfirmedReadVersionId is not { } versionId)
        {
            return;
        }

        deviceBase.BaseVersionId = versionId;
        deviceBase.OlderParts = new Dictionary<string, Guid?>();
        AddActivity(field, ActivityKind.Download, deviceBase.UnconfirmedReadAt!.Value, deviceBase.DeviceId, versionId);
        deviceBase.UnconfirmedReadVersionId = null;
        deviceBase.UnconfirmedReadAt = null;
    }

    /// <summary>
    /// The state the device last knew: its base version, with older parts taken from the versions it knew them from. Null if
    /// the device knows nothing of the field.
    /// </summary>
    private async Task<FieldState?> GetBaseStateAsync(DeviceBase deviceBase, FieldVersion current, CancellationToken cancellationToken)
    {
        if (deviceBase.BaseVersionId is not { } baseVersionId)
        {
            return null;
        }

        var state = await GetStateAsync(baseVersionId, current, cancellationToken);
        foreach (var (part, versionId) in deviceBase.OlderParts)
        {
            var source = versionId is { } id ? await GetStateAsync(id, current, cancellationToken) : FieldState.Empty;
            state = PartCombination.Compose(state, source, [part]);
        }

        return state;
    }

    private async Task<FieldState> GetStateAsync(Guid versionId, FieldVersion current, CancellationToken cancellationToken) =>
        versionId == current.Id ? current.State : (await store.GetVersionAsync(versionId, cancellationToken)).State;

    private void AddActivity(Field field, ActivityKind kind, DateTimeOffset at, Guid? deviceId, Guid? versionId) =>
        store.Add(new Activity
        {
            Id = Guid.CreateVersion7(at),
            UserId = field.UserId,
            FieldId = field.Id,
            Time = at,
            Kind = kind,
            DeviceId = deviceId,
            VersionId = versionId,
        });

    /// <summary>What a device sent.</summary>
    /// <param name="Kind">A complete upload or a change.</param>
    /// <param name="Read">Reads the data, applied to the given state if it describes only a change.</param>
    /// <param name="Data">The original, if the request has a body.</param>
    /// <param name="Format">The format of the original.</param>
    /// <param name="Change">The parameters of a change request without a body (ADR-0028).</param>
    private sealed record Received(
        VersionKind Kind,
        Func<FieldState, FieldReading> Read,
        ReadOnlyMemory<byte>? Data,
        string? Format,
        RecordedChange? Change);
}

public enum WriteResult
{
    /// <summary>The field was created.</summary>
    Created,

    /// <summary>A new version was created.</summary>
    Updated,

    /// <summary>Nothing changed, so no version was created (VER-03).</summary>
    Unchanged,

    /// <summary>The field does not exist or is in the trash.</summary>
    NotFound,
}
