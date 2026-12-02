using System.Security.Claims;
using GovUK.Dfe.FlexForms.Domain.Models;
using GovUK.Dfe.FlexForms.Web.Services.DynamicContent;
using Microsoft.AspNetCore.Http;

namespace GovUK.Dfe.FlexForms.Web.UnitTests.Services;

public class DynamicContentResolverTests
{
    private static readonly DynamicContentResolver Resolver = new([new CurrentUserContentSource()]);

    [Fact]
    public void Render_fills_in_user_placeholders()
    {
        var result = Resolver.Render(
            "Signed by: {user.fullName}\n\nEmail: {user.email}",
            ContextFor(new Claim(ClaimTypes.GivenName, "Ada"), new Claim(ClaimTypes.Surname, "Lovelace"), new Claim(ClaimTypes.Email, "ada@example.test")));

        // "." is escaped for Markdown, and still reads as "." once rendered.
        Assert.Equal("Signed by: Ada Lovelace\n\nEmail: ada@example\\.test", result);
    }

    [Fact]
    public void Render_removes_known_placeholder_with_no_value()
    {
        var result = Resolver.Render("Signed by: {user.fullName}|{user.email}", ContextFor());

        Assert.Equal("Signed by: |", result);
    }

    [Fact]
    public void Render_uses_default_when_known_placeholder_has_no_value()
    {
        var result = Resolver.Render("Signed by: {user.fullName ?? the signatory}", ContextFor());

        Assert.Equal("Signed by: the signatory", result);
    }

    [Fact]
    public void Render_ignores_default_when_value_is_present()
    {
        var result = Resolver.Render(
            "Signed by: {user.fullName ?? the signatory}",
            ContextFor(new Claim(ClaimTypes.Name, "Ada Lovelace")));

        Assert.Equal("Signed by: Ada Lovelace", result);
    }

    [Fact]
    public void Render_leaves_unknown_braces_as_written()
    {
        var result = Resolver.Render("Use {curly} brackets and {user.fullname}", ContextFor(new Claim(ClaimTypes.Name, "Ada")));

        Assert.Equal("Use {curly} brackets and ", result);
    }

    [Fact]
    public void Render_leaves_unknown_braces_with_defaults_as_written()
    {
        var result = Resolver.Render("Use {curly ?? literal} here", ContextFor());

        Assert.Equal("Use {curly ?? literal} here", result);
    }

    [Theory]
    [InlineData("**Ada**", "\\*\\*Ada\\*\\*")]
    [InlineData("a_b_c", "a\\_b\\_c")]
    [InlineData("[link](http://x)", "\\[link\\]\\(http://x\\)")]
    [InlineData("<b>x</b>", "\\<b\\>x\\</b\\>")]
    [InlineData("# heading", "\\# heading")]
    public void Render_escapes_markdown_in_values(string name, string expected)
    {
        var result = Resolver.Render("{user.fullName}", ContextFor(new Claim(ClaimTypes.Name, name)));

        Assert.Equal(expected, result);
    }

    [Fact]
    public void Render_does_not_treat_a_value_as_a_placeholder()
    {
        var result = Resolver.Render(
            "{user.fullName} {user.email}",
            ContextFor(new Claim(ClaimTypes.Name, "{user.email}"), new Claim(ClaimTypes.Email, "ada@example.test")));

        // The value is inserted once as text (with "." escaped like any other value), not filled in a second time.
        Assert.Equal("{user\\.email} ada@example\\.test", result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Render_returns_empty_for_blank_content(string? content)
    {
        Assert.Equal(string.Empty, Resolver.Render(content, ContextFor()));
    }

    [Fact]
    public void Render_combines_values_from_every_source()
    {
        var resolver = new DynamicContentResolver([new CurrentUserContentSource(), new FixedSource("other.value", "extra")]);

        var result = resolver.Render("{user.fullName}: {other.value}", ContextFor(new Claim(ClaimTypes.Name, "Ada")));

        Assert.Equal("Ada: extra", result);
    }

    [Fact]
    public void Render_overrides_win_over_source_values()
    {
        var result = Resolver.Render(
            "{user.fullName} / {user.email}",
            ContextFor(new Claim(ClaimTypes.Name, "Viewer"), new Claim(ClaimTypes.Email, "viewer@example.test")),
            new Dictionary<string, string> { [CurrentUserContentSource.FullNameKey] = "Signer *One*" });

        Assert.Equal("Signer \\*One\\* / viewer@example\\.test", result);
    }

    [Fact]
    public void Render_ignores_blank_overrides()
    {
        var result = Resolver.Render(
            "{user.fullName}",
            ContextFor(new Claim(ClaimTypes.Name, "Viewer")),
            new Dictionary<string, string> { [CurrentUserContentSource.FullNameKey] = "  " });

        Assert.Equal("Viewer", result);
    }

    [Fact]
    public void Render_fills_field_placeholders_from_overrides()
    {
        var result = Resolver.Render(
            "Chair: {field.chair}",
            ContextFor(),
            new Dictionary<string, string> { [DynamicContentPlaceholders.FieldKey("chair")] = "Prof X" });

        Assert.Equal("Chair: Prof X", result);
    }

    [Fact]
    public void Built_in_session_keys_have_values_from_CurrentUserContentSource()
    {
        IDynamicContentSource[] sources = [new CurrentUserContentSource()];
        var context = ContextFor(
            new Claim(ClaimTypes.GivenName, "Ada"),
            new Claim(ClaimTypes.Surname, "Lovelace"),
            new Claim(ClaimTypes.Email, "ada@example.test"));

        var supplied = sources.SelectMany(source => source.GetValues(context).Keys).ToHashSet(StringComparer.Ordinal);

        Assert.Contains(CurrentUserContentSource.FullNameKey, supplied);
        Assert.Contains(CurrentUserContentSource.EmailKey, supplied);
    }

    [Fact]
    public void CurrentUserContentSource_leaves_out_values_the_user_does_not_have()
    {
        var values = new CurrentUserContentSource().GetValues(ContextFor(new Claim(ClaimTypes.Email, "ada@example.test")));

        Assert.False(values.ContainsKey(CurrentUserContentSource.FullNameKey));
        Assert.Equal("ada@example.test", values[CurrentUserContentSource.EmailKey]);
    }

    private static DefaultHttpContext ContextFor(params Claim[] claims) =>
        new() { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test")) };

    private sealed class FixedSource(string key, string value) : IDynamicContentSource
    {
        public IReadOnlyDictionary<string, string> GetValues(HttpContext httpContext) =>
            new Dictionary<string, string> { [key] = value };
    }
}
