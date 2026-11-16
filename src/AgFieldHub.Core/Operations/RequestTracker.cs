using System.Collections.Concurrent;
using AgFieldHub.Core.Domain;

namespace AgFieldHub.Core.Operations;

/// <summary>
/// Remembers each device's last request, in memory. After a restart nothing is remembered. Registered once per application.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Clients read a field for its public flag directly before every complete upload; if that read fails, they send the flag
/// as false. The flag of a complete upload is therefore applied only if the upload directly follows a read of the field (API-08,
/// ADR-0032).</item>
/// <item>The develop client sends every line of a changed name in a row. A line that directly follows a line of the same name
/// is added (ADR-0033).</item>
/// </list>
/// </remarks>
public sealed class RequestTracker
{
    /// <summary>The client sends these requests within the same second; a request longer ago was something else.</summary>
    private static readonly TimeSpan Directly = TimeSpan.FromSeconds(10);

    private readonly ConcurrentDictionary<Guid, LastRequest?> _lastRequest = new();

    /// <summary>Records that the device's last request was a read of a version of a field.</summary>
    public void Read(Guid deviceId, Guid fieldId, Guid versionId, DateTimeOffset at) =>
        _lastRequest[deviceId] = new LastRequest(fieldId, at, versionId, null);

    /// <summary>Records that the device's last request sent a guidance line, and the lines of its name sent in this row.</summary>
    /// <param name="deviceId">The device.</param>
    /// <param name="fieldId">The field.</param>
    /// <param name="part">The part key of the line's name.</param>
    /// <param name="row">The lines of that name the device sent in a row, including this one.</param>
    /// <param name="at">The time of the request.</param>
    public void Line(Guid deviceId, Guid fieldId, string part, IReadOnlyList<GuidanceLine> row, DateTimeOffset at) =>
        _lastRequest[deviceId] = new LastRequest(fieldId, at, null, new LineRow(part, row));

    /// <summary>Records that the device's last request was something else.</summary>
    public void Other(Guid deviceId) => _lastRequest[deviceId] = null;

    /// <summary>
    /// The version the device read with its last request, if that request was a read of the field at most a few seconds before.
    /// </summary>
    public Guid? LastReadOf(Guid deviceId, Guid fieldId, DateTimeOffset now) => Last(deviceId, fieldId, now)?.ReadVersionId;

    /// <summary>
    /// The name of the guidance line the device sent with its last request, and the lines of that name it sent in a row, if that
    /// request was at most a few seconds before.
    /// </summary>
    public LineRow? LastLineOf(Guid deviceId, Guid fieldId, DateTimeOffset now) => Last(deviceId, fieldId, now)?.Line;

    private LastRequest? Last(Guid deviceId, Guid fieldId, DateTimeOffset now) =>
        _lastRequest.TryGetValue(deviceId, out var last) && last is { } request && request.FieldId == fieldId
            && now - request.At >= TimeSpan.Zero && now - request.At <= Directly
            ? request
            : null;

    private sealed record LastRequest(Guid FieldId, DateTimeOffset At, Guid? ReadVersionId, LineRow? Line);
}

/// <summary>Guidance lines of one name that a device sent in a row (ADR-0033).</summary>
/// <param name="Part">The part key of the name.</param>
/// <param name="Lines">The lines sent so far.</param>
public sealed record LineRow(string Part, IReadOnlyList<GuidanceLine> Lines);
