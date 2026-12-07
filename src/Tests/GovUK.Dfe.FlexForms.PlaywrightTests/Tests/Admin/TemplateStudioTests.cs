using System.Text.Json.Nodes;
using GovUK.Dfe.FlexForms.PlaywrightTests.Api;
using GovUK.Dfe.FlexForms.PlaywrightTests.Api.Builders;
using GovUK.Dfe.FlexForms.PlaywrightTests.Infrastructure;
using GovUK.Dfe.FlexForms.PlaywrightTests.Pages.Admin;
using GovUK.Dfe.FlexForms.PlaywrightTests.Support;
using static GovUK.Dfe.FlexForms.PlaywrightTests.Api.Builders.StudioTemplateBuilder;

namespace GovUK.Dfe.FlexForms.PlaywrightTests.Tests.Admin;

[TestFixture(Description = "Template Studio")]
public sealed class TemplateStudioTests : PlaywrightTestBase
{
    private string _templateId = null!;

    /// <summary>
    /// Templates can't be deleted, so the tests reuse one template, created the first time they run.
    /// Each test that needs it starts from the known version.
    /// </summary>
    [OneTimeSetUp]
    public async Task CreateStudioTemplateAsync()
    {
        var template = await Templates.FindTemplateByNameAsync(AdminApiClient, TestData.TemplateStudioTemplateName)
                       ?? await Templates.CreateTemplateAsync(AdminApiClient, TestData.TemplateStudioTemplateName);
        _templateId = template.TemplateId;
    }

    [SetUp]
    public async Task LoginAsAdminAsync() => await LoginAsync("admin");

    private async Task<string> ResetStudioTemplateAsync()
    {
        var template = await Templates.FindTemplateByNameAsync(AdminApiClient, TestData.TemplateStudioTemplateName);
        var version = NextVersion(template?.LatestVersionNumber);
        await Templates.CreateTemplateVersionAsync(AdminApiClient, _templateId, version,
            Schema(_templateId, TestData.TemplateStudioTemplateName));
        return version;
    }

    private async Task<TemplateStudio> OpenStudioAsync()
    {
        await ResetStudioTemplateAsync();
        var studio = new TemplateStudio(Page);
        await studio.OpenAsync(_templateId);
        await studio.ExpectOpenAsync(TestData.TemplateStudioTemplateName);
        return studio;
    }

    [TestCase(TestName = "Admin can add a question and save it as a new version")]
    [CiRetry]
    public async Task AdminCanAddQuestionAndSaveAsync()
    {
        var studio = await OpenStudioAsync();
        await studio.ExpandAsync(DetailsTask);
        await studio.SelectAsync("page", NotesPage);

        await studio.AddQuestionAsync("Short answer", "Reference number");
        await studio.ExpectUnsavedChangesAsync();
        var version = await studio.SaveNewVersionAsync();

        await studio.ExpectSavedAsync(version);
        var saved = JsonNode.Parse(await Templates.GetLatestSchemaJsonAsync(AdminApiClient, _templateId))!;
        Assert.That(saved.ToJsonString(), Does.Contain("\"fieldId\":\"referenceNumber\""));
    }

    [TestCase(TestName = "Saving stops when someone else saved a newer version, and can then save over it")]
    [CiRetry]
    public async Task SavingStopsWhenSomeoneElseSavedAsync()
    {
        var studio = await OpenStudioAsync();
        await studio.ExpandAsync(DetailsTask);
        await studio.SelectAsync("page", NotesPage);
        await studio.AddQuestionAsync("Short answer", "Reference number");

        var newerVersion = await ResetStudioTemplateAsync();
        await studio.SaveNewVersionAsync();
        await studio.ExpectNewerVersionErrorAsync(newerVersion);

        var version = await studio.SaveNewVersionAsync(NextVersion(newerVersion), saveOverNewerVersion: true);
        await studio.ExpectSavedAsync(version);
    }

    [TestCase(TestName = "The preview checks answers, keeps them and lets the applicant mark the section complete")]
    [CiRetry]
    public async Task PreviewChecksAndKeepsAnswersAsync()
    {
        var studio = await OpenStudioAsync();
        var preview = await studio.OpenPreviewAsync();
        await preview.ExpectOpenAsync();
        await preview.GoToTaskListAsync();
        await preview.OpenTaskAsync(DetailsTask);
        await preview.StartAsync();

        await preview.SaveAndContinueAsync();
        await preview.ExpectErrorAsync(HasTrustRequiredMessage);

        await preview.ChooseAsync("Yes");
        await preview.SaveAndContinueAsync();
        await preview.ExpectPageAsync(TrustNamePage);
        await preview.FillAsync(TrustNameQuestionId, "Oak Trust");
        await preview.SaveAndContinueAsync();
        await preview.ExpectPageAsync(NotesPage);
        await preview.SaveAndContinueAsync();

        await preview.ExpectAnswerAsync(TrustNamePage, "Oak Trust");
        await preview.MarkCompleteAsync();
        await preview.ExpectTaskStatusAsync(DetailsTask, "Completed");
    }

    [TestCase(TestName = "The preview adds and removes items in a repeatable list and checks the fewest items")]
    [CiRetry]
    public async Task PreviewAddsAndRemovesListItemsAsync()
    {
        var studio = await OpenStudioAsync();
        var preview = await studio.OpenPreviewAsync();
        await preview.ExpectOpenAsync();
        await preview.GoToTaskListAsync();
        await preview.OpenTaskAsync(ContactsTask);

        await preview.MarkCompleteAsync();
        await preview.ExpectCompletionBlockedByAsync($"Add at least 1 item(s) to {ContactsList}");

        await preview.AddItemAsync(AddContactButton);
        await preview.ExpectPageAsync(ContactPage);
        await preview.FillAsync(ContactNameQuestionId, "Ann");
        await preview.SaveAndContinueAsync();
        await preview.ExpectSuccessAsync("Ann has been added");
        await preview.ExpectItemAsync("Ann");

        await preview.RemoveItemAsync("Ann");
        await preview.ExpectSuccessAsync("Ann has been removed");
        await preview.ExpectNoItemAsync("Ann");
    }
}
