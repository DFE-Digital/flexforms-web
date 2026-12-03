using GovUK.Dfe.FlexForms.Web.IntegrationTests.Hosting;

namespace GovUK.Dfe.FlexForms.Web.IntegrationTests.Pages.FormEngine;

/// <summary>
/// Where Save and continue goes when the next page depends on the answer: through the real form pages, on the
/// all-features template the end-to-end tests use. Playwright keeps one of these journeys as a browser check.
/// </summary>
public sealed class ConditionalNavigationJourneyTests(FlexFormsWebHost host) : IClassFixture<FlexFormsWebHost>
{
    private const string ConditionalNavigation = "conditional-navigation";
    private const string StandardFields = "standard-fields";
    private const string SampleItems = "sample-items";

    [Fact]
    public async Task YesToABranchQuestion_ShouldGoStraightToItsFollowUp_AndNoShouldReturnToTheSummary()
    {
        var journey = await OpenAsync("branch", ConditionalNavigation, "notes-question-page");

        await journey.ChooseAndContinueAsync("Yes");
        journey.ExpectPage("notes-page");
        await journey.FillAndContinueAsync("notes", "Some notes");
        journey.ExpectSummary();
        Assert.True(journey.Lists("notes"), "The notes are not on the summary.");

        await journey.ChangeAnswerAsync("addNotes");
        await journey.ChooseAndContinueAsync("No");
        journey.ExpectSummary();
        Assert.False(journey.Lists("notes"), "The notes the applicant no longer gives are still on the summary.");
    }

    [Fact]
    public async Task NoToTheLastQuestionInATask_ShouldReturnToThatTasksSummary_AndYesShouldAskForTheDetailsFirst()
    {
        var journey = await OpenAsync("closing", ConditionalNavigation, "closing-question-page");

        await journey.ChooseAndContinueAsync("No");
        journey.ExpectSummary();

        await journey.ChangeAnswerAsync("addClosingDetails");
        await journey.ChooseAndContinueAsync("Yes");
        journey.ExpectPage("closing-details-page");
        await journey.FillAndContinueAsync("closingDetails", "Closing details");
        journey.ExpectSummary();
    }

    // The governance rule tests the topics answer with "equals" and the education rule with "contains". Both
    // must match an option wherever it comes among those ticked.
    [Theory]
    [InlineData("Finance")]
    [InlineData("Governance", "governance-details-page")]
    [InlineData("Education", "education-details-page")]
    [InlineData("Finance,Governance", "governance-details-page")]
    [InlineData("Governance,Education", "governance-details-page", "education-details-page")]
    public async Task TickingTopics_ShouldShowTheFollowUpOfEachTopicThatHasOneInTurn_ThenTheNextQuestion(
        string topics, params string[] followUps)
    {
        var journey = await OpenAsync($"topics-{topics.Replace(',', '-')}", StandardFields, "topics-page");

        await journey.ChooseAndContinueAsync(topics.Split(','));
        foreach (var followUp in followUps)
        {
            journey.ExpectPage(followUp);
            await journey.FillAndContinueAsync(FieldOn(followUp), "Details");
        }

        journey.ExpectPage("region-page");
    }

    [Theory]
    [InlineData("New", "sample-item-description-page")]
    [InlineData("Existing", "sample-item-details-page")]
    public async Task ASampleItemsStatus_ShouldDecideItsNextPage(string status, string expectedPage)
    {
        var journey = await OpenAsync($"item-{status}", SampleItems);

        await journey.GoToLinkAsync("sample-items-flow-add-item");
        await journey.ChooseAndContinueAsync(status);

        journey.ExpectPage(expectedPage);
    }

    private static string FieldOn(string followUpPage) => followUpPage switch
    {
        "governance-details-page" => "governanceDetails",
        "education-details-page" => "educationDetails",
        _ => throw new ArgumentOutOfRangeException(nameof(followUpPage), followUpPage, null),
    };

    /// <summary>A new applicant's own application on the all-features template, open at a task or one of its pages.</summary>
    private async Task<FormJourney> OpenAsync(string journeyName, string taskId, string? pageId = null)
    {
        var applicant = TestUser.NewApplicant($"journey.{journeyName.ToLowerInvariant()}@alpha.example");
        var reference = AllFeaturesTemplate.StubApplication(host.Api, applicant);
        var client = await host.SignInAsync(applicant);
        return await FormJourney.OpenAsync(client, reference, taskId, pageId);
    }
}
