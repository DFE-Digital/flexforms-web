using System.Net;
using GovUK.Dfe.CoreLibs.Contracts.ExternalApplications.Enums;
using GovUK.Dfe.CoreLibs.Contracts.ExternalApplications.Models.Response;
using GovUK.Dfe.FlexForms.Web.IntegrationTests.Hosting;

namespace GovUK.Dfe.FlexForms.Web.IntegrationTests.Pages.Admin;

/// <summary>
/// An admin finding who has access to an application, by its reference or by the lead applicant's email.
/// </summary>
public sealed class ContributorManagementPageTests : IClassFixture<FlexFormsWebHost>
{
    private const string Reference = "APP-ALPHA-0001";
    private const string ContributorEmail = "contributor@alpha.example";
    private const string PagePath = "/admin/contributor-management";
    private readonly FlexFormsWebHost _host;

    public ContributorManagementPageTests(FlexFormsWebHost host)
    {
        _host = host;
        TestApplications.StubOpened(
            host.Api, TestUser.Admin, TestUser.ApplicantApplicationId, Reference, ApplicationStatus.InProgress, leadApplicant: TestUser.Applicant);
        host.Api.Respond(
            StubFlexFormsApi.Request("GET", $"/v1/applications/{TestUser.ApplicantApplicationId}/contributors", TestUser.Admin),
            new[] { new UserDto { UserId = Guid.Parse("aaaaaaaa-0000-4000-8000-000000000501"), Name = "Casey Contributor", Email = ContributorEmail } });
        host.Api.Respond(
            StubFlexFormsApi.Request("GET", "/v1/users/created-applications", TestUser.Admin).WithParam("email", TestUser.Applicant.Email),
            new
            {
                userId = TestUser.Applicant.UserId,
                name = "Ada Applicant",
                email = TestUser.Applicant.Email,
                applications = new[]
                {
                    new
                    {
                        applicationId = TestUser.ApplicantApplicationId,
                        applicationReference = Reference,
                        templateName = IntegrationTestTenant.TemplateName,
                        dateCreated = new DateTime(2026, 11, 2, 9, 30, 0, DateTimeKind.Utc),
                        invitees = new[]
                        {
                            new { userId = Guid.Parse("aaaaaaaa-0000-4000-8000-000000000501"), name = "Casey Contributor", email = ContributorEmail },
                        },
                    },
                },
            });
    }

    [Fact]
    public async Task TheAdminHome_ShouldLinkToTheLookup()
    {
        using var admin = await _host.SignInAsync(TestUser.Admin);

        var home = await HtmlPage.GetAsync(admin, "/admin");

        Assert.Equal(PagePath, home.Query("#go-to-contributor-management-button")?.GetAttribute("href"));
    }

    [Fact]
    public async Task LookupByReference_ShouldListTheApplicationsContributors()
    {
        using var admin = await _host.SignInAsync(TestUser.Admin);
        var page = await HtmlPage.GetAsync(admin, PagePath);

        using var response = await page.SubmitAsync(
            admin, page.FormWith("ReferenceNumber"), new Dictionary<string, string?> { ["ReferenceNumber"] = $"  {Reference} " }, "Look up contributors");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await HtmlPage.ParseAsync(PagePath, response);
        Assert.Contains(result.QueryAll("p.govuk-body"), p => p.TextContent.Contains($"Reference {Reference}"));
        var row = Assert.Single(result.QueryAll("table.govuk-table tbody tr"));
        Assert.Contains("Casey Contributor", row.TextContent);
        Assert.Equal($"mailto:{ContributorEmail}", row.QuerySelector("a")?.GetAttribute("href"));
        var invite = result.QueryAll("a").Single(a => a.TextContent.Trim() == "Open full invite and remove UI");
        Assert.Equal($"/applications/{Reference}/contributors?templateId={IntegrationTestTenant.TemplateId}", invite.GetAttribute("href"));
    }

    [Fact]
    public async Task LookupByReference_ShouldAskForAReference_WhenNoneIsGiven()
    {
        using var admin = await _host.SignInAsync(TestUser.Admin);
        var page = await HtmlPage.GetAsync(admin, PagePath);

        using var response = await page.SubmitAsync(
            admin, page.FormWith("ReferenceNumber"), new Dictionary<string, string?> { ["ReferenceNumber"] = "  " }, "Look up contributors");

        var result = await HtmlPage.ParseAsync(PagePath, response);
        Assert.Contains("Enter an application reference number", result.Query(".govuk-error-summary")?.TextContent);
        Assert.Null(result.Query("table.govuk-table"));
    }

    [Fact]
    public async Task LookupByEmail_ShouldListTheApplicationsTheyCreated_WithTheirInvitees()
    {
        using var admin = await _host.SignInAsync(TestUser.Admin);
        var page = await HtmlPage.GetAsync(admin, PagePath);

        using var response = await page.SubmitAsync(
            admin, page.FormWith("Email"), new Dictionary<string, string?> { ["Email"] = TestUser.Applicant.Email }, "Look up applications and invites");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(
            $"{PagePath}?email={Uri.EscapeDataString(TestUser.Applicant.Email)}&currentPage=1",
            response.Headers.Location?.OriginalString);
        var result = await HtmlPage.FollowAsync(admin, response);
        var card = result.QueryAll(".govuk-summary-card")
            .Single(c => c.QuerySelector(".govuk-summary-card__title")?.TextContent.Trim().StartsWith(Reference) == true);
        Assert.Contains(card.QuerySelectorAll("tbody tr"), row => row.TextContent.Contains(ContributorEmail));
        var invite = card.QuerySelectorAll("a").Single(a => a.TextContent.Trim() == "Open full invite and remove UI");
        Assert.Equal($"/applications/{Reference}/contributors?templateId={IntegrationTestTenant.TemplateId}", invite.GetAttribute("href"));
    }

    [Fact]
    public async Task LookupByEmail_ShouldRefuseSomethingThatIsNotAnEmail()
    {
        using var admin = await _host.SignInAsync(TestUser.Admin);
        var page = await HtmlPage.GetAsync(admin, PagePath);
        var lookupsBefore = _host.Api.Received("GET", "/v1/users/created-applications").Count;

        using var response = await page.SubmitAsync(
            admin, page.FormWith("Email"), new Dictionary<string, string?> { ["Email"] = "not-an-email" }, "Look up applications and invites");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await HtmlPage.ParseAsync(PagePath, response);
        Assert.NotNull(result.Query(".govuk-error-summary"));
        Assert.Equal(lookupsBefore, _host.Api.Received("GET", "/v1/users/created-applications").Count);
    }
}
