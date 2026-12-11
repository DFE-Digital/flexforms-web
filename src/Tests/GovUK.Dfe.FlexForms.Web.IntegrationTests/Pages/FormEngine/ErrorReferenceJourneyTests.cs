using System.Net;
using System.Text.RegularExpressions;
using AngleSharp.Html.Dom;
using GovUK.Dfe.FlexForms.Web.IntegrationTests.Hosting;

namespace GovUK.Dfe.FlexForms.Web.IntegrationTests.Pages.FormEngine;

/// <summary>
/// The December 2026 incident: the Application Gateway firewall in front of the API answered some uploads
/// with an HTML 403. Users were told they had no permission to upload, and nothing in the logs said what
/// had answered. The user must see an upload error with a 6-digit reference, never a permission message.
/// </summary>
public sealed partial class ErrorReferenceJourneyTests(FlexFormsWebHost host) : IClassFixture<FlexFormsWebHost>
{
    private const string GatewayBlockPage =
        "<html><head><title>403 Forbidden</title></head><body><center><h1>403 Forbidden</h1></center>" +
        "<hr><center>Microsoft-Azure-Application-Gateway/v2</center></body></html>";

    [Fact]
    public async Task AnUploadBlockedByTheGatewayFirewall_ShowsUploadFailedWithAnErrorReference()
    {
        var applicant = TestUser.NewApplicant("gateway.blocked.upload@alpha.example");
        var reference = AllFeaturesTemplate.StubApplication(host.Api, applicant);
        host.Api.RespondWithGatewayPage(
            StubFlexFormsApi.Request("POST", "/v1/applications/*/files", applicant), 403, GatewayBlockPage);
        using var client = await host.SignInAsync(applicant);
        var journey = await FormJourney.OpenAsync(client, reference, "configured-fields", "document-upload-page");

        var form = journey.Page.FormWithButton("Upload file");
        using var response = await PostFileAsync(client, form, "it's my plan (final).pdf");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var page = await HtmlPage.FollowAsync(client, response);
        Assert.Contains("Your file could not be uploaded. Try again.", page.Text);
        Assert.DoesNotContain("permission", page.Text, StringComparison.OrdinalIgnoreCase);
        var shown = page.Query("[data-error-reference]")?.GetAttribute("data-error-reference");
        Assert.Matches(SixDigits(), shown);
        Assert.Contains($"quote error reference {shown}", page.Text);

        // The reference is used up by the page that showed it: reloading shows no stale reference.
        var reloaded = await HtmlPage.GetAsync(client, page.Path);
        Assert.Null(reloaded.Query("[data-error-reference]"));
    }

    /// <summary>Posts the upload form as a browser does: multipart, with its hidden fields and the file.</summary>
    private static Task<HttpResponseMessage> PostFileAsync(HttpClient client, IHtmlFormElement form, string fileName)
    {
        var content = new MultipartFormDataContent();
        foreach (var input in form.Elements.OfType<IHtmlInputElement>())
        {
            if (input.Type is "hidden" && !string.IsNullOrEmpty(input.Name))
                content.Add(new StringContent(input.Value), input.Name);
        }

        content.Add(new ByteArrayContent("%PDF-1.4 test"u8.ToArray()), "ChooseFile", fileName);
        return client.PostAsync(form.GetAttribute("action"), content);
    }

    [GeneratedRegex(@"^\d{6}$")]
    private static partial Regex SixDigits();
}
