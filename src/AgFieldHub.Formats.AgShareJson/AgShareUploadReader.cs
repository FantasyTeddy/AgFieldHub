using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Ports;
using static AgFieldHub.Formats.AgShareJson.AgShareJsonReading;

namespace AgFieldHub.Formats.AgShareJson;

/// <summary>Reads the field sent with a full upload of the AgShare protocol (<c>UploadFieldDto</c>).</summary>
public sealed class AgShareUploadReader : IFormatReader
{
    public string Format => FormatNames.AgShareUpload;

    /// <summary>Reads a complete field. The previous state is not needed.</summary>
    public FieldReading Read(ReadOnlySpan<byte> data, FieldState? previous)
    {
        var upload = Parse<UploadFieldDto>(data, "upload");
        if (upload.Origin is null)
        {
            throw new InvalidFieldDataException("The upload has no origin.");
        }

        var state = new FieldState(
            upload.Name ?? string.Empty,
            ToPoint(upload.Origin),
            ToBoundary(upload.Boundary),
            [.. (upload.AbLines ?? []).Select(ToGuidanceLine)]);

        return new FieldReading(state, upload.IsPublic);
    }
}
