using System.Text.Json;
using GovUK.Dfe.CoreLibs.Contracts.ExternalApplications.Enums;
using GovUK.Dfe.CoreLibs.Contracts.ExternalApplications.Models.Response;
using GovUK.Dfe.FlexForms.Web.IntegrationTests.Hosting;

namespace GovUK.Dfe.FlexForms.Web.IntegrationTests.Pages.Admin;

/// <summary>
/// An admin overriding a status label for a form: the label reaches the API, and dashboards show it
/// straight away, although the Web host caches each form's labels.
/// </summary>
public sealed class CustomStatusLabelsPageTests(FlexFormsWebHost host) : IClassFixture<FlexFormsWebHost>
{
    private static readonly string StatusesPath = $"/v1/templates/{IntegrationTestTenant.TemplateId}/custom-statuses";

    private static readonly TestUser Applicant = TestUser.NewApplicant(
        "status.labels@alpha.example",
        IntegrationTestTenant.Application(Guid.Parse("aaaaaaaa-0000-4000-8000-000000000301"), "APP-LABEL-CREATED", ApplicationStatus.Created),
        IntegrationTestTenant.Application(Guid.Parse("aaaaaaaa-0000-4000-8000-000000000302"), "APP-LABEL-PROGRESS", ApplicationStatus.InProgress),
        IntegrationTestTenant.Application(Guid.Parse("aaaaaaaa-0000-4000-8000-000000000303"), "APP-LABEL-SUBMITTED", ApplicationStatus.Submitted));

    private static readonly Guid LabelsStubId = Guid.Parse("aaaaaaaa-0000-4000-8000-0000000000c3");

    [Fact]
    public async Task Save_ShouldSendTheLabelToTheApi_AndDashboardsShowEveryCustomLabelStraightAway()
    {
        using var applicant = await host.SignInAsync(Applicant);
        Assert.Equal("In progress", StatusOf(await HtmlPage.GetAsync(applicant, "/applications/dashboard"), "APP-LABEL-PROGRESS"));

        // What the API serves once the labels are saved. The Web host has the old labels cached.
        host.Api.Respond(
            StubFlexFormsApi.Request("GET", StatusesPath),
            new[]
            {
                Label(ApplicationStatus.Created, "Playwright created label"),
                Label(ApplicationStatus.InProgress, "Playwright in progress label"),
                Label(ApplicationStatus.Submitted, "Playwright submitted label"),
            },
            priority: 1,
            id: LabelsStubId);
        host.Api.Respond(
            StubFlexFormsApi.Request("POST", StatusesPath, TestUser.Admin),
            Label(ApplicationStatus.InProgress, "Playwright in progress label"),
            status: 201);
        try
        {
            Assert.Equal("In progress", StatusOf(await HtmlPage.GetAsync(applicant, "/applications/dashboard"), "APP-LABEL-PROGRESS"));
            using var admin = await host.SignInAsync(TestUser.Admin);
            var savedBefore = host.Api.Received("POST", StatusesPath).Count;

            var page = await HtmlPage.GetAsync(
                admin, $"/admin/custom-status-label-overrides?selectedTemplateId={IntegrationTestTenant.TemplateId}&status=InProgress");
            using var response = await page.SubmitAsync(admin, page.FormWith("BaseStatusOverrideValue"), new Dictionary<string, string?>
            {
                ["SelectedBaseStatus"] = "InProgress",
                ["BaseStatusOverrideValue"] = "Playwright in progress label",
            });

            await HtmlPage.FollowAsync(admin, response);
            using var sent = JsonDocument.Parse(host.Api.Received("POST", StatusesPath).Skip(savedBefore).Single().Body!);
            Assert.Equal("Playwright in progress label", Property(sent.RootElement, "label").GetString());
            Assert.Equal(nameof(ApplicationStatus.InProgress), Property(sent.RootElement, "applicationStatus").ToString());

            var dashboard = await HtmlPage.GetAsync(applicant, "/applications/dashboard");
            Assert.Equal("Playwright created label", StatusOf(dashboard, "APP-LABEL-CREATED"));
            Assert.Equal("Playwright in progress label", StatusOf(dashboard, "APP-LABEL-PROGRESS"));
            Assert.Equal("Playwright submitted label", StatusOf(dashboard, "APP-LABEL-SUBMITTED"));
        }
        finally
        {
            host.Api.Remove(LabelsStubId);
        }
    }

    private static CustomApplicationStatusDto Label(ApplicationStatus status, string label) => new()
    {
        TemplateId = IntegrationTestTenant.TemplateId,
        ApplicationStatus = status,
        Label = label,
    };

    private static string? StatusOf(HtmlPage dashboard, string reference)
        => dashboard.QueryAll("table tbody tr")
            .Single(row => row.TextContent.Contains(reference))
            .QuerySelector(".govuk-tag")?.TextContent.Trim();

    private static JsonElement Property(JsonElement element, string name)
        => element.EnumerateObject().Single(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)).Value;
}
