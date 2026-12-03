using GovUK.Dfe.FlexForms.Domain.Models;

namespace GovUK.Dfe.FlexForms.Domain.Tests.Models;

public class DynamicContentPlaceholdersTests
{
    [Fact]
    public void Authoring_catalogue_is_empty_so_placeholders_come_from_the_template()
    {
        Assert.Empty(DynamicContentPlaceholders.All);
    }

    [Theory]
    [InlineData("user.fullName", true)]
    [InlineData("user.email", true)]
    [InlineData("user.phone", true)]
    [InlineData("user.fullname", true)]
    [InlineData("user", false)]
    [InlineData("user.", false)]
    [InlineData("", false)]
    public void IsUserKey_matches_user_namespace_keys(string key, bool expected)
    {
        Assert.Equal(expected, DynamicContentPlaceholders.IsUserKey(key));
    }

    [Theory]
    [InlineData("user.fullName", true)]
    [InlineData("field.chair", true)]
    [InlineData("curly", false)]
    public void IsResolvablePlaceholderKey_covers_user_and_field_namespaces(string key, bool expected)
    {
        Assert.Equal(expected, DynamicContentPlaceholders.IsResolvablePlaceholderKey(key));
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
    public void FindUnknown_does_not_validate_user_placeholders()
    {
        var unknown = DynamicContentPlaceholders.FindUnknown(
            "{user.fullName} {user.fullname} {user.phone ?? none} {curly}");

        Assert.Empty(unknown);
    }

    [Fact]
    public void FindUnknown_validates_field_placeholders_against_the_template()
    {
        var answerFields = new HashSet<string>(StringComparer.Ordinal) { "chair", "date" };

        var unknown = DynamicContentPlaceholders.FindUnknown(
            "{field.chair} {field.unknown} {field.chairman}",
            answerFields);

        Assert.Equal(["field.unknown", "field.chairman"], unknown);
    }

    [Fact]
    public void FieldKey_and_TryGetFieldId_roundtrip_field_ids()
    {
        Assert.Equal("field.chair", DynamicContentPlaceholders.FieldKey("chair"));
        Assert.True(DynamicContentPlaceholders.TryGetFieldId("field.chair", out var fieldId));
        Assert.Equal("chair", fieldId);
    }

    [Fact]
    public void FindUnknown_returns_nothing_for_user_placeholders()
    {
        Assert.Empty(DynamicContentPlaceholders.FindUnknown("Name: {user.fullName}\n\nContact: {user.email}"));
    }
}