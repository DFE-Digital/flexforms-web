using GovUK.Dfe.CoreLibs.Contracts.ExternalApplications.Enums;
using GovUK.Dfe.FlexForms.Web.IntegrationTests.Hosting;

namespace GovUK.Dfe.FlexForms.Web.IntegrationTests.Pages;

/// <summary>
/// Check your answers offers the submit button only to the lead applicant. An admin can open anyone's
/// application, but is told only the lead applicant can submit it.
/// </summary>
public sealed class ApplicationPreviewPageTests(FlexFormsWebHost host) : IClassFixture<FlexFormsWebHost>
{
    private const string Reference = "APP-ALPHA-0001";
    private const string LeadOnlyMessage = "Only the lead applicant can submit this application.";

    [Fact]
    public async Task AnAdminWhoIsNotTheLeadApplicant_ShouldNotBeOfferedSubmit()
    {
        TestApplications.StubOpened(
            host.Api, TestUser.Admin, TestUser.ApplicantApplicationId, Reference, ApplicationStatus.InProgress, leadApplicant: TestUser.Applicant);
        using var admin = await host.SignInAsync(TestUser.Admin);

        var preview = await HtmlPage.GetAsync(admin, $"/applications/{Reference}?preview=true");

        Assert.Null(preview.Query("#submit-application-button"));
        Assert.Contains(preview.QueryAll(".govuk-inset-text"), inset => inset.TextContent.Trim() == LeadOnlyMessage);
    }

    [Fact]
    public async Task TheLeadApplicant_ShouldBeOfferedSubmit()
    {
        TestApplications.StubOpened(host.Api, TestUser.Applicant, TestUser.ApplicantApplicationId, Reference, ApplicationStatus.InProgress);
        using var applicant = await host.SignInAsync(TestUser.Applicant);

        var preview = await HtmlPage.GetAsync(applicant, $"/applications/{Reference}?preview=true");

        var submit = preview.Query("#submit-application-button");
        Assert.NotNull(submit);
        Assert.False(submit.HasAttribute("disabled"));
        Assert.DoesNotContain(LeadOnlyMessage, preview.Text);
    }
}
