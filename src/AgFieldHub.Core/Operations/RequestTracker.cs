using System.Collections.Concurrent;

namespace AgFieldHub.Core.Operations;

/// <summary>
/// Remembers each device's last request, in memory. Clients read a field for its public flag directly before every complete
/// upload; if that read fails, they send the flag as false. The flag of a complete upload is therefore applied only if the upload
/// directly follows a read of the field (API-08, ADR-0032). After a restart nothing is remembered and the stored flag is kept.
/// Registered once per application.
/// </summary>
public sealed class RequestTracker
{
    /// <summary>The client sends the upload within the same second as its read; a read longer ago was something else.</summary>
    private static readonly TimeSpan Directly = TimeSpan.FromSeconds(10);

    private readonly ConcurrentDictionary<Guid, (Guid FieldId, Guid VersionId, DateTimeOffset At)?> _lastRequest = new();

    /// <summary>Records that the device's last request was a read of a version of a field.</summary>
    public void Read(Guid deviceId, Guid fieldId, Guid versionId, DateTimeOffset at) => _lastRequest[deviceId] = (fieldId, versionId, at);

    /// <summary>Records that the device's last request was something other than a successful read.</summary>
    public void Other(Guid deviceId) => _lastRequest[deviceId] = null;

    /// <summary>
    /// The version the device read with its last request, if that request was a read of the field at most a few seconds before.
    /// </summary>
    public Guid? LastReadOf(Guid deviceId, Guid fieldId, DateTimeOffset now) =>
        _lastRequest.TryGetValue(deviceId, out var last) && last is { } read && read.FieldId == fieldId
            && now - read.At >= TimeSpan.Zero && now - read.At <= Directly
            ? read.VersionId
            : null;
}
