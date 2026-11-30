using System.Text.Json;
using GovUK.Dfe.CoreLibs.Contracts.ExternalApplications.Models.Response;
using GovUK.Dfe.FlexForms.Web.IntegrationTests.Hosting;

namespace GovUK.Dfe.FlexForms.Web.IntegrationTests.Pages.Admin;

/// <summary>
/// An admin switching a form live or not live from the admin home, and the preview banner that a form
/// which is not live carries once it is chosen.
/// </summary>
public sealed class TemplateLiveStatusPageTests : IClassFixture<FlexFormsWebHost>
{
    private const string PreviewFormName = "Preview only form";
    private static readonly Guid PreviewFormId = Guid.Parse("aaaaaaaa-0000-4000-8000-000000000121");
    private static readonly TestUser Admin = TestUser.NewAdmin("live.status@alpha.example", PreviewFormId);

    private readonly FlexFormsWebHost _host;

    public TemplateLiveStatusPageTests(FlexFormsWebHost host)
    {
        _host = host;
        host.Api.Respond(
            StubFlexFormsApi.Request("GET", "/v1/templates"),
            new[]
            {
                Template(IntegrationTestTenant.TemplateId, IntegrationTestTenant.TemplateName, isLive: true),
                Template(PreviewFormId, PreviewFormName, isLive: false),
            },
            priority: 1);
        host.Api.Respond(
            StubFlexFormsApi.Request("PUT", "/v1/templates/*/live", Admin),
            Template(PreviewFormId, PreviewFormName, isLive: true));
        host.Api.Get($"/v1/templates/{PreviewFormId}/custom-statuses", Array.Empty<CustomApplicationStatusDto>());
        host.Api.Get($"/v1/templates/{PreviewFormId}/schema", new TemplateSchemaDto
        {
            TemplateId = PreviewFormId,
            TemplateVersionId = Guid.Parse("aaaaaaaa-0000-4000-8000-000000000122"),
            VersionNumber = "0.1.0",
            JsonSchema = IntegrationTestTenant.TemplateJson(PreviewFormId),
        });
    }

    [Theory]
    [InlineData(PreviewFormName, "Make live", true, "Template is now live for end users.")]
    [InlineData(IntegrationTestTenant.TemplateName, "Make not live", false, "Template is no longer live for end users.")]
    public async Task LiveSwitch_ShouldTellTheApi_AndConfirm(string formName, string button, bool expectedIsLive, string expectedMessage)
    {
        using var admin = await _host.SignInAsync(Admin);
        var sentBefore = LiveRequests().Count;

        var home = await HtmlPage.GetAsync(admin, "/admin");
        var form = home.QueryAll("form")
            .OfType<AngleSharp.Html.Dom.IHtmlFormElement>()
            .Single(f => f.TextContent.Contains(button) && FormRow(f).Contains(formName));
        using var response = await home.SubmitAsync(admin, form);

        var after = await HtmlPage.FollowAsync(admin, response);
        Assert.Contains(expectedMessage, after.Query(".govuk-notification-banner--success")?.TextContent);
        var sent = LiveRequests().Skip(sentBefore).Single();
        Assert.Contains(formName == PreviewFormName ? PreviewFormId.ToString() : IntegrationTestTenant.TemplateId.ToString(), sent.Path);
        using var body = JsonDocument.Parse(sent.Body!);
        Assert.Equal(expectedIsLive, body.RootElement.EnumerateObject().Single(p => p.NameEquals("isLive")).Value.GetBoolean());
    }

    [Theory]
    [InlineData(PreviewFormName, true)]
    [InlineData(IntegrationTestTenant.TemplateName, false)]
    public async Task ChoosingAForm_ShouldCarryThePreviewBanner_OnlyWhenTheFormIsNotLive(string formName, bool expectBanner)
    {
        using var admin = await _host.SignInAsync(Admin);

        var chooser = await HtmlPage.GetAsync(admin, "/templates");
        var formId = formName == PreviewFormName ? PreviewFormId : IntegrationTestTenant.TemplateId;
        using var chosen = await chooser.SubmitAsync(
            admin, chooser.FormWith("SelectedTemplateId"), new Dictionary<string, string?> { ["SelectedTemplateId"] = formId.ToString() });
        Assert.Equal(System.Net.HttpStatusCode.Redirect, chosen.StatusCode);

        var dashboard = await HtmlPage.GetAsync(admin, "/applications/dashboard");
        var banner = dashboard.QueryAll(".environment-banner").Any(b => b.TextContent.Contains($"THIS IS A PREVIEW OF {formName}"));
        Assert.Equal(expectBanner, banner);
    }

    private IReadOnlyList<WireMock.IRequestMessage> LiveRequests() => _host.Api.Received("PUT", "/v1/templates/*/live");

    private static string FormRow(AngleSharp.Dom.IElement form)
        => (form.Closest("tr") ?? form.Closest(".govuk-summary-list__row") ?? form.Closest(".govuk-summary-card") ?? form.ParentElement!.ParentElement!)
            .TextContent;

    private static TemplateDto Template(Guid id, string name, bool isLive) => new()
    {
        TemplateId = id,
        Name = name,
        CreatedOn = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
        LatestVersionNumber = "1.0.0",
        IsLive = isLive,
    };
}
