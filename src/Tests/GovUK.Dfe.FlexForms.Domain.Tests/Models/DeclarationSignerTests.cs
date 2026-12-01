using GovUK.Dfe.FlexForms.Domain.Models;

namespace GovUK.Dfe.FlexForms.Domain.Tests.Models;

public class DeclarationSignerTests
{
    [Fact]
    public void WithSigner_adds_trimmed_name_and_email_without_changing_other_data()
    {
        var data = new Dictionary<string, object> { ["chair"] = "Jane" };

        var result = DeclarationSigner.WithSigner(data, "  Owen Lakin ", " owen@example.test ");

        Assert.Equal("Owen Lakin", result[DeclarationSigner.NameKey]);
        Assert.Equal("owen@example.test", result[DeclarationSigner.EmailKey]);
        Assert.Equal("Jane", result["chair"]);
    }

    [Fact]
    public void WithSigner_does_not_modify_the_original_dictionary()
    {
        var data = new Dictionary<string, object> { ["chair"] = "Jane" };

        _ = DeclarationSigner.WithSigner(data, "Owen Lakin", "owen@example.test");

        Assert.False(data.ContainsKey(DeclarationSigner.NameKey));
    }

    [Fact]
    public void WithSigner_replaces_an_earlier_signer_and_clears_it_when_details_are_missing()
    {
        var data = new Dictionary<string, object>
        {
            [DeclarationSigner.NameKey] = "Previous Signer",
            [DeclarationSigner.EmailKey] = "previous@example.test"
        };

        var result = DeclarationSigner.WithSigner(data, null, "   ");

        Assert.False(result.ContainsKey(DeclarationSigner.NameKey));
        Assert.False(result.ContainsKey(DeclarationSigner.EmailKey));
    }

    [Fact]
    public void GetName_and_GetEmail_return_null_when_declaration_predates_signer_details()
    {
        var data = new Dictionary<string, object> { ["chair"] = "Jane" };

        Assert.Null(DeclarationSigner.GetName(data));
        Assert.Null(DeclarationSigner.GetEmail(data));
    }

    [Fact]
    public void GetName_and_GetEmail_return_stored_values()
    {
        var data = new Dictionary<string, object>
        {
            [DeclarationSigner.NameKey] = "Owen Lakin",
            [DeclarationSigner.EmailKey] = "owen@example.test"
        };

        Assert.Equal("Owen Lakin", DeclarationSigner.GetName(data));
        Assert.Equal("owen@example.test", DeclarationSigner.GetEmail(data));
    }
}
