using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;

namespace AgFieldHub.Core.Operations;

public sealed class FieldOperations(
    IFieldStore store,
    IOriginalFileStore files,
    FormatRegistry formats,
    WriteLock writeLock,
    TimeProvider time)
{
    /// <summary>
    /// Stores a complete upload from a device as a new version. The field is identified by its external id
    /// within the device user's fields, and created if it does not exist (ADR-0008).
    /// </summary>
    /// <exception cref="InvalidFieldDataException">The data cannot be read in the given format.</exception>
    public async Task<UploadResult> StoreUploadAsync(
        Device device,
        Guid externalId,
        ReadOnlyMemory<byte> data,
        string format,
        string connector,
        CancellationToken cancellationToken)
    {
        var reading = formats.GetReader(format).Read(data.Span, previous: null);
        var hash = ContentHash.Compute(data.Span);

        using var writing = await writeLock.AcquireAsync(cancellationToken);
        await using var transaction = await store.BeginTransactionAsync(cancellationToken);

        var now = time.GetUtcNow();
        if (!await store.OriginalExistsAsync(hash, cancellationToken))
        {
            await files.StoreAsync(hash, data, cancellationToken);
            store.Add(new Original { Hash = hash, Size = data.Length, Format = format });
        }

        var field = await store.FindFieldAsync(device.UserId, externalId, cancellationToken);
        var predecessor = field is null ? null : await store.GetVersionAsync(field.CurrentVersionId, cancellationToken);
        var result = field is null ? UploadResult.Created : UploadResult.Updated;

        if (field is null)
        {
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
        }
        else if (reading.IsPublic is { } isPublic)
        {
            field.IsPublic = isPublic;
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
            Kind = VersionKind.Upload,
            OriginalHash = hash,
            State = reading.State,
        };
        store.Add(version);

        field.CurrentVersionId = version.Id;
        field.Name = version.State.Name;
        field.Origin = version.State.Origin;

        await store.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    /// <summary>Writes the list of the device user's fields in the given format.</summary>
    public async Task<byte[]> ListFieldsAsync(Device device, string format, CancellationToken cancellationToken)
    {
        var fields = await store.ListFieldsAsync(device.UserId, cancellationToken);
        var summaries = fields
            .Select(field => new FieldSummary(field.ExternalId, field.Name, field.Origin, field.IsPublic, field.CreatedAt))
            .ToList();
        return formats.GetWriter(format).WriteFieldList(summaries);
    }

    /// <summary>
    /// Writes the current version of a field for a device in the given format, or returns null if the device's user has no
    /// such field.
    /// </summary>
    public async Task<byte[]?> GetFieldAsync(Device device, Guid externalId, string format, CancellationToken cancellationToken)
    {
        var field = await store.FindFieldAsync(device.UserId, externalId, cancellationToken);
        if (field is null)
        {
            return null;
        }

        var version = await store.GetVersionAsync(field.CurrentVersionId, cancellationToken);
        return formats.GetWriter(format).WriteField(new FieldSnapshot(field.ExternalId, field.IsPublic, field.CreatedAt, version.State));
    }
}

public enum UploadResult
{
    Created,
    Updated,
}
