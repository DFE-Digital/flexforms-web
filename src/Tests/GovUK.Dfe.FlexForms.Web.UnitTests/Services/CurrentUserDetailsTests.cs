using System.Security.Claims;
using GovUK.Dfe.FlexForms.Web.Services;

namespace GovUK.Dfe.FlexForms.Web.UnitTests.Services;

public class CurrentUserDetailsTests
{
    [Fact]
    public void From_uses_given_name_and_surname_with_email_claim()
    {
        var model = CurrentUserDetails.From(Principal(
            new Claim(ClaimTypes.GivenName, " Ada "),
            new Claim(ClaimTypes.Surname, "Lovelace"),
            new Claim(ClaimTypes.Name, "ignored@example.test"),
            new Claim(ClaimTypes.Email, "ada@example.test")));

        Assert.Equal("Ada Lovelace", model.FullName);
        Assert.Equal("ada@example.test", model.Email);
    }

    [Fact]
    public void From_falls_back_to_name_claim_when_given_name_and_surname_are_missing()
    {
        var model = CurrentUserDetails.From(Principal(new Claim(ClaimTypes.Name, "Ada Lovelace")));

        Assert.Equal("Ada Lovelace", model.FullName);
    }

    [Fact]
    public void From_uses_surname_alone_when_given_name_is_blank()
    {
        var model = CurrentUserDetails.From(Principal(
            new Claim(ClaimTypes.GivenName, "   "),
            new Claim(ClaimTypes.Surname, "Lovelace")));

        Assert.Equal("Lovelace", model.FullName);
    }

    [Fact]
    public void From_falls_back_to_email_claim_named_email()
    {
        var model = CurrentUserDetails.From(Principal(new Claim("email", "ada@example.test")));

        Assert.Equal("ada@example.test", model.Email);
    }

    [Fact]
    public void From_returns_empty_details_when_user_is_null()
    {
        var model = CurrentUserDetails.From(null);

        Assert.Null(model.FullName);
        Assert.Null(model.Email);
    }

    [Fact]
    public void From_returns_empty_details_when_user_has_no_relevant_claims()
    {
        var model = CurrentUserDetails.From(Principal(new Claim(ClaimTypes.NameIdentifier, "user-1")));

        Assert.Null(model.FullName);
        Assert.Null(model.Email);
    }

    private static ClaimsPrincipal Principal(params Claim[] claims) =>
        new(new ClaimsIdentity(claims, "Test"));
}
