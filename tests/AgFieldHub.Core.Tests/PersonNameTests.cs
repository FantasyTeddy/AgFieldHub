using AgFieldHub.Core.Domain;
using AgFieldHub.Testing;

namespace AgFieldHub.Core.Tests;

/// <summary>Which names of people are accepted, and how they are stored (FRM-07).</summary>
[Requirement("FRM-07")]
public class PersonNameTests
{
    [Theory]
    [InlineData("  Anna  Miller ", "Anna Miller")]
    [InlineData("Anna\r\nMiller", "Anna Miller")]
    [InlineData("Jörg", "Jörg")]
    [InlineData("Anna\u202E Miller\u2069", "Anna Miller")]
    [InlineData("李", "李")]
    [InlineData("O'Brien & Sons (north)", "O'Brien & Sons (north)")]
    public void Any_text_is_a_name_on_one_line(string entered, string stored) =>
        Assert.Equal(stored, Account.NormaliseName(entered));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \t\n")]
    [InlineData("\u200B\u200D")]
    [InlineData("Anna\u0000Miller")]
    public void A_name_without_anything_to_see_or_with_control_characters_is_refused(string? entered) =>
        Assert.Null(Account.NormaliseName(entered));

    [Fact]
    public void A_name_has_at_most_100_characters()
    {
        Assert.NotNull(Account.NormaliseName(new string('a', 100)));
        Assert.Null(Account.NormaliseName(new string('a', 101)));
    }
}
