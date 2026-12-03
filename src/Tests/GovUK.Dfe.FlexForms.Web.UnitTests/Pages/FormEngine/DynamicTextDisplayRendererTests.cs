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
}