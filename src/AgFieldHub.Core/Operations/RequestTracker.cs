using System.Collections.Concurrent;

namespace AgFieldHub.Core.Operations;

/// <summary>
/// Remembers each device's last request, in memory. Clients read a field for its public flag directly before every complete
/// upload; that read is not a possible base (architecture, section 3.2). After a restart nothing is remembered and the read is
/// kept, which can only add an attention entry, never cause a silent mistake. Registered once per application.
/// </summary>
public sealed class RequestTracker
{
    private readonly ConcurrentDictionary<Guid, (Guid FieldId, Guid VersionId)?> _lastRequest = new();

    /// <summary>Records that the device's last request was a read of a version of a field.</summary>
    public void Read(Guid deviceId, Guid fieldId, Guid versionId) => _lastRequest[deviceId] = (fieldId, versionId);

    /// <summary>Records that the device's last request was something other than a successful read.</summary>
    public void Other(Guid deviceId) => _lastRequest[deviceId] = null;

    /// <summary>The version the device read with its last request, if that request was a read of the field.</summary>
    public Guid? LastReadOf(Guid deviceId, Guid fieldId) =>
        _lastRequest.TryGetValue(deviceId, out var last) && last is { } read && read.FieldId == fieldId ? read.VersionId : null;
}
