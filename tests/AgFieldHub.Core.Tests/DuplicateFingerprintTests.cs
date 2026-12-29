using System.Security.Cryptography;
using System.Text;
using AgFieldHub.Core.Domain;
using AgFieldHub.Core.Operations;

namespace AgFieldHub.Core.Tests;

public sealed class DuplicateFingerprintTests
{
    /// <summary>Stored fingerprints must stay valid in later versions, so the text they are made from is fixed here.</summary>
    [Fact]
    public void The_hashed_text_does_not_change()
    {
        var boundary = new Boundary([new(47.5, 8), new(47.25, -8.125)], [[new(1e-7, 2)], []]);

        Assert.Equal(
            Hash("""{"Name":"NORTH \u0026 S\u00DCD","Boundary":{"Outer":[{"Latitude":47.5,"Longitude":8},{"Latitude":47.25,"Longitude":-8.125}],"Holes":[[{"Latitude":1E-07,"Longitude":2}],[]]}}"""),
            DuplicateFingerprint.Of(new FieldState(" North & Süd ", default, boundary, [])));
        Assert.Equal(
            Hash("""{"Name":"NORTH","Boundary":null}"""), DuplicateFingerprint.Of(new FieldState("north", default, null, [])));
    }

    private static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
