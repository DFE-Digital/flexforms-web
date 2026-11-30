using GovUK.Dfe.FlexForms.PlaywrightTests.Api;
using GovUK.Dfe.FlexForms.PlaywrightTests.Api.Builders;
using GovUK.Dfe.FlexForms.PlaywrightTests.Infrastructure;
using GovUK.Dfe.FlexForms.PlaywrightTests.Pages;
using GovUK.Dfe.FlexForms.PlaywrightTests.Pages.Admin;
using GovUK.Dfe.FlexForms.PlaywrightTests.Support;

namespace GovUK.Dfe.FlexForms.PlaywrightTests.Tests.Admin;

[TestFixture(Description = "Organisation settings")]
[NonParallelizable] // modifies tenant config
public sealed class OrganisationSettingsTests : PlaywrightTestBase
{
    private CreateApplicationResponse _application = null!;

    [OneTimeSetUp]
    public async Task CreateApplicationAsync()
    {
        var createRequest = ApplicationBuilder.CreateApplicationRequest(ApiConfig.TemplateId);
        _application = await ApplicationApi.CreateApplicationAsync(AdminApiClient, createRequest);
    }

    [SetUp]
    public async Task AdminLoginAndNavigateToOrganisationSettingsAsync()
    {
        await LoginAsync("admin");
        var adminPage = new AdminPage(Page);
        await adminPage.GoToAsync();
        await adminPage.OpenOrganisationSettingsAsync();
    }

    [TestCase(TestName = "Admin can update the application terminology")]
    [CiRetry]
    public async Task AdminCanUpdateTheApplicationTerminologyAsync()
    {
        const string singular = "ApplicationTest";
        const string plural = "ApplicationsTest";

        var organisationSettings = new OrganisationSettings(Page);
        var dashboardPage = new DashboardPage(Page);
        var taskList = new TaskListPage(Page);

        await organisationSettings.ApplicationTerminology
            .WithSingular(singular)
            .WithPlural(plural)
            .SaveAsync();

        await dashboardPage.GoToAsync();
        await dashboardPage.ExpectHeading($"Your {plural}");
        await dashboardPage.ExpectHeading($"{plural} in progress");
        await dashboardPage.ExpectFilterApplicationsButtonAsync($"Filter {plural}");
        await dashboardPage.ExpectLinkExists($"Continue {singular}");
        await dashboardPage.ExpectHeading($"Start a new {singular}");
        await taskList.GoToAsync(_application.ApplicationReference);
        await dashboardPage.ExpectHeading($"Your {singular}");
        await dashboardPage.ExpectText($"{singular} reference:");
        await dashboardPage.ExpectText($"{singular} version:");
    }

    [TearDown]
    public async Task RestoreTerminologyAsync()
    {
        await TenantAdmin.RestoreApplicationTerminologyAsync(
            AdminApiClient,
            ApiConfig.TenantId,
            Terminology.Singular,
            Terminology.Plural);
        await TenantAdmin.RefreshTenantSettingsAsync(AdminApiClient);

        // Web cache needs to be cleared for the restored settings to show in the UI
        await LoginAsync("admin");
        await new TenantSettings(Page).RefreshSettingsAsync();
    }
}