using AgFieldHub.Core.Domain;

namespace AgFieldHub.Core.Operations;

/// <summary>Consecutive versions from the same device, shown as one upload (UI-05).</summary>
public sealed record UploadGroup(Guid? DeviceId, IReadOnlyList<FieldVersion> Versions);

/// <summary>Groups the versions of a field for the history (UI-05).</summary>
public static class VersionHistory
{
    /// <summary>
    /// Versions belong to the same upload if they come from the same device and each follows the previous one within this
    /// time. The <c>develop</c> client sends the changes of one upload within seconds; separate uploads of a field are
    /// minutes apart.
    /// </summary>
    public static readonly TimeSpan UploadWindow = TimeSpan.FromMinutes(2);

    /// <summary>
    /// The longest an upload group lasts from its first version, so that a device that uploads every minute does not end up
    /// as one group for a whole day.
    /// </summary>
    public static readonly TimeSpan MaximumUploadLength = TimeSpan.FromMinutes(10);

    /// <summary>The groups, newest first; within a group, the versions are newest first too.</summary>
    public static IReadOnlyList<UploadGroup> Group(IEnumerable<FieldVersion> versions)
    {
        var groups = new List<List<FieldVersion>>();
        foreach (var version in versions.OrderBy(version => version.Number))
        {
            var last = groups.Count > 0 ? groups[^1][^1] : null;
            if (last is not null
                && version.DeviceId is not null
                && version.DeviceId == last.DeviceId
                && version.CreatedAt - last.CreatedAt <= UploadWindow
                && version.CreatedAt - groups[^1][0].CreatedAt <= MaximumUploadLength)
            {
                groups[^1].Add(version);
            }
            else
            {
                groups.Add([version]);
            }
        }

        return [.. groups.AsEnumerable().Reverse().Select(group =>
            new UploadGroup(group[0].DeviceId, [.. group.AsEnumerable().Reverse()]))];
    }
}
