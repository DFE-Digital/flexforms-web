using GovUK.Dfe.FlexForms.PlaywrightTests.Api;
using GovUK.Dfe.FlexForms.PlaywrightTests.Api.Builders;
using GovUK.Dfe.FlexForms.PlaywrightTests.Infrastructure;
using GovUK.Dfe.FlexForms.PlaywrightTests.Pages.Tasks;

namespace GovUK.Dfe.FlexForms.PlaywrightTests.Tests;

[TestFixture(Description = "Conditional navigation")]
public sealed class ConditionalNavigationTests : PlaywrightTestBase
{
    // Admin, because the API rate-limits saved answers per user (15 per 30s) and exempts admins.
    [SetUp]
    public async Task LoginAsAdminAsync() => await LoginAsync("admin");

    [TestCase(TestName =
        "a question that returns to the summary lists its follow-up there and blocks completion until it is answered")]
    [CiRetry]
    public async Task ReturnToSummaryQuestionListsFollowUpAsync()
    {
        var task = new ConditionalNavigationTask(Page);
        await task.GoToAsync(await CreateApplicationAsync(), ConditionalNavigationTask.ContactPreferencesQuestionPage);

        await task.AnswerContactPreferencesQuestionAsync("Yes");
        await task.ExpectSummaryAsync();
        await task.ExpectListedAsync(ConditionalNavigationTask.ContactPreferences);

        await task.ChangeAnswerAsync(ConditionalNavigationTask.NotesQuestion);
        await task.AnswerNotesQuestionAsync("No");
        await task.ChangeAnswerAsync(ConditionalNavigationTask.ClosingQuestion);
        await task.AnswerClosingQuestionAsync("No");

        await task.TryMarkCompleteAsync();
        await task.ExpectCompletionBlockedByAsync("Enter your contact preferences");

        await task.ChangeAnswerAsync(ConditionalNavigationTask.ContactPreferencesQuestion);
        await task.AnswerContactPreferencesQuestionAsync("No");
        await task.ExpectNotListedAsync(ConditionalNavigationTask.ContactPreferences);
        await task.MarkCompleteAsync();
        await task.ExpectCompletedAsync();
    }

    private async Task<string> CreateApplicationAsync()
    {
        var application = await ApplicationApi.CreateApplicationAsync(
            AdminApiClient,
            ApplicationBuilder.CreateApplicationRequest(ApiConfig.TemplateId));

        return application.ApplicationReference;
    }
}