using System.Net;
using System.Text;
using System.Text.Json;
using GovUK.Dfe.FlexForms.Web.IntegrationTests.Hosting;
using WireMock;

namespace GovUK.Dfe.FlexForms.Web.IntegrationTests.Pages.Admin;

/// <summary>
/// An admin saving Organisation settings: the form's values reach the API, the API is asked to refresh
/// the tenant, and the Web host stops serving the configuration it had cached.
/// </summary>
public sealed class OrganisationSettingsPageTests(FlexFormsWebHost host) : IClassFixture<FlexFormsWebHost>, IAsyncLifetime
{
    private static readonly string SettingsPath = $"/v1/admin/tenants/{IntegrationTestTenant.Id:D}/safe-settings";

    public Task InitializeAsync()
    {
        host.Api.Respond(
            StubFlexFormsApi.Request("GET", SettingsPath, TestUser.Admin),
            new { tenantId = IntegrationTestTenant.Id, tenantName = IntegrationTestTenant.Name, settings = Array.Empty<object>() });
        host.Api.Respond(StubFlexFormsApi.Request("PUT", SettingsPath, TestUser.Admin), new { });
        host.Api.Respond(StubFlexFormsApi.Request("POST", "/v1/admin/tenants/refresh", TestUser.Admin), new { });
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => host.UseTenantSettingsAsync();

    [Fact]
    public async Task Save_ShouldSendEachSettingToTheApi_AndShowTheNewBannerWithoutWaitingForTheCache()
    {
        using var admin = await host.SignInAsync(TestUser.Admin);
        Assert.Null((await HtmlPage.GetAsync(admin, "/applications/dashboard")).Query(".app-notification-banner"));

        // What the API serves once the save lands. The Web host has the old configuration cached.
        IntegrationTestTenant.StubTenantConfiguration(host.Api, new Dictionary<string, string?>
        {
            ["NotificationBanner:Enabled"] = "true",
            ["NotificationBanner:Heading"] = "Test banner heading",
            ["NotificationBanner:Message"] = "Test banner message",
        });
        Assert.Null((await HtmlPage.GetAsync(admin, "/applications/dashboard")).Query(".app-notification-banner"));
        var savesBefore = host.Api.Received("PUT", SettingsPath).Count;
        var refreshesBefore = host.Api.Received("POST", "/v1/admin/tenants/refresh").Count;

        var settings = await HtmlPage.GetAsync(admin, "/admin/organisation-settings");
        using var response = await settings.SubmitAsync(admin, settings.FormWith("BannerEnabled"), new Dictionary<string, string?>
        {
            ["BannerEnabled"] = "true",
            ["BannerHeading"] = "  Test banner heading  ",
            ["BannerMessage"] = "Test banner message",
            ["DashboardPageSize"] = "5",
            ["DashboardEnableFilters"] = null,
            ["DashboardMainHeading"] = "Your bananas",
            ["PreviewPageHeading"] = "Check your apple answers",
            ["SubmittedPanelTitle"] = "Orange app submitted",
            ["SubmittedBodyMarkdown"] = "## Next steps",
        });

        var saved = await HtmlPage.FollowAsync(admin, response);
        Assert.Equal("Organisation settings saved.", saved.Query(".govuk-notification-banner--success .govuk-notification-banner__heading")?.TextContent.Trim());
        var sent = host.Api.Received("PUT", SettingsPath).Skip(savesBefore).Select(SentSetting).ToDictionary(s => s.Category, s => s.Settings);
        Assert.Equal(1, host.Api.Received("POST", "/v1/admin/tenants/refresh").Count - refreshesBefore);

        Assert.True(sent["NotificationBanner"].GetProperty("Enabled").GetBoolean());
        Assert.Equal("Test banner heading", sent["NotificationBanner"].GetProperty("Heading").GetString());
        Assert.Equal("Test banner message", sent["NotificationBanner"].GetProperty("Message").GetString());
        Assert.Equal(5, sent["Dashboard"].GetProperty("PageSize").GetInt32());
        Assert.False(sent["Dashboard"].GetProperty("EnableApplicationFilters").GetBoolean());
        Assert.Equal("Your bananas", sent["Dashboard"].GetProperty("MainHeading").GetString());
        Assert.Equal("Check your apple answers", sent["ApplicationPreview"].GetProperty("PageHeading").GetString());
        var defaultCopy = sent["ApplicationSubmittedPage"].GetProperty("_default");
        Assert.Equal("Orange app submitted", defaultCopy.GetProperty("PanelTitle").GetString());
        Assert.Equal("## Next steps", defaultCopy.GetProperty("BodyMarkdown").GetString());

        var dashboard = await HtmlPage.GetAsync(admin, "/applications/dashboard");
        Assert.Equal("Test banner heading", dashboard.Query(".app-notification-banner .govuk-notification-banner__title")?.TextContent.Trim());
    }

    [Fact]
    public async Task Save_ShouldStayOnThePageWithTheApisError_WhenTheApiRefuses()
    {
        host.Api.Respond(
            StubFlexFormsApi.Request("PUT", SettingsPath, TestUser.Admin),
            new { statusCode = 400, message = "Setting rejected", exceptionType = "BadRequest" },
            status: 400,
            priority: 1,
            id: RefusedSaveStubId);
        try
        {
            using var admin = await host.SignInAsync(TestUser.Admin);
            var settings = await HtmlPage.GetAsync(admin, "/admin/organisation-settings");

            using var response = await settings.SubmitAsync(admin, settings.FormWith("BannerEnabled"));

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var page = await HtmlPage.ParseAsync(settings.Path, response);
            Assert.Contains("Could not save organisation settings.", page.Query(".govuk-error-summary")?.TextContent);
        }
        finally
        {
            host.Api.Remove(RefusedSaveStubId);
        }
    }

    private static readonly Guid RefusedSaveStubId = Guid.Parse("aaaaaaaa-0000-4000-8000-0000000000c2");

    private static (string Category, JsonElement Settings) SentSetting(IRequestMessage request)
    {
        using var body = JsonDocument.Parse(request.Body!);
        var root = body.RootElement;
        var category = Property(root, "category").GetString()!;
        var encoded = root.EnumerateObject()
            .Single(p => p.Value.ValueKind == JsonValueKind.String && p.Name.Contains("json", StringComparison.OrdinalIgnoreCase))
            .Value.GetString()!;
        var json = Encoding.UTF8.GetString(Convert.FromBase64String(encoded));
        return (category, JsonDocument.Parse(json).RootElement.Clone());
    }

    private static JsonElement Property(JsonElement element, string name)
        => element.EnumerateObject().Single(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)).Value;
}
