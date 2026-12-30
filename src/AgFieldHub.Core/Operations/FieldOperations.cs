using AgFieldHub.Core.Comparison;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Core.Operations;

/// <summary>
/// The operations of devices on fields: reading, uploading, changing and deleting (ADR-0008, ADR-0031; architecture, section 3).
/// Every operation that writes runs in one transaction, one after another (ADR-0016).
/// </summary>
public sealed class FieldOperations(
    IFieldStore store,
    IOriginalFileStore files,
    FormatRegistry formats,
    WriteLock writeLock,
    RequestTracker requests,
    TimeProvider time)
{
    /// <summary>
    /// Stores a complete upload from a device. The field is identified by its external id within the fields of the
    /// device's farm, and created if it does not exist (ADR-0008). An upload to a field in the trash restores it (DEL-02).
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
        return WriteAsync(device, externalId, new Received(ReceiptKind.Upload, _ => reading, data, format, null), connector, cancellationToken);
    }

    /// <summary>
    /// Stores a change-only request, such as a new boundary or guidance line (API-05). It sets the parts it changes. Returns
    /// <see cref="WriteResult.NotFound"/> for unknown fields and fields in the trash.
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
            new Received(ReceiptKind.Change, previous => reader.Read(data.Span, previous), data, format, null),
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
            new Received(
                ReceiptKind.Change,
                previous => new FieldReading(change.ApplyTo(previous), IsPublic: null, [FieldParts.GuidanceLine(name)]),
                null,
                null,
                change),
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
        requests.Other(device.Id);

        var field = await store.FindFieldAsync(device.FarmId, externalId, cancellationToken);
        if (field is null || field.TrashedAt is not null || !await store.IsDeviceValidAsync(device.Id, cancellationToken))
        {
            return false;
        }

        field.TrashedAt = now;
        field.TrashedByDeviceId = device.Id;
        store.Add(new Receipt
        {
            Id = Guid.CreateVersion7(now),
            FieldId = field.Id,
            DeviceId = device.Id,
            ReceivedAt = now,
            Kind = ReceiptKind.FieldDeletion,
            CurrentVersionId = field.CurrentVersionId,
        });
        AddActivity(field, ActivityKind.Deletion, now, device.Id, versionId: null);

        await store.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>Writes the list of the fields of the device's farm in the given format. Fields in the trash are not listed.</summary>
    public async Task<byte[]> ListFieldsAsync(Device device, string format, CancellationToken cancellationToken)
    {
        requests.Other(device.Id);
        var fields = await store.ListFieldsAsync(device.FarmId, cancellationToken);
        var summaries = fields
            .Select(field => new FieldSummary(field.ExternalId, field.Name, field.Origin, field.IsPublic, field.CreatedAt))
            .ToList();
        return formats.GetWriter(format).WriteFieldList(summaries);
    }

    /// <summary>
    /// Writes the current version of a field in the given format, or returns null if the device's farm has no such field or it
    /// is in the trash. The version read becomes one of the device's possible bases (ADR-0031).
    /// </summary>
    public async Task<byte[]?> GetFieldAsync(Device device, Guid externalId, string format, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        using var writing = await writeLock.AcquireAsync(cancellationToken);
        // Only what the device read is recorded. The answer does not wait for the disk: reads are the most frequent requests, and
        // an SD card needs long for each write that must be safe.
        await using var transaction = await store.BeginQuickTransactionAsync(cancellationToken);

        var field = await store.FindFieldAsync(device.FarmId, externalId, cancellationToken);
        if (field is null || field.TrashedAt is not null || !await store.IsDeviceValidAsync(device.Id, cancellationToken))
        {
            requests.Other(device.Id);
            return null;
        }

        var version = await store.GetVersionAsync(field.CurrentVersionId, cancellationToken);
        var deviceBase = await GetDeviceBaseAsync(device, field, cancellationToken);
        var reads = new Dictionary<Guid, int>(deviceBase.ReadVersions);
        reads[version.Id] = reads.GetValueOrDefault(version.Id) + 1;
        deviceBase.ReadVersions = reads;

        await store.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        requests.Read(device.Id, field.Id, version.Id, now);
        return formats.GetWriter(format).WriteField(new FieldSnapshot(field.ExternalId, field.IsPublic, field.CreatedAt, version.State));
    }

    private async Task<WriteResult> WriteAsync(
        Device device, Guid externalId, Received received, string connector, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        using var writing = await writeLock.AcquireAsync(cancellationToken);
        await using var transaction = await store.BeginTransactionAsync(cancellationToken);
        if (!await store.IsDeviceValidAsync(device.Id, cancellationToken))
        {
            return WriteResult.DeviceRemoved;
        }

        var field = await store.FindFieldAsync(device.FarmId, externalId, cancellationToken);
        var lastRead = field is null ? null : requests.LastReadOf(device.Id, field.Id, now);
        var lastLine = field is null ? null : requests.LastLineOf(device.Id, field.Id, now);
        requests.Other(device.Id);
        if (received.Kind == ReceiptKind.Change && (field is null || field.TrashedAt is not null))
        {
            // The client falls back to a complete upload (API-05).
            return WriteResult.NotFound;
        }

        var original = received.Data is { } body ? ContentHash.Compute(body.Span) : null;
        WriteResult result;
        if (field is null)
        {
            result = WriteResult.Created;
            var reading = received.Read(FieldState.Empty);
            field = new Field
            {
                Id = Guid.CreateVersion7(now),
                FarmId = device.FarmId,
                ExternalId = externalId,
                CreatedAt = now,
                IsPublic = reading.IsPublic ?? false,
                Name = reading.State.Name,
                Origin = reading.State.Origin,
            };
            store.Add(field);

            var version = AddVersion(field, null, reading.State, null, received, original, device, connector, now);
            AddActivity(field, ActivityKind.Upload, now, device.Id, version.Id);
            AddReceipt(field, device, received, original, version, null, now);

            var deviceBase = await GetDeviceBaseAsync(device, field, cancellationToken);
            deviceBase.SentStates = [reading.State];
        }
        else
        {
            result = await WriteToExistingFieldAsync(
                field, device, received, original, lastRead, lastLine, connector, now, cancellationToken);
        }

        // Stored only once the data was read, so that unreadable data leaves no file behind.
        await StoreOriginalAsync(received, original, cancellationToken);
        await store.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    private async Task<WriteResult> WriteToExistingFieldAsync(
        Field field,
        Device device,
        Received received,
        string? original,
        Guid? lastRead,
        LineRow? lastLine,
        string connector,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var current = await store.GetVersionAsync(field.CurrentVersionId, cancellationToken);
        var deviceBase = await GetDeviceBaseAsync(device, field, cancellationToken);
        ComparisonResult comparison;
        IReadOnlyList<FieldState> sent;
        if (received.Kind == ReceiptKind.Upload)
        {
            var reading = received.Read(FieldState.Empty);
            var bases = await GetPossibleBasesAsync(deviceBase, current, cancellationToken);
            comparison = PartCombination.Compare(bases, reading.State, current.State);
            sent = [reading.State];

            // The client sends false when its read before the upload fails (404 for a field in the trash, or a lost request).
            // The flag is applied only if the upload directly follows that read (API-08, ADR-0032).
            if (reading.IsPublic is { } isPublic && lastRead is not null)
            {
                field.IsPublic = isPublic;
            }
        }
        else
        {
            var bases = await GetPossibleBasesAsync(deviceBase, current, cancellationToken);
            var reading = received.Read(current.State);
            var rowNotice = false;
            if (received.Change is null && IsLine(reading) is { } line)
            {
                IReadOnlyList<GuidanceLine> row = received.Read(FieldState.Empty).State.GuidanceLines;
                if (lastLine is { } last && last.Part == line)
                {
                    // The client sends every line of a changed name in a row: the device sent a line of this name directly
                    // before, so this one is added (ADR-0033). If the name has a line the row did not send, the device may have
                    // removed or changed it, which the client cannot send: a notice.
                    var read = received.Read;
                    received = received with { Read = state => GuidanceLineAddition.Apply(read(state), state), AddsGuidanceLine = true };
                    reading = received.Read(current.State);
                    rowNotice = FieldParts.GuidanceLinesByKey(current.State).GetValueOrDefault(line, [])
                        .Any(existing => !last.Lines.Any(sent => ShapeComparison.AreLinesEqual(sent.Points, existing.Points)));
                    row = [.. last.Lines, .. row];
                }

                requests.Line(device.Id, field.Id, line, row, now);
            }

            comparison = PartCombination.CompareChange(bases, reading.State, current.State, reading.ChangedParts ?? []);
            comparison = received.AddsGuidanceLine
                ? WithNotices(comparison, rowNotice ? comparison.TakenParts : [])
                : WithNoticesForAddedLines(comparison, current.State);

            // The device holds one of its possible bases with the change applied.
            sent = Distinct([.. (bases.Count == 0 ? [FieldState.Empty] : bases).Select(state => received.Read(state).State)]);
        }

        var restoring = field.TrashedAt is not null;
        if (restoring)
        {
            // An upload restores a field another device moved to the trash (DEL-02): recorded as a notice (ADR-0032).
            comparison = comparison with { NoticeParts = [.. comparison.NoticeParts, FieldParts.Field] };
        }

        FieldVersion? version = null;
        if (comparison.HasChanges || restoring)
        {
            version = AddVersion(field, current, comparison.State, comparison.TakenParts, received, original, device, connector, now);
            await OpenEntries.MarkChangedAsync(store, field.Id, current.State, version.State, now, cancellationToken);
            if (restoring)
            {
                field.TrashedAt = null;
                field.TrashedByDeviceId = null;
            }

            AddActivity(field, restoring ? ActivityKind.Restoration : ActivityKind.Upload, now, device.Id, version.Id);
        }

        var receipt = AddReceipt(field, device, received, original, version, comparison, now);
        if (comparison.ConflictingParts.Count > 0)
        {
            store.Add(new Conflict
            {
                Id = Guid.CreateVersion7(now),
                FieldId = field.Id,
                CreatedAt = now,
                VersionId = version!.Id,
                OtherVersionId = current.Id,
                ReceiptId = receipt.Id,
                Parts = comparison.ConflictingParts,
            });
            AddActivity(field, ActivityKind.Conflict, now, device.Id, version.Id);
        }

        deviceBase.SentStates = sent;
        deviceBase.ReadVersions = new Dictionary<Guid, int>();
        return version is null ? WriteResult.Unchanged : WriteResult.Updated;
    }

    /// <summary>
    /// The device's possible bases (architecture, section 3.2): what it holds according to its uploads, and the versions it read
    /// since, including the read directly before a complete upload (ADR-0032).
    /// </summary>
    private async Task<IReadOnlyList<FieldState>> GetPossibleBasesAsync(
        DeviceBase deviceBase, FieldVersion current, CancellationToken cancellationToken)
    {
        var bases = new List<FieldState>(deviceBase.SentStates);
        var read = await store.GetVersionsAsync([.. deviceBase.ReadVersions.Keys.Where(id => id != current.Id)], cancellationToken);
        foreach (var versionId in deviceBase.ReadVersions.Keys)
        {
            bases.Add(versionId == current.Id ? current.State : read[versionId].State);
        }

        return Distinct(bases);
    }

    /// <summary>
    /// A change-only request for a line whose name several lines share adds the line instead of replacing them, with a notice
    /// (ADR-0032).
    /// </summary>
    private static ComparisonResult WithNoticesForAddedLines(ComparisonResult comparison, FieldState current)
    {
        var currentLines = FieldParts.GuidanceLinesByKey(current);
        var resultLines = FieldParts.GuidanceLinesByKey(comparison.State);
        var added = comparison.TakenParts
            .Where(part => currentLines.TryGetValue(part, out var before) && before.Count > 1
                && resultLines.TryGetValue(part, out var after) && after.Count > before.Count)
            .ToList();
        return WithNotices(comparison, added);
    }

    /// <summary>Adds notices for parts that have no flag yet.</summary>
    private static ComparisonResult WithNotices(ComparisonResult comparison, IEnumerable<string> parts)
    {
        var added = parts
            .Where(part => !comparison.ConflictingParts.Contains(part) && !comparison.NoticeParts.Contains(part)
                && !comparison.AttentionParts.Contains(part))
            .ToList();
        return added.Count == 0 ? comparison : comparison with { NoticeParts = [.. comparison.NoticeParts, .. added] };
    }

    /// <summary>The part key of a reading that sets a guidance line, if it is one. Deletions have a recorded change instead.</summary>
    private static string? IsLine(FieldReading reading) =>
        reading.ChangedParts is { Count: 1 } parts && parts.First() is var part && part.StartsWith(FieldParts.GuidanceLine(string.Empty), StringComparison.Ordinal) ? part : null;

    private static IReadOnlyList<FieldState> Distinct(IReadOnlyList<FieldState> states) =>
        [.. states.Where((state, index) => !states.Take(index).Any(earlier => FieldStateComparison.AreIdentical(earlier, state)))];

    /// <summary>Stores the received original, if the request has a body. Every receipt keeps its original (VER-08).</summary>
    private async Task StoreOriginalAsync(Received received, string? hash, CancellationToken cancellationToken)
    {
        if (received.Data is not { } data || hash is null)
        {
            return;
        }

        if (!await store.OriginalExistsAsync(hash, cancellationToken))
        {
            await files.StoreAsync(hash, data, cancellationToken);
            store.Add(new Original { Hash = hash, Size = data.Length, Format = received.Format! });
        }
    }

    /// <summary>Creates a version and makes it the field's current version.</summary>
    private FieldVersion AddVersion(
        Field field,
        FieldVersion? predecessor,
        FieldState state,
        IReadOnlyList<string>? takenParts,
        Received received,
        string? original,
        Device device,
        string connector,
        DateTimeOffset now)
    {
        var version = new FieldVersion
        {
            Id = Guid.CreateVersion7(now),
            FieldId = field.Id,
            Number = (predecessor?.Number ?? 0) + 1,
            PredecessorId = predecessor?.Id,
            CreatedAt = now,
            DeviceId = device.Id,
            Connector = connector,
            Kind = predecessor is null || received.Kind == ReceiptKind.Upload ? VersionKind.Upload : VersionKind.Change,
            OriginalHash = original,
            TakenParts = predecessor is null ? null : takenParts,
            Change = received.Change,
            AddsGuidanceLine = received.AddsGuidanceLine,
            State = state,
        };
        store.Add(version);

        field.SetCurrent(version);
        return version;
    }

    private Receipt AddReceipt(
        Field field, Device device, Received received, string? original, FieldVersion? version, ComparisonResult? comparison, DateTimeOffset now)
    {
        var receipt = new Receipt
        {
            Id = Guid.CreateVersion7(now),
            FieldId = field.Id,
            DeviceId = device.Id,
            ReceivedAt = now,
            Kind = received.Kind,
            OriginalHash = original,
            Change = received.Change,
            VersionId = version?.Id,
            CurrentVersionId = version?.Id ?? field.CurrentVersionId,
            NoticeParts = comparison?.NoticeParts ?? [],
            AttentionParts = comparison?.AttentionParts ?? [],
        };
        receipt.UpdateOpenEntries();
        store.Add(receipt);
        return receipt;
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

    private void AddActivity(Field field, ActivityKind kind, DateTimeOffset at, Guid? deviceId, Guid? versionId) =>
        store.Add(new Activity
        {
            Id = Guid.CreateVersion7(at),
            FarmId = field.FarmId,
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
        ReceiptKind Kind,
        Func<FieldState, FieldReading> Read,
        ReadOnlyMemory<byte>? Data,
        string? Format,
        RecordedChange? Change)
    {
        /// <summary>True if the guidance line is added to the lines of its name (ADR-0033).</summary>
        public bool AddsGuidanceLine { get; init; }
    }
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

    /// <summary>The device was deleted or its key revoked while the request waited for other writes.</summary>
    DeviceRemoved,
}
