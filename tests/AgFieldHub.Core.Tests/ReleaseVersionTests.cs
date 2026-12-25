using AgFieldHub.Core.Domain;

namespace AgFieldHub.Core.Tests;

public sealed class ReleaseVersionTests
{
    [Theory]
    [InlineData("v1.0.1", "1.0.0", true)]
    [InlineData("1.10.0", "1.9.9", true)]
    [InlineData("v1.0.0", "1.0.0+abcdef0", false)]
    [InlineData("v1.0.0", "1.1.0", false)]
    [InlineData("v1.1.0", "1.1.0-beta.1", true)]
    [InlineData("v1.1.0-beta.1", "1.1.0", false)]
    public void A_release_is_newer_by_number_and_than_its_own_pre_releases(string latest, string own, bool newer)
    {
        Assert.Equal(newer, ReleaseVersion.Parse(latest)!.IsNewerThan(ReleaseVersion.Parse(own)!));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("latest")]
    [InlineData("v1")]
    [InlineData("1.2")]
    [InlineData("1.2.3.4")]
    [InlineData("1.2.x")]
    public void Other_texts_are_no_versions(string? text)
    {
        Assert.Null(ReleaseVersion.Parse(text));
    }

    [Fact]
    public void It_is_written_without_v_and_build_information()
    {
        Assert.Equal("1.2.3-beta.1", ReleaseVersion.Parse("v1.2.3-beta.1+abc")!.ToString());
    }
}
