using GovUK.Dfe.CoreLibs.Contracts.ExternalApplications.Models.Response;
using GovUK.Dfe.FlexForms.Web.IntegrationTests.Hosting;

namespace GovUK.Dfe.FlexForms.Web.IntegrationTests.Pages.Admin;

/// <summary>
/// Template Studio lists every template in the tenant, but a template manager may only choose the ones they
/// were given. The PageModel tests prove the server refuses the others; this checks the list says so.
/// </summary>
public sealed class TemplateStudioPageTests : IClassFixture<FlexFormsWebHost>, IAsyncLifetime
{
    private const string OtherFormName = "Someone else's form";
    private static readonly Guid OtherFormId = Guid.Parse("aaaaaaaa-0000-4000-8000-000000000131");
    private static readonly TestUser TemplateManager =
        TestUser.NewTemplateManager("template.manager@alpha.example", IntegrationTestTenant.TemplateId);

    private readonly FlexFormsWebHost _host;

    public TemplateStudioPageTests(FlexFormsWebHost host)
    {
        _host = host;
        host.Api.Get(
            $"/v1/templates/{IntegrationTestTenant.TemplateId}/versions",
            new[] { new { versionNumber = "1.0.0", templateVersionId = IntegrationTestTenant.TemplateVersionId } });
        host.Api.Respond(
            StubFlexFormsApi.Request("GET", "/v1/templates"),
            new[]
            {
                new TemplateDto
                {
                    TemplateId = IntegrationTestTenant.TemplateId,
                    Name = IntegrationTestTenant.TemplateName,
                    CreatedOn = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                    LatestVersionNumber = "1.0.0",
                    IsLive = true,
                },
                new TemplateDto
                {
                    TemplateId = OtherFormId,
                    Name = OtherFormName,
                    CreatedOn = new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc),
                    LatestVersionNumber = "1.0.0",
                    IsLive = false,
                },
            },
            priority: 1);
    }

    public Task InitializeAsync() => _host.UseTenantSettingsAsync(new Dictionary<string, string?>
    {
        ["FeatureManagement:TemplateStudio"] = "true",
    });

    public Task DisposeAsync() => _host.UseTenantSettingsAsync();

    [Fact]
    public async Task TheTemplateList_ShouldOfferTheGivenForm_AndDisableTheOthers()
    {
        using var manager = await _host.SignInAsync(TemplateManager);
        var unmatchedBefore = _host.Api.UnmatchedRequests.Count;

        var page = await HtmlPage.GetAsync(manager, $"/admin/template-studio?templateId={IntegrationTestTenant.TemplateId}");

        var given = page.Query($"select#SelectedTemplateId option[value=\"{IntegrationTestTenant.TemplateId}\"]");
        var other = page.Query($"select#SelectedTemplateId option[value=\"{OtherFormId}\"]");
        Assert.NotNull(given);
        Assert.False(given.HasAttribute("disabled"));
        Assert.NotNull(other);
        Assert.True(other.HasAttribute("disabled"));
        Assert.Contains("You do not have access to this template", other.TextContent);
        Assert.Equal(unmatchedBefore, _host.Api.UnmatchedRequests.Count);
    }
}
