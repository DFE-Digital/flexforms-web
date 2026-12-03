using System.Security.Claims;
using GovUK.Dfe.FlexForms.Application.Interfaces;
using GovUK.Dfe.FlexForms.Web.Pages.FormEngine;
using NSubstitute;

namespace GovUK.Dfe.FlexForms.Web.UnitTests.Pages.FormEngine;

public class DynamicTextDisplayRendererTests
{
    [Fact]
    public void Render_fills_user_and_field_placeholders()
    {
        var formatting = Substitute.For<IFieldFormattingService>();
        formatting.HasFieldValue("chair", Arg.Any<Dictionary<string, object>>()).Returns(true);
        formatting.GetFormattedFieldValue("chair", Arg.Any<Dictionary<string, object>>()).Returns("Jane");
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.GivenName, "Ada"),
            new Claim(ClaimTypes.Surname, "Lovelace"),
            new Claim(ClaimTypes.Email, "ada@example.test")
        ], "Test"));

        var html = new DynamicTextDisplayRenderer(formatting).Render(
            "Signed by {user.fullName}. Email {user.email}. Chair {field.chair}",
            new Dictionary<string, object>(),
            user);

        Assert.Contains("Ada Lovelace", html);
        Assert.Contains("ada@example.test", html);
        Assert.Contains("Jane", html);
    }

    [Theory]
    [InlineData("Chair {field.chair}")]
    [InlineData("Chair { field.chair }")]
    [InlineData("Chair {field.chair }")]
    [InlineData("Chair { field.chair ?? nobody }")]
    public void Render_fills_field_placeholders_with_whitespace_inside_the_braces(string markdown)
    {
        var formatting = Substitute.For<IFieldFormattingService>();
        formatting.HasFieldValue("chair", Arg.Any<Dictionary<string, object>>()).Returns(true);
        formatting.GetFormattedFieldValue("chair", Arg.Any<Dictionary<string, object>>()).Returns("Jane");

        var html = new DynamicTextDisplayRenderer(formatting).Render(markdown, new Dictionary<string, object>(), null);

        Assert.Contains("Jane", html);
        Assert.DoesNotContain("{", html);
    }

    [Fact]
    public void Render_blanks_unanswered_field_and_user_placeholders()
    {
        var formatting = Substitute.For<IFieldFormattingService>();

        var html = new DynamicTextDisplayRenderer(formatting).Render(
            "Chair [{field.chair}] Name [{user.fullName}] Other [{ field.other }]",
            new Dictionary<string, object>(),
            null);

        Assert.Contains("Chair []", html);
        Assert.Contains("Name []", html);
        Assert.Contains("Other []", html);
        Assert.DoesNotContain("{", html);
    }

    [Fact]
    public void Render_keeps_the_fallback_for_unanswered_placeholders()
    {
        var formatting = Substitute.For<IFieldFormattingService>();

        var html = new DynamicTextDisplayRenderer(formatting).Render(
            "Chair {field.chair ?? not chosen yet}. Name {user.fullName ?? Applicant}",
            new Dictionary<string, object>(),
            null);

        Assert.Contains("not chosen yet", html);
        Assert.Contains("Applicant", html);
    }

    [Fact]
    public void Render_keeps_the_fallback_when_the_same_unanswered_key_is_also_used_bare()
    {
        var formatting = Substitute.For<IFieldFormattingService>();
        var renderer = new DynamicTextDisplayRenderer(formatting);

        var html = renderer.Render(
            "Bare [{field.chair}] then {field.chair ?? not chosen yet}",
            new Dictionary<string, object>(),
            null);
        var label = renderer.RenderPlainLabel(
            "{field.chair ?? Unnamed} / [{field.chair}] / {user.fullName ?? Applicant} [{user.fullName}]",
            new Dictionary<string, object>(),
            null);

        Assert.Contains("Bare []", html);
        Assert.Contains("not chosen yet", html);
        Assert.Equal("Unnamed / [] / Applicant []", label);
    }

    [Fact]
    public void Render_leaves_other_braces_alone()
    {
        var formatting = Substitute.For<IFieldFormattingService>();

        var html = new DynamicTextDisplayRenderer(formatting).Render(
            "Keep {something.else} as written",
            new Dictionary<string, object>(),
            null);

        Assert.Contains("{something.else}", html);
    }

    [Fact]
    public void RenderPlainLabel_decodes_entities_from_formatted_answers()
    {
        var formatting = Substitute.For<IFieldFormattingService>();
        formatting.HasFieldValue("trust", Arg.Any<Dictionary<string, object>>()).Returns(true);
        formatting.GetFormattedFieldValue("trust", Arg.Any<Dictionary<string, object>>()).Returns("Smith &amp; Sons");

        var label = new DynamicTextDisplayRenderer(formatting).RenderPlainLabel(
            "Declaration for {field.trust}",
            new Dictionary<string, object>(),
            null);

        Assert.Equal("Declaration for Smith & Sons", label);
    }
}