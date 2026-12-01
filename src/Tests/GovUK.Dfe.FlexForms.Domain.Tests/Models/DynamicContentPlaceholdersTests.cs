using GovUK.Dfe.FlexForms.Domain.Models;

namespace GovUK.Dfe.FlexForms.Domain.Tests.Models;

public class DynamicContentPlaceholdersTests
{
    [Fact]
    public void Catalogue_starts_with_the_signed_in_users_name_and_email()
    {
        Assert.Contains(DynamicContentPlaceholders.All, p => p.Key == "user.fullName");
        Assert.Contains(DynamicContentPlaceholders.All, p => p.Key == "user.email");
    }

    [Fact]
    public void Catalogue_keys_are_unique_and_described()
    {
        Assert.Equal(DynamicContentPlaceholders.All.Count, DynamicContentPlaceholders.All.Select(p => p.Key).Distinct().Count());
        Assert.All(DynamicContentPlaceholders.All, p => Assert.False(string.IsNullOrWhiteSpace(p.Description)));
    }

    [Theory]
    [InlineData("user.fullName", true)]
    [InlineData("user.email", true)]
    [InlineData("user.fullname", false)]
    [InlineData("user", false)]
    [InlineData("", false)]
    public void IsKnown_matches_catalogue_keys_exactly(string key, bool expected)
    {
        Assert.Equal(expected, DynamicContentPlaceholders.IsKnown(key));
    }

    [Fact]
    public void FindKeys_returns_keys_without_defaults()
    {
        var keys = DynamicContentPlaceholders.FindKeys("{ user.fullName } and {user.email ?? none} and {other}");

        Assert.Equal(["user.fullName", "user.email", "other"], keys);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("No placeholders here")]
    public void FindKeys_returns_nothing_when_there_are_no_tags(string? content)
    {
        Assert.Empty(DynamicContentPlaceholders.FindKeys(content));
    }

    [Fact]
    public void FindUnknown_flags_misspelt_user_placeholders_only()
    {
        var unknown = DynamicContentPlaceholders.FindUnknown(
            "{user.fullName} {user.fullname} {user.fullname} {user.phone ?? none} {curly}");

        Assert.Equal(["user.fullname", "user.phone"], unknown);
    }

    [Fact]
    public void FindUnknown_returns_nothing_for_known_placeholders()
    {
        Assert.Empty(DynamicContentPlaceholders.FindUnknown("Signed by: {user.fullName}\n\nEmail: {user.email}"));
    }
}
