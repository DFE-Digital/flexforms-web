using GovUK.Dfe.CoreLibs.Contracts.ExternalApplications.Enums;
using GovUK.Dfe.FlexForms.Web.IntegrationTests.Hosting;

namespace GovUK.Dfe.FlexForms.Web.IntegrationTests.Pages;

/// <summary>
/// The organisation settings an admin saves reach the pages through the tenant's configuration. Each test
/// serves the settings the platform API would after a save, and checks the pages that show them.
/// </summary>
public sealed class TenantSettingsDisplayTests(FlexFormsWebHost host) : IClassFixture<FlexFormsWebHost>, IAsyncLifetime
{
    private const string Reference = "APP-ALPHA-0001";

    public Task InitializeAsync()
    {
        TestApplications.StubOpened(host.Api, TestUser.Applicant, TestUser.ApplicantApplicationId, Reference, ApplicationStatus.InProgress);
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => host.UseTenantSettingsAsync();

    [Fact]
    public async Task NotificationBanner_ShouldShowOnTheDashboardTaskListAndAdminHome_WhenEnabled()
    {
        await host.UseTenantSettingsAsync(new Dictionary<string, string?>
        {
            ["NotificationBanner:Enabled"] = "true",
            ["NotificationBanner:Heading"] = "Planned maintenance",
            ["NotificationBanner:Message"] = "The service is unavailable on Saturday.",
        });
        using var applicant = await host.SignInAsync(TestUser.Applicant);
        using var admin = await host.SignInAsync(TestUser.Admin);

        var pages = new[]
        {
            await HtmlPage.GetAsync(applicant, "/applications/dashboard"),
            await HtmlPage.GetAsync(applicant, $"/applications/{Reference}"),
            await HtmlPage.GetAsync(admin, "/admin"),
        };

        Assert.All(pages, page =>
        {
            var banner = page.Query(".app-notification-banner");
            Assert.NotNull(banner);
            Assert.Equal("Planned maintenance", banner.QuerySelector(".govuk-notification-banner__title")?.TextContent.Trim());
            Assert.Equal("The service is unavailable on Saturday.", banner.QuerySelector(".govuk-notification-banner__content p.govuk-body")?.TextContent.Trim());
        });
    }

    [Fact]
    public async Task NotificationBanner_ShouldRenderMarkdownAndSanitiseUnsafeHtml()
    {
        await host.UseTenantSettingsAsync(new Dictionary<string, string?>
        {
            ["NotificationBanner:Enabled"] = "true",
            ["NotificationBanner:Heading"] = "Notice",
            ["NotificationBanner:Message"] = "Read the **guidance** on [GOV.UK](https://www.gov.uk) or <script>alert(1)</script>contact [support](mailto:support@example.com).",
        });
        using var applicant = await host.SignInAsync(TestUser.Applicant);

        var page = await HtmlPage.GetAsync(applicant, "/applications/dashboard");

        var content = page.Query(".app-notification-banner .govuk-notification-banner__content");
        Assert.NotNull(content);
        Assert.Null(content.QuerySelector(".govuk-notification-banner__heading"));
        Assert.NotNull(content.QuerySelector("p.govuk-body"));
        Assert.Equal("guidance", content.QuerySelector("strong")?.TextContent.Trim());
        var links = content.QuerySelectorAll("a.govuk-link");
        Assert.Contains(links, a => a.GetAttribute("href") == "https://www.gov.uk" && a.TextContent.Trim() == "GOV.UK");
        Assert.Contains(links, a => a.GetAttribute("href") == "mailto:support@example.com" && a.TextContent.Trim() == "support");
        Assert.Null(content.QuerySelector("script"));
    }

    [Fact]
    public async Task NotificationBanner_ShouldNotShow_WhenDisabled()
    {
        await host.UseTenantSettingsAsync(new Dictionary<string, string?>
        {
            ["NotificationBanner:Enabled"] = "false",
            ["NotificationBanner:Heading"] = "Planned maintenance",
            ["NotificationBanner:Message"] = "The service is unavailable on Saturday.",
        });
        using var applicant = await host.SignInAsync(TestUser.Applicant);

        var page = await HtmlPage.GetAsync(applicant, "/applications/dashboard");

        Assert.Null(page.Query(".app-notification-banner"));
    }

    [Fact]
    public async Task Dashboard_ShouldUseTheTenantsHeadingsPageSizeAndFilterSetting()
    {
        await host.UseTenantSettingsAsync(new Dictionary<string, string?>
        {
            ["Dashboard:PageSize"] = "5",
            ["Dashboard:EnableApplicationFilters"] = "false",
            ["Dashboard:MainHeading"] = "Your bananas",
            ["Dashboard:InProgressHeading"] = "Bananas in progress",
            ["Dashboard:StartNewHeading"] = "Start a new banana",
            ["Dashboard:StartNewHint"] = "Here is a hint for starting a new banana",
            ["Dashboard:StartNewButtonText"] = "Create banana",
        });
        using var applicant = await host.SignInAsync(TestUser.Applicant);
        var listedBefore = host.Api.Received("GET", "/v1/me/applications").Count;

        var page = await HtmlPage.GetAsync(applicant, "/applications/dashboard");

        Assert.Equal("Your bananas", page.Heading?.TextContent.Trim());
        var headings = page.QueryAll("h2").Select(h => h.TextContent.Trim()).ToList();
        Assert.Contains("Bananas in progress", headings);
        Assert.Contains("Start a new banana", headings);
        Assert.Contains("Here is a hint for starting a new banana", page.Text);
        Assert.Equal("Create banana", page.Query("#start-new-application-button")?.TextContent.Trim());
        Assert.Null(page.Query("[data-testid=filter-applications-button]"));
        var listed = host.Api.Received("GET", "/v1/me/applications").Skip(listedBefore).Single();
        Assert.Contains("pagesize=5", listed.RawQuery!.TrimStart('?').ToLowerInvariant().Split('&'));
    }

    [Fact]
    public async Task Dashboard_ShouldOfferFilters_WhenTheTenantEnablesThem()
    {
        await host.UseTenantSettingsAsync(new Dictionary<string, string?>
        {
            ["Dashboard:EnableApplicationFilters"] = "true",
        });
        using var applicant = await host.SignInAsync(TestUser.Applicant);

        var page = await HtmlPage.GetAsync(applicant, "/applications/dashboard");

        Assert.NotNull(page.Query("[data-testid=filter-applications-button]"));
    }

    [Fact]
    public async Task CheckYourAnswers_ShouldUseTheTenantsHeadingsHintAndButton()
    {
        await host.UseTenantSettingsAsync(new Dictionary<string, string?>
        {
            ["ApplicationPreview:PageHeading"] = "Check your apple answers",
            ["ApplicationPreview:SubmitHeading"] = "Submit your apple answers",
            ["ApplicationPreview:SubmitHint"] = "Here is a hint for submitting your apple answers",
            ["ApplicationPreview:SubmitButtonText"] = "Send apples",
        });
        using var applicant = await host.SignInAsync(TestUser.Applicant);

        var page = await HtmlPage.GetAsync(applicant, $"/applications/{Reference}?preview=true");

        Assert.Equal("Check your apple answers", page.Heading?.TextContent.Trim());
        Assert.Contains("Submit your apple answers", page.QueryAll("h2").Select(h => h.TextContent.Trim()));
        Assert.Contains("Here is a hint for submitting your apple answers", page.Text);
        Assert.Contains(page.QueryAll("button"), b => b.TextContent.Trim() == "Send apples");
    }

    [Fact]
    public async Task SubmittedPage_ShouldShowTheTenantsCopyForEveryForm()
    {
        await host.UseTenantSettingsAsync(new Dictionary<string, string?>
        {
            ["ApplicationSubmittedPage:_default:PanelTitle"] = "Orange app submitted",
            ["ApplicationSubmittedPage:_default:BodyMarkdown"] =
                "## Next steps for your orange application\n\nWe will review it and get back to you shortly.",
        });
        using var applicant = await host.SignInAsync(TestUser.Applicant);

        var page = await HtmlPage.GetAsync(applicant, $"/application-submitted/{Reference}");

        Assert.Equal("Orange app submitted", page.Query(".govuk-panel__title")?.TextContent.Trim());
        Assert.Contains("Next steps for your orange application", page.QueryAll("h2").Select(h => h.TextContent.Trim()));
        Assert.Contains("We will review it and get back to you shortly.", page.Text);
    }

    [Fact]
    public async Task SubmittedPage_ShouldPreferTheFormsOwnCopy_AndFallBackToTheStandardCopyForOtherForms()
    {
        var otherTemplateId = Guid.Parse("aaaaaaaa-0000-4000-8000-000000000111");
        var otherApplicationId = Guid.Parse("aaaaaaaa-0000-4000-8000-000000000211");
        TestApplications.StubOpened(
            host.Api, TestUser.Applicant, otherApplicationId, "APP-ALPHA-0002", ApplicationStatus.Submitted, otherTemplateId);
        await host.UseTenantSettingsAsync(new Dictionary<string, string?>
        {
            ["ApplicationSubmittedPage:_default:PanelTitle"] = "",
            ["ApplicationSubmittedPage:_default:BodyMarkdown"] = "",
            [$"ApplicationSubmittedPage:{IntegrationTestTenant.TemplateId}:PanelTitle"] = "Pear app submitted",
            [$"ApplicationSubmittedPage:{IntegrationTestTenant.TemplateId}:BodyMarkdown"] = "## Next steps for your pear application",
        });
        using var applicant = await host.SignInAsync(TestUser.Applicant);

        var ownCopy = await HtmlPage.GetAsync(applicant, $"/application-submitted/{Reference}");
        var standardCopy = await HtmlPage.GetAsync(applicant, "/application-submitted/APP-ALPHA-0002");

        Assert.Equal("Pear app submitted", ownCopy.Query(".govuk-panel__title")?.TextContent.Trim());
        Assert.Contains("Next steps for your pear application", ownCopy.QueryAll("h2").Select(h => h.TextContent.Trim()));
        Assert.Equal("Application submitted", standardCopy.Query(".govuk-panel__title")?.TextContent.Trim());
        Assert.Contains("What happens next", standardCopy.QueryAll("h2").Select(h => h.TextContent.Trim()));
    }
}
