using System.Net;
using GovUK.Dfe.CoreLibs.Contracts.ExternalApplications.Enums;
using GovUK.Dfe.CoreLibs.Contracts.ExternalApplications.Models.Response;
using GovUK.Dfe.FlexForms.Web.IntegrationTests.Hosting;

namespace GovUK.Dfe.FlexForms.Web.IntegrationTests.Pages.Admin;

/// <summary>
/// The admin View applications page: a card for each application on the chosen form, and deleting one.
/// What a deleted application looks like to the admin and to the applicant is the API's answer; these tests
/// serve that answer and check how the Web host shows it.
/// </summary>
public sealed class ViewApplicationsPageTests(FlexFormsWebHost host) : IClassFixture<FlexFormsWebHost>
{
    private static readonly Guid ApplicationId = Guid.Parse("aaaaaaaa-0000-4000-8000-000000000401");
    private const string Reference = "APP-ADMIN-0001";
    private static readonly Guid ListStubId = Guid.Parse("aaaaaaaa-0000-4000-8000-0000000000c4");
    private static readonly string PagePath = $"/admin/applications?selectedTemplateId={IntegrationTestTenant.TemplateId}";

    [Fact]
    public async Task Cards_ShouldShowEachApplicationsDetails_WithOpenAndDelete()
    {
        StubList(ApplicationStatus.InProgress);
        using var admin = await host.SignInAsync(TestUser.Admin);

        var page = await HtmlPage.GetAsync(admin, PagePath);

        var card = Card(page);
        Assert.Equal(ApplicationId.ToString(), Value(card, "Application ID"));
        Assert.Equal("2 November 2026 09:30", Value(card, "Date created"));
        Assert.Contains(TestUser.Applicant.Email, Value(card, "Lead applicant"));
        var open = card.QuerySelectorAll("a").Single(a => a.TextContent.Trim().StartsWith("Open"));
        Assert.Equal($"/applications/{Reference}?templateId={IntegrationTestTenant.TemplateId}", open.GetAttribute("href"));
        Assert.NotNull(card.QuerySelector("button.admin-application-card__delete"));
        Assert.Null(card.QuerySelector(".govuk-tag--red"));
    }

    [Fact]
    public async Task Delete_ShouldAskTheApiToDeleteTheApplication_AndTheCardThenShowsItAsDeleted()
    {
        StubList(ApplicationStatus.InProgress);
        host.Api.Respond(
            StubFlexFormsApi.Request("DELETE", $"/v1/applications/{ApplicationId}", TestUser.Admin),
            IntegrationTestTenant.OpenedApplication(ApplicationId, Reference, ApplicationStatus.Deleted, TestUser.Applicant));
        using var admin = await host.SignInAsync(TestUser.Admin);
        var deletesBefore = host.Api.Received("DELETE", $"/v1/applications/{ApplicationId}").Count;

        var page = await HtmlPage.GetAsync(admin, PagePath);
        var deleteForm = (AngleSharp.Html.Dom.IHtmlFormElement)Card(page).QuerySelector("form.admin-application-card__delete-form")!;
        Assert.Equal("Are you sure you want to delete this application?", deleteForm.GetAttribute("data-confirm"));
        using var response = await page.SubmitAsync(admin, deleteForm, button: $"Delete {Reference}");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(1, host.Api.Received("DELETE", $"/v1/applications/{ApplicationId}").Count - deletesBefore);
        StubList(ApplicationStatus.Deleted);
        var after = await HtmlPage.FollowAsync(admin, response);
        var card = Card(after);
        Assert.Equal("Deleted", card.QuerySelector(".govuk-tag--red")?.TextContent.Trim());
        Assert.Null(card.QuerySelector("button.admin-application-card__delete"));
        Assert.DoesNotContain(card.QuerySelectorAll("a"), a => a.TextContent.Trim().StartsWith("Open"));
    }

    [Fact]
    public async Task AnApplicantOpeningAnApplicationTheApiRefuses_ShouldGetNotFound()
    {
        // The API refuses (403) an application that was deleted, or was never shared with the caller.
        TestApplications.StubRefused(host.Api, TestUser.Applicant, Reference);
        using var applicant = await host.SignInAsync(TestUser.Applicant);

        using var taskList = await applicant.GetAsync($"/applications/{Reference}");

        var notFound = await HtmlPage.FollowAsync(applicant, taskList);
        Assert.Equal("/Error/NotFound", notFound.Path);
        Assert.Equal("Page not found", notFound.Heading?.TextContent.Trim());

        // The error page must not cost the applicant their session.
        Assert.NotNull(await HtmlPage.GetAsync(applicant, "/applications/dashboard"));
    }

    private void StubList(ApplicationStatus status)
    {
        var application = IntegrationTestTenant.OpenedApplication(ApplicationId, Reference, status, TestUser.Applicant);
        host.Api.Respond(
            StubFlexFormsApi.Request("GET", $"/v1/applications/templates/{IntegrationTestTenant.TemplateId}", TestUser.Admin),
            new PagedResultOfApplicationDto
            {
                Items = [application],
                TotalCount = 1,
                PageNumber = 1,
                PageSize = 10,
                TotalPages = 1,
            },
            priority: 1,
            id: ListStubId);
    }

    private static AngleSharp.Dom.IElement Card(HtmlPage page)
        => page.QueryAll(".govuk-summary-card").Single(c => c.QuerySelector(".govuk-summary-card__title")?.TextContent.Trim() == Reference);

    private static string? Value(AngleSharp.Dom.IElement card, string key)
        => card.QuerySelectorAll(".govuk-summary-list__row")
            .Single(r => r.QuerySelector(".govuk-summary-list__key")?.TextContent.Trim() == key)
            .QuerySelector(".govuk-summary-list__value")?.TextContent.Trim();
}
