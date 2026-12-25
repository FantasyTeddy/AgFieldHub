namespace AgFieldHub.Core.Domain;

/// <summary>A version such as 1.2.3, or 1.3.0-beta.1 before its release.</summary>
public sealed record ReleaseVersion(Version Number, string? PreRelease)
{
    /// <summary>Reads a version or the tag of a release, with or without "v" and build information ("+..."). Null if it is none.</summary>
    public static ReleaseVersion? Parse(string? text)
    {
        var version = (text ?? string.Empty).Trim();
        if (version.StartsWith('v') || version.StartsWith('V'))
        {
            version = version[1..];
        }

        version = version.Split('+', 2)[0];
        var parts = version.Split('-', 2);
        return parts[0].Count(character => character == '.') == 2 && Version.TryParse(parts[0], out var number)
            ? new ReleaseVersion(number, parts.Length == 2 ? parts[1] : null)
            : null;
    }

    /// <summary>
    /// Whether this release is newer than a version. A release is newer than its own pre-releases; pre-releases of the same
    /// number are not compared, as only full releases are offered.
    /// </summary>
    public bool IsNewerThan(ReleaseVersion other) =>
        Number.CompareTo(other.Number) is var order and not 0
            ? order > 0
            : PreRelease is null && other.PreRelease is not null;

    public override string ToString() => PreRelease is null ? Number.ToString() : $"{Number}-{PreRelease}";
}
