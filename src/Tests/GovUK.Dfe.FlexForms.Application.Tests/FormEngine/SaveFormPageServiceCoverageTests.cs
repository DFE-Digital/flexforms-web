using System.Text.Json;
using GovUK.Dfe.FlexForms.Application.FormEngine;
using GovUK.Dfe.FlexForms.Application.Interfaces;
using GovUK.Dfe.FlexForms.Application.Validation;
using GovUK.Dfe.FlexForms.Domain.FormEngine;
using GovUK.Dfe.FlexForms.Domain.Models;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Task = System.Threading.Tasks.Task;
using TaskModel = GovUK.Dfe.FlexForms.Domain.Models.Task;
using PageModel = GovUK.Dfe.FlexForms.Domain.Models.Page;

namespace GovUK.Dfe.FlexForms.Application.Tests.FormEngine;

public class SaveFormPageServiceCoverageTests
{
    private readonly ITemplateManagementService _templates = Substitute.For<ITemplateManagementService>();
    private readonly IFormValidationOrchestrator _validation = Substitute.For<IFormValidationOrchestrator>();
    private readonly IFormNavigationService _navigation = Substitute.For<IFormNavigationService>();
    private readonly IConditionalLogicOrchestrator _conditionalLogic = Substitute.For<IConditionalLogicOrchestrator>();
    private readonly IApplicationResponseService _responses = Substitute.For<IApplicationResponseService>();
    private readonly ICollectionFlowProgressStore _flowProgress = Substitute.For<ICollectionFlowProgressStore>();
    private readonly IFormSessionStore _session = Substitute.For<IFormSessionStore>();
    private readonly INavigationHistoryService _history = Substitute.For<INavigationHistoryService>();
    private readonly IFormStateManager _formState = Substitute.For<IFormStateManager>();
    private readonly IComplexFieldConfigurationService _complexFields = Substitute.For<IComplexFieldConfigurationService>();
    private readonly IDerivedCollectionFlowService _derivedFlows = Substitute.For<IDerivedCollectionFlowService>();
    private readonly IApplicationStateService _applicationState = Substitute.For<IApplicationStateService>();
    private readonly SaveFormPageService _service;

    public SaveFormPageServiceCoverageTests()
    {
        _validation.ValidatePage(default!, default!, default).ReturnsForAnyArgs(FormValidationResult.Success);
        _conditionalLogic.ApplyConditionalLogicAsync(default!, default!, default)
            .ReturnsForAnyArgs(new FormConditionalState());
        _conditionalLogic.GetNextPageAsync(default!, default!, default!, default)
            .ReturnsForAnyArgs((string?)null);
        _responses.GetAccumulatedFormData().Returns(new Dictionary<string, object>());
        _flowProgress.Load(Arg.Any<string>(), Arg.Any<string>()).Returns(new Dictionary<string, object>());
        _navigation.GetTaskSummaryUrl(Arg.Any<string>(), Arg.Any<string>())
            .Returns(call => $"/applications/{call.ArgAt<string>(1)}/{call.ArgAt<string>(0)}");
        _navigation.GetCollectionFlowSummaryUrl(Arg.Any<string>(), Arg.Any<string>())
            .Returns(call => $"/applications/{call.ArgAt<string>(1)}/{call.ArgAt<string>(0)}/summary");
        _navigation.GetSubFlowPageUrl(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>())
            .Returns(call => $"/applications/{call.ArgAt<string>(1)}/{call.ArgAt<string>(0)}/flow/{call.ArgAt<string>(2)}/{call.ArgAt<string>(3)}/{call.ArgAt<string>(4)}");
        _navigation.GetTaskListUrl(Arg.Any<string>())
            .Returns(call => $"/applications/{call.ArgAt<string>(0)}");
        _formState.ShouldShowCollectionFlowSummary(Arg.Any<TaskModel>()).Returns(false);
        _formState.ShouldShowDerivedCollectionFlowSummary(Arg.Any<TaskModel>()).Returns(false);
        _applicationState.CalculateTaskStatus(default!, default!, default!, default, default!)
            .ReturnsForAnyArgs(Domain.Models.TaskStatus.InProgress);

        _service = new SaveFormPageService(
            _templates,
            new PostedFormDataBinder(),
            Substitute.For<IFormFileFieldService>(),
            _validation,
            _responses,
            _flowProgress,
            _session,
            _history,
            _navigation,
            _formState,
            _conditionalLogic,
            _complexFields,
            _derivedFlows,
            _applicationState,
            NullLogger<SaveFormPageService>.Instance);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldRedirectToTaskSummary_WhenLastPageSaved()
    {
        var page = CreatePage("p1", returnToSummaryPage: false);
        var task = CreateStandardTask(page);
        Register(task, page);

        var state = EditablePageState("p1", task.TaskId);
        var result = await _service.ExecuteAsync(state, EmptyPostedFields(), null);

        Assert.Equal(FormEngineOutcomeKind.Redirect, result.Kind);
        Assert.Equal($"/applications/REF-1/{task.TaskId}", result.RedirectUrl);
        _history.Received().Clear($"REF-1:{task.TaskId}");
    }

    [Fact]
    public async Task ExecuteAsync_ShouldRedirectToTaskSummary_WhenReturnToSummaryPageIsTrue()
    {
        var first = CreatePage("p1", returnToSummaryPage: true);
        var second = CreatePage("p2", returnToSummaryPage: false);
        var task = CreateStandardTask(first, second);
        Register(task, first);

        var state = EditablePageState("p1", task.TaskId);
        var result = await _service.ExecuteAsync(state, EmptyPostedFields(), null);

        Assert.Equal(FormEngineOutcomeKind.Redirect, result.Kind);
        Assert.Equal($"/applications/REF-1/{task.TaskId}", result.RedirectUrl);
        _history.Received().Clear($"REF-1:{task.TaskId}");
    }

    [Fact]
    public async Task ExecuteAsync_ShouldRedirectToTaskSummary_WhenReturnToSummaryPageIsTrue_EvenIfConditionalLogicHasNextPage()
    {
        var summaryPage = CreatePage("reason-and-benefits-trust-developmental-needs", returnToSummaryPage: true);
        var nextPage = CreatePage("next-question-page", returnToSummaryPage: false);
        var task = CreateStandardTask(summaryPage, nextPage);
        Register(task, summaryPage);

        _conditionalLogic.GetNextPageAsync(default!, default!, default!, default)
            .ReturnsForAnyArgs("next-question-page");

        var state = EditablePageState("reason-and-benefits-trust-developmental-needs", task.TaskId, task);
        state.ConditionalState = new FormConditionalState();
        state.Template!.ConditionalLogic =
        [
            new ConditionalLogic
            {
                Enabled = true,
                ConditionGroup = new ConditionGroup
                {
                    LogicalOperator = "AND",
                    Conditions = [new Condition { TriggerField = "someField", Operator = "equals", Value = "yes" }]
                },
                AffectedElements = [new AffectedElement { ElementId = "next-question-page", ElementType = "page", Action = "show" }]
            }
        ];

        var result = await _service.ExecuteAsync(
            state,
            Posted("Data[reasonAndBenefitsTrustDevelopmentalNeeds]", "answer"),
            null);

        Assert.Equal(FormEngineOutcomeKind.Redirect, result.Kind);
        Assert.Equal($"/applications/REF-1/{task.TaskId}", result.RedirectUrl);
        _history.Received().Clear($"REF-1:{task.TaskId}");
    }

    [Fact]
    public async Task ExecuteAsync_ShouldPreferNavigationAfterSaveSummary_OverReturnToSummaryPageFalse()
    {
        var first = CreatePage("p1", returnToSummaryPage: false, navigationAfterSave: NavigationAfterSave.Summary);
        var second = CreatePage("p2", returnToSummaryPage: false);
        var task = CreateStandardTask(first, second);
        Register(task, first);

        var result = await _service.ExecuteAsync(EditablePageState("p1", task.TaskId), Posted("name", "Ada"), null);

        Assert.Equal(FormEngineOutcomeKind.Redirect, result.Kind);
        Assert.Equal($"/applications/REF-1/{task.TaskId}", result.RedirectUrl);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldPreferNavigationAfterSaveLinear_OverReturnToSummaryPageTrue()
    {
        var first = CreatePage("p1", returnToSummaryPage: true, navigationAfterSave: NavigationAfterSave.Linear);
        var second = CreatePage("p2", returnToSummaryPage: false);
        var task = CreateStandardTask(first, second);
        Register(task, first);

        var result = await _service.ExecuteAsync(EditablePageState("p1", task.TaskId), Posted("name", "Ada"), null);

        Assert.Equal(FormEngineOutcomeKind.Redirect, result.Kind);
        Assert.Equal($"/applications/REF-1/{task.TaskId}/p2", result.RedirectUrl);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldRedirectToRevealedPage_WhenNavigationAfterSaveIsBranchAndConditionMet()
    {
        var first = CreatePage(
            "p1",
            returnToSummaryPage: false,
            navigationAfterSave: NavigationAfterSave.Branch,
            fields:
            [
                new Field
                {
                    FieldId = "hasSen",
                    Type = "radios",
                    Label = new Label { Value = "SEN?" },
                    Order = 1
                }
            ]);
        var revealed = CreatePage("p2-sen", returnToSummaryPage: false);
        var alwaysVisible = CreatePage("p3", returnToSummaryPage: false);
        var task = CreateStandardTask(first, revealed, alwaysVisible);
        Register(task, first);

        _conditionalLogic.GetNextPageAsync(default!, default!, default!, default)
            .ReturnsForAnyArgs("p2-sen");

        var state = EditablePageState("p1", task.TaskId, task);
        state.Template!.ConditionalLogic =
        [
            new ConditionalLogic
            {
                Enabled = true,
                ConditionGroup = new ConditionGroup
                {
                    LogicalOperator = "AND",
                    Conditions = [new Condition { TriggerField = "hasSen", Operator = "equals", Value = "yes" }]
                },
                AffectedElements = [new AffectedElement { ElementId = "p2-sen", ElementType = "page", Action = "show" }]
            }
        ];

        var result = await _service.ExecuteAsync(state, Posted("Data[hasSen]", "yes"), null);

        Assert.Equal(FormEngineOutcomeKind.Redirect, result.Kind);
        Assert.Equal($"/applications/REF-1/{task.TaskId}/p2-sen", result.RedirectUrl);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldRedirectToSummary_WhenNavigationAfterSaveIsBranchAndNoPageRevealed()
    {
        var first = CreatePage(
            "p1",
            returnToSummaryPage: false,
            navigationAfterSave: NavigationAfterSave.Branch,
            fields:
            [
                new Field
                {
                    FieldId = "hasSen",
                    Type = "radios",
                    Label = new Label { Value = "SEN?" },
                    Order = 1
                }
            ]);
        var revealed = CreatePage("p2-sen", returnToSummaryPage: false);
        var alwaysVisible = CreatePage("p3", returnToSummaryPage: false);
        var task = CreateStandardTask(first, revealed, alwaysVisible);
        Register(task, first);

        // Linear GetNextPageAsync would walk to p3; branch must ignore that and go to summary.
        _conditionalLogic.GetNextPageAsync(default!, default!, default!, default)
            .ReturnsForAnyArgs("p3");

        var state = EditablePageState("p1", task.TaskId, task);
        state.Template!.ConditionalLogic =
        [
            new ConditionalLogic
            {
                Enabled = true,
                ConditionGroup = new ConditionGroup
                {
                    LogicalOperator = "AND",
                    Conditions = [new Condition { TriggerField = "hasSen", Operator = "equals", Value = "yes" }]
                },
                AffectedElements = [new AffectedElement { ElementId = "p2-sen", ElementType = "page", Action = "show" }]
            }
        ];

        var result = await _service.ExecuteAsync(state, Posted("Data[hasSen]", "no"), null);

        Assert.Equal(FormEngineOutcomeKind.Redirect, result.Kind);
        Assert.Equal($"/applications/REF-1/{task.TaskId}", result.RedirectUrl);
        _history.Received().Clear($"REF-1:{task.TaskId}");
    }

    [Fact]
    public async Task ExecuteAsync_ShouldRedirectToNextSubFlowPage_WhenCollectionFlowNotLast()
    {
        var fp1 = CreatePage("fp1", returnToSummaryPage: false);
        var fp2 = CreatePage("fp2", returnToSummaryPage: false);
        var task = CreateCollectionFlowTask("f1", "members", fp1, fp2);
        Register(task, fp1);

        var state = EditablePageState("flow/f1/i1/fp1", task.TaskId);
        var result = await _service.ExecuteAsync(state, Posted("name", "Ada"), null);

        Assert.Equal(FormEngineOutcomeKind.Redirect, result.Kind);
        Assert.Equal($"/applications/REF-1/{task.TaskId}/flow/f1/i1/fp2", result.RedirectUrl);
        _flowProgress.Received().Save("f1", "i1", Arg.Any<Dictionary<string, object>>());
    }

    [Fact]
    public async Task ExecuteAsync_ShouldRedirectToCollectionSummary_WhenCollectionFlowLastPageSaved()
    {
        var fp1 = CreatePage("fp1", returnToSummaryPage: false);
        var fp2 = CreatePage("fp2", returnToSummaryPage: false);
        var task = CreateCollectionFlowTask("f1", "members", fp1, fp2);
        Register(task, fp2);
        _responses.GetAccumulatedFormData().Returns(new Dictionary<string, object>
        {
            ["members"] = """[{"id":"i1","name":"Ada"}]"""
        });

        var state = EditablePageState("flow/f1/i1/fp2", task.TaskId);
        var result = await _service.ExecuteAsync(state, Posted("name", "Ada Lovelace"), null);

        Assert.Equal(FormEngineOutcomeKind.Redirect, result.Kind);
        Assert.Equal($"/applications/REF-1/{task.TaskId}/summary", result.RedirectUrl);
        Assert.Contains("updated", result.SuccessMessage!, StringComparison.OrdinalIgnoreCase);
        _flowProgress.Received().Clear("f1", "i1");
        _history.Received().Clear($"REF-1:{task.TaskId}:flow:f1:i1");
    }

    // ---------------------------------------------------------------------
    // Hidden-answer clean-up
    // ---------------------------------------------------------------------

    [Fact]
    public async Task ExecuteAsync_ShouldRemoveAnswersOnHiddenPages_WhenEditedCollectionItemChangesConditionalChoice()
    {
        var typePage = CreatePage("org-type", returnToSummaryPage: false, fields: [TextField("orgType")]);
        var schoolPage = CreatePage("school-name", returnToSummaryPage: false, fields: [TextField("schoolName")]);
        var trustPage = CreatePage("trust-name", returnToSummaryPage: false, fields: [TextField("trustName")]);
        var task = CreateCollectionFlowTask("orgs", "organisations", typePage, schoolPage, trustPage);
        Register(task, trustPage);
        GivenItems("""[{"id":"i1","orgType":"School","schoolName":"Oak Primary"}]""");
        _flowProgress.Load("orgs", "i1").Returns(new Dictionary<string, object>
        {
            ["orgType"] = "Trust",
            ["trustName"] = "Acme Trust"
        });
        var accumulated = CaptureAccumulated();

        var state = RuleState("flow/orgs/i1/trust-name", task,
            Rule("show", "page", "school-name", "orgType", "School"),
            Rule("show", "page", "trust-name", "orgType", "Trust"));

        await _service.ExecuteAsync(state, Posted("Data[trustName]", "Acme Trust"), null);

        var item = SingleItem(accumulated(), "organisations");
        Assert.Equal("Trust", item["orgType"].GetString());
        Assert.Equal("Acme Trust", item["trustName"].GetString());
        Assert.False(item.ContainsKey("schoolName"));
        _flowProgress.Received().RemoveFields("orgs", "i1", Arg.Is<IEnumerable<string>>(ids => ids.Contains("schoolName")));
    }

    [Fact]
    public async Task ExecuteAsync_ShouldRemoveHiddenFieldAnswers_WhenEditedCollectionItemHidesField()
    {
        var page = CreatePage("details", returnToSummaryPage: false, fields: [TextField("hasWebsite"), TextField("website")]);
        var task = CreateCollectionFlowTask("orgs", "organisations", page);
        Register(task, page);
        GivenItems("""[{"id":"i1","hasWebsite":"yes","website":"https://old.example"}]""");
        _flowProgress.Load("orgs", "i1").Returns(new Dictionary<string, object> { ["hasWebsite"] = "no" });
        var accumulated = CaptureAccumulated();

        var state = RuleState("flow/orgs/i1/details", task, Rule("show", "field", "website", "hasWebsite", "yes"));
        await _service.ExecuteAsync(state, Posted("Data[hasWebsite]", "no"), null);

        var item = SingleItem(accumulated(), "organisations");
        Assert.Equal("no", item["hasWebsite"].GetString());
        Assert.False(item.ContainsKey("website"));
    }

    [Fact]
    public async Task ExecuteAsync_ShouldRemoveDependentHiddenAnswers_UntilNoneRemain()
    {
        // Trust hides schoolKind; primaryDetail depends on schoolKind, so it must go too.
        var page = CreatePage("details", returnToSummaryPage: false, fields:
            [TextField("orgType"), TextField("schoolKind"), TextField("primaryDetail")]);
        var task = CreateCollectionFlowTask("orgs", "organisations", page);
        Register(task, page);
        GivenItems("""[{"id":"i1","orgType":"School","schoolKind":"Primary","primaryDetail":"Infant"}]""");
        _flowProgress.Load("orgs", "i1").Returns(new Dictionary<string, object> { ["orgType"] = "Trust" });
        var accumulated = CaptureAccumulated();

        var state = RuleState("flow/orgs/i1/details", task,
            Rule("show", "field", "schoolKind", "orgType", "School"),
            Rule("show", "field", "primaryDetail", "schoolKind", "Primary"));
        await _service.ExecuteAsync(state, Posted("Data[orgType]", "Trust"), null);

        var item = SingleItem(accumulated(), "organisations");
        Assert.False(item.ContainsKey("schoolKind"));
        Assert.False(item.ContainsKey("primaryDetail"));
    }

    [Theory]
    [InlineData("yes", false)]
    [InlineData("no", true)]
    public async Task ExecuteAsync_ShouldRemoveSkippedPageAnswers_OnlyWhenSkipRuleFires(string skipTrigger, bool kept)
    {
        var first = CreatePage("first", returnToSummaryPage: false, fields: [TextField("skipNext")]);
        var skippable = CreatePage("skippable", returnToSummaryPage: false, fields: [TextField("extra")]);
        var task = CreateCollectionFlowTask("orgs", "organisations", first, skippable);
        Register(task, skippable);
        GivenItems("""[{"id":"i1","skipNext":"no","extra":"keep me?"}]""");
        _flowProgress.Load("orgs", "i1").Returns(new Dictionary<string, object> { ["skipNext"] = skipTrigger });
        var accumulated = CaptureAccumulated();

        var state = RuleState("flow/orgs/i1/skippable", task, Rule("skip", "page", "skippable", "skipNext", "yes"));
        await _service.ExecuteAsync(state, EmptyPostedFields(), null);

        Assert.Equal(kept, SingleItem(accumulated(), "organisations").ContainsKey("extra"));
    }

    [Fact]
    public async Task ExecuteAsync_ShouldKeepHiddenUploadAnswers_SoStoredFilesAreNotOrphaned()
    {
        var page = CreatePage("details", returnToSummaryPage: false, fields:
        [
            TextField("hasEvidence"),
            new Field { FieldId = "evidence", Type = "upload", Label = new Label { Value = "Evidence" }, Order = 2 }
        ]);
        var task = CreateCollectionFlowTask("orgs", "organisations", page);
        Register(task, page);
        GivenItems("""[{"id":"i1","hasEvidence":"yes","evidence":"[{\"id\":\"f1\"}]"}]""");
        _flowProgress.Load("orgs", "i1").Returns(new Dictionary<string, object> { ["hasEvidence"] = "no" });
        var accumulated = CaptureAccumulated();

        var state = RuleState("flow/orgs/i1/details", task, Rule("show", "field", "evidence", "hasEvidence", "yes"));
        await _service.ExecuteAsync(state, Posted("Data[hasEvidence]", "no"), null);

        Assert.True(SingleItem(accumulated(), "organisations").ContainsKey("evidence"));
    }

    [Fact]
    public async Task ExecuteAsync_ShouldRemoveNothing_WhenARuleFailsToEvaluate()
    {
        var page = CreatePage("details", returnToSummaryPage: false, fields: [TextField("hasWebsite"), TextField("website")]);
        var task = CreateCollectionFlowTask("orgs", "organisations", page);
        Register(task, page);
        GivenItems("""[{"id":"i1","hasWebsite":"yes","website":"https://old.example"}]""");
        _flowProgress.Load("orgs", "i1").Returns(new Dictionary<string, object> { ["hasWebsite"] = "no" });
        var accumulated = CaptureAccumulated();
        var state = RuleState("flow/orgs/i1/details", task, Rule("show", "field", "website", "hasWebsite", "yes"));
        _conditionalLogic.ApplyConditionalLogicAsync(default!, default!, default).ReturnsForAnyArgs(new FormConditionalState
        {
            EvaluationResult = new ConditionalLogicResult { Errors = ["boom"] }
        });

        await _service.ExecuteAsync(state, Posted("Data[hasWebsite]", "no"), null);

        Assert.True(SingleItem(accumulated(), "organisations").ContainsKey("website"));
    }

    [Fact]
    public async Task ExecuteAsync_ShouldKeepCollectionItemAnswers_WhenTemplateHasNoConditionalLogic()
    {
        var page = CreatePage("details", returnToSummaryPage: false, fields: [TextField("name")]);
        var task = CreateCollectionFlowTask("orgs", "organisations", page);
        Register(task, page);
        GivenItems("""[{"id":"i1","name":"Old","legacy":"kept"}]""");
        var accumulated = CaptureAccumulated();

        var state = EditablePageState("flow/orgs/i1/details", task.TaskId, task);
        await _service.ExecuteAsync(state, Posted("Data[name]", "New"), null);

        Assert.Equal("kept", SingleItem(accumulated(), "organisations")["legacy"].GetString());
    }

    [Fact]
    public async Task ExecuteAsync_ShouldRemoveTopLevelAnswersHiddenByThisSave()
    {
        var typePage = CreatePage("engagement-type", returnToSummaryPage: false, fields: [TextField("engagementType")]);
        var prioritiesPage = CreatePage("priorities", returnToSummaryPage: false, fields: [TextField("priorities")]);
        var outcomePage = CreatePage("outcome", returnToSummaryPage: false, fields: [TextField("outcome"), TextField("sharePointLink")]);
        var prefilledPage = CreatePage("prefilled", returnToSummaryPage: false, fields: [TextField("importedRef")]);
        var task = CreateStandardTask(typePage, prioritiesPage, outcomePage, prefilledPage);
        Register(task, typePage);
        _responses.GetAccumulatedFormData().Returns(_ => new Dictionary<string, object>
        {
            ["engagementType"] = "Strategic",
            ["priorities"] = "Attendance",
            ["outcome"] = "Agreed",
            ["sharePointLink"] = "https://example.test/doc",
            // Already hidden before this save (never revealed): left alone.
            ["importedRef"] = "R-1"
        });
        IEnumerable<string>? removed = null;
        _responses.When(x => x.RemoveFormData(Arg.Any<IEnumerable<string>>()))
            .Do(call => removed = call.Arg<IEnumerable<string>>().ToList());

        var state = RuleState("engagement-type", task,
            Rule("show", "page", "priorities", "engagementType", "Strategic"),
            Rule("show", "page", "outcome", "engagementType", "Strategic"),
            Rule("show", "page", "prefilled", "engagementType", "Imported"));
        await _service.ExecuteAsync(state, Posted("Data[engagementType]", "Other"), null);

        Assert.NotNull(removed);
        Assert.Equal(new[] { "outcome", "priorities", "sharePointLink" }, removed!.OrderBy(id => id, StringComparer.Ordinal));
        Assert.DoesNotContain("importedRef", removed!);
        await _responses.Received().SaveApplicationResponseAsync(
            Arg.Any<Guid>(),
            Arg.Is<Dictionary<string, object>>(d => !d.ContainsKey("priorities")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_ShouldNotRemoveTopLevelAnswers_WhenNothingNewIsHidden()
    {
        var typePage = CreatePage("engagement-type", returnToSummaryPage: false, fields: [TextField("engagementType")]);
        var prioritiesPage = CreatePage("priorities", returnToSummaryPage: false, fields: [TextField("priorities")]);
        var task = CreateStandardTask(typePage, prioritiesPage);
        Register(task, typePage);
        _responses.GetAccumulatedFormData().Returns(_ => new Dictionary<string, object>
        {
            ["engagementType"] = "Strategic",
            ["priorities"] = "Attendance"
        });

        var state = RuleState("engagement-type", task, Rule("show", "page", "priorities", "engagementType", "Strategic"));
        await _service.ExecuteAsync(state, Posted("Data[engagementType]", "Strategic"), null);

        _responses.DidNotReceive().RemoveFormData(Arg.Any<IEnumerable<string>>());
    }

    private void GivenItems(string json) =>
        _responses.GetAccumulatedFormData().Returns(_ => new Dictionary<string, object> { ["organisations"] = json });

    private Func<Dictionary<string, object>> CaptureAccumulated()
    {
        Dictionary<string, object>? accumulated = null;
        _responses.When(x => x.AccumulateFormData(Arg.Any<Dictionary<string, object>>()))
            .Do(call => accumulated = call.Arg<Dictionary<string, object>>());
        return () => accumulated ?? throw new InvalidOperationException("Nothing was accumulated");
    }

    private static Dictionary<string, JsonElement> SingleItem(Dictionary<string, object> accumulated, string fieldId) =>
        Assert.Single(JsonSerializer.Deserialize<List<Dictionary<string, JsonElement>>>(accumulated[fieldId].ToString()!)!);

    /// <summary>Editable state whose template has <paramref name="rules"/>, evaluated as simple equals checks.</summary>
    private FormEngineWorkState RuleState(string pageId, TaskModel task, params ConditionalLogic[] rules)
    {
        var state = EditablePageState(pageId, task.TaskId, task);
        state.ConditionalState = new FormConditionalState();
        state.Template!.ConditionalLogic = [.. rules];
        _conditionalLogic.ApplyConditionalLogicAsync(default!, default!, default).ReturnsForAnyArgs(call =>
        {
            // Null when NSubstitute replays this stub while a test re-stubs the call.
            var template = call.ArgAt<FormTemplate?>(0);
            var data = call.ArgAt<Dictionary<string, object>?>(1) ?? [];
            var result = new ConditionalLogicResult();
            foreach (var rule in template?.ConditionalLogic ?? [])
            {
                var met = rule.Enabled && rule.ConditionGroup.Conditions.All(c =>
                    data.TryGetValue(c.TriggerField, out var value)
                    && string.Equals(value?.ToString(), c.Value?.ToString(), StringComparison.OrdinalIgnoreCase));
                if (!met)
                    continue;
                foreach (var element in rule.AffectedElements)
                    result.Actions.Add(new ConditionalLogicAction { Element = element, RuleId = rule.Id, Priority = rule.Priority });
            }

            return new FormConditionalState { EvaluationResult = result };
        });
        return state;
    }

    private static ConditionalLogic Rule(string action, string elementType, string elementId, string triggerField, string value) =>
        new()
        {
            Id = $"{action}-{elementId}",
            Enabled = true,
            ConditionGroup = new ConditionGroup
            {
                LogicalOperator = "AND",
                Conditions = [new Condition { TriggerField = triggerField, Operator = "equals", Value = value }]
            },
            AffectedElements = [new AffectedElement { ElementId = elementId, ElementType = elementType, Action = action }]
        };

    private static Field TextField(string fieldId) =>
        new() { FieldId = fieldId, Type = "text", Label = new Label { Value = fieldId }, Order = 1 };

    [Fact]
    public async Task ExecuteAsync_ShouldRedirectWithPersistErrors_WhenCollectionFlowValidationFails()
    {
        var fp1 = CreatePage("fp1", returnToSummaryPage: false);
        var task = CreateCollectionFlowTask("f1", "members", fp1);
        Register(task, fp1);
        _validation.ValidatePage(default!, default!, default)
            .ReturnsForAnyArgs(new FormValidationResult([new FormValidationError("name", "Enter a name")]));

        var state = EditablePageState("flow/f1/i1/fp1", task.TaskId);
        var result = await _service.ExecuteAsync(state, EmptyPostedFields(), null);

        Assert.Equal(FormEngineOutcomeKind.Redirect, result.Kind);
        Assert.Equal($"/applications/REF-1/{task.TaskId}/flow/f1/i1/fp1", result.RedirectUrl);
        Assert.True(result.PersistErrors);
        Assert.Contains(result.Errors, e => e.Message == "Enter a name");
        _flowProgress.Received().Save("f1", "i1", Arg.Any<Dictionary<string, object>>());
    }

    [Fact]
    public async Task ExecuteAsync_ShouldMergeAutocompleteMultiSelect_WhenNewValuePosted()
    {
        const string fieldId = "tags";
        var page = CreatePage("p1", returnToSummaryPage: false, fields:
        [
            new Field
            {
                FieldId = fieldId,
                Type = "complexField",
                Label = new Label { Value = "Tags" },
                Order = 1,
                ComplexField = new ComplexField { Id = "cf-tags" }
            }
        ]);
        var task = CreateStandardTask(page);
        Register(task, page);

        _complexFields.GetConfiguration("cf-tags").Returns(new ComplexFieldConfiguration
        {
            Id = "cf-tags",
            FieldType = "autocomplete",
            AllowMultiple = true
        });
        _responses.GetAccumulatedFormData().Returns(new Dictionary<string, object>
        {
            [fieldId] = """["Alpha"]"""
        });

        var state = EditablePageState("p1", task.TaskId);
        state.Data[fieldId] = """{"label":"Beta","value":"beta"}""";

        Dictionary<string, object>? accumulated = null;
        _responses.When(x => x.AccumulateFormData(Arg.Any<Dictionary<string, object>>()))
            .Do(call => accumulated = call.Arg<Dictionary<string, object>>());

        await _service.ExecuteAsync(state, Posted(fieldId, """{"label":"Beta","value":"beta"}"""), null);

        Assert.NotNull(accumulated);
        var merged = JsonSerializer.Deserialize<List<JsonElement>>(accumulated![fieldId].ToString()!)!;
        Assert.Equal(2, merged.Count);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldRedirectToCollectionFlowSummary_WhenTaskSummaryPostOnMultiCollectionTask()
    {
        var task = CreateCollectionFlowTask("f1", "members", CreatePage("fp1", returnToSummaryPage: false));
        Register(task);
        _formState.ShouldShowCollectionFlowSummary(task).Returns(true);

        var state = EditablePageState("", task.TaskId);
        state.CurrentPageId = string.Empty;
        var result = await _service.ExecuteAsync(state, EmptyPostedFields(), null);

        Assert.Equal(FormEngineOutcomeKind.Redirect, result.Kind);
        Assert.Equal($"/applications/REF-1/{task.TaskId}/summary", result.RedirectUrl);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldRedirectToPage_WhenDerivedSummaryCompletedFromPage()
    {
        var page = CreatePage("p1", returnToSummaryPage: false);
        var task = CreateDerivedFlowTask("df1", "sources", page);
        Register(task, page);
        _formState.ShouldShowDerivedCollectionFlowSummary(task).Returns(true);

        var state = EditablePageState("p1", task.TaskId);
        var result = await _service.ExecuteAsync(state, EmptyPostedFields(), "true");

        Assert.Equal(FormEngineOutcomeKind.RedirectToPage, result.Kind);
        Assert.Equal("/FormEngine/RenderForm", result.PageName);
        await _applicationState.Received().SaveTaskStatusAsync(
            state.ApplicationId!.Value,
            task.TaskId,
            Domain.Models.TaskStatus.Completed);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldStayWithErrors_WhenDerivedSummaryCompleteButItemsUnsigned()
    {
        var task = CreateDerivedFlowTask("df1", "sources");
        Register(task);
        _formState.ShouldShowDerivedCollectionFlowSummary(task).Returns(true);
        _derivedFlows.GenerateItemsFromSourceField("sources", Arg.Any<Dictionary<string, object>>(), Arg.Any<DerivedCollectionFlowConfiguration>())
            .Returns([new DerivedCollectionItem { Id = "item1", DisplayName = "Item 1" }]);
        _derivedFlows.GetItemStatuses("declarations", Arg.Any<Dictionary<string, object>>())
            .Returns(new Dictionary<string, string>());

        var state = EditablePageState("", task.TaskId);
        state.CurrentPageId = string.Empty;
        var result = await _service.ExecuteAsync(state, EmptyPostedFields(), "true");

        Assert.Equal(FormEngineOutcomeKind.StayOnPage, result.Kind);
        Assert.Equal(FormState.DerivedCollectionFlowSummary, result.FormState);
        Assert.Contains(result.Errors, e => e.Message.Contains("sign the declaration", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task ExecuteAsync_ShouldRedirectToTaskList_WhenDerivedSummarySavedWithoutCompletion()
    {
        var task = CreateDerivedFlowTask("df1", "sources");
        Register(task);
        _formState.ShouldShowDerivedCollectionFlowSummary(task).Returns(true);
        _applicationState.CalculateTaskStatus(default!, default!, default!, default, default!)
            .ReturnsForAnyArgs(Domain.Models.TaskStatus.NotStarted);

        var state = EditablePageState("", task.TaskId);
        state.CurrentPageId = string.Empty;
        var result = await _service.ExecuteAsync(state, EmptyPostedFields(), null);

        Assert.Equal(FormEngineOutcomeKind.Redirect, result.Kind);
        Assert.Equal("/applications/REF-1", result.RedirectUrl);
        await _applicationState.Received().SaveTaskStatusAsync(
            state.ApplicationId!.Value,
            task.TaskId,
            Domain.Models.TaskStatus.NotStarted);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldStayWithErrors_WhenStandardPageValidationFails()
    {
        var page = CreatePage("p1", returnToSummaryPage: false);
        var task = CreateStandardTask(page);
        Register(task, page);
        _validation.ValidatePage(default!, default!, default)
            .ReturnsForAnyArgs(new FormValidationResult([new FormValidationError("name", "Enter a name")]));

        var result = await _service.ExecuteAsync(EditablePageState("p1", task.TaskId), EmptyPostedFields(), null);

        Assert.Equal(FormEngineOutcomeKind.StayOnPage, result.Kind);
        Assert.True(result.PersistErrors);
        Assert.Contains(result.Errors, e => e.Message == "Enter a name");
    }

    [Fact]
    public async Task ExecuteAsync_ShouldRedirectToApplications_WhenTaskCannotBeResolved()
    {
        _templates.FindPage(Arg.Any<FormTemplate>(), Arg.Any<string>())
            .Returns(((TaskGroup?)null, (TaskModel?)null, (PageModel?)null));

        var result = await _service.ExecuteAsync(EditablePageState("missing", "unknown"), EmptyPostedFields(), null);

        Assert.Equal(FormEngineOutcomeKind.Redirect, result.Kind);
        Assert.Equal("/applications/REF-1", result.RedirectUrl);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldRedirectToNextStandardPage_WhenSequentialPageExists()
    {
        var first = CreatePage("p1", returnToSummaryPage: false);
        var second = CreatePage("p2", returnToSummaryPage: false);
        var task = CreateStandardTask(first, second);
        Register(task, first);

        var result = await _service.ExecuteAsync(EditablePageState("p1", task.TaskId), Posted("name", "Ada"), null);

        Assert.Equal(FormEngineOutcomeKind.Redirect, result.Kind);
        Assert.Equal($"/applications/REF-1/{task.TaskId}/p2", result.RedirectUrl);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldRedirectToConditionalNextPage_WhenOrchestratorReturnsPage()
    {
        var first = CreatePage("p1", returnToSummaryPage: false);
        var task = CreateStandardTask(first, CreatePage("p2", returnToSummaryPage: false));
        Register(task, first);
        _conditionalLogic.GetNextPageAsync(default!, default!, default!, default)
            .ReturnsForAnyArgs("p2");

        var result = await _service.ExecuteAsync(EditablePageState("p1", task.TaskId), Posted("name", "Ada"), null);

        Assert.Equal(FormEngineOutcomeKind.Redirect, result.Kind);
        Assert.Equal($"/applications/REF-1/{task.TaskId}/p2", result.RedirectUrl);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldRedirectToTaskSummary_WhenLastVisiblePageEvenIfOrchestratorReturnsOutsideTask()
    {
        var first = CreatePage("p1", returnToSummaryPage: false);
        var hidden = CreatePage("p2-hidden", returnToSummaryPage: false);
        var task = CreateStandardTask(first, hidden);
        Register(task, first);

        // Simulate old cross-task leak: orchestrator returns a page from another task.
        _conditionalLogic.GetNextPageAsync(default!, default!, default!, default)
            .ReturnsForAnyArgs("reason-and-benefits-trust-strategic-needs");

        var state = EditablePageState("p1", task.TaskId, task);
        state.Template!.ConditionalLogic =
        [
            new ConditionalLogic
            {
                Enabled = true,
                ConditionGroup = new ConditionGroup
                {
                    LogicalOperator = "AND",
                    Conditions = [new Condition { TriggerField = "otherRisks", Operator = "equals", Value = "yes" }]
                },
                AffectedElements = [new AffectedElement { ElementId = "p2-hidden", ElementType = "page", Action = "show" }]
            }
        ];

        var result = await _service.ExecuteAsync(state, Posted("Data[otherRisks]", "no"), null);

        Assert.Equal(FormEngineOutcomeKind.Redirect, result.Kind);
        Assert.Equal($"/applications/REF-1/{task.TaskId}", result.RedirectUrl);
        _history.Received().Clear($"REF-1:{task.TaskId}");
    }

    [Fact]
    public async Task ExecuteAsync_ShouldPassAccumulatedTriggerData_WhenChoosingNextConditionalPage()
    {
        var containsPage = CreatePage(
            "contains-sen-test-page",
            returnToSummaryPage: false,
            fields: [new Field { FieldId = "containsSenTest", Type = "text", Label = new Label { Value = "Contains" }, Order = 1 }]);
        var equalsPage = CreatePage(
            "equals-sen-test-page",
            returnToSummaryPage: false,
            fields: [new Field { FieldId = "equalsSenTest", Type = "text", Label = new Label { Value = "Equals" }, Order = 1 }]);
        var task = CreateStandardTask(containsPage, equalsPage);
        Register(task, containsPage);

        _responses.GetAccumulatedFormData().Returns(new Dictionary<string, object>
        {
            ["significantChangeType"] = new[] { "sen", "senUnit" }
        });

        Dictionary<string, object>? capturedData = null;
        _conditionalLogic.GetNextPageAsync(
                Arg.Any<FormTemplate>(),
                Arg.Do<Dictionary<string, object>>(d => capturedData = new Dictionary<string, object>(d)),
                Arg.Any<string>(),
                Arg.Any<ConditionalLogicContext?>())
            .Returns("equals-sen-test-page");

        var state = EditablePageState("contains-sen-test-page", task.TaskId, task);
        state.ConditionalState = new FormConditionalState();
        state.Template!.ConditionalLogic =
        [
            new ConditionalLogic
            {
                Enabled = true,
                ConditionGroup = new ConditionGroup
                {
                    LogicalOperator = "AND",
                    Conditions = [new Condition { TriggerField = "significantChangeType", Operator = "equals", Value = "sen" }]
                },
                AffectedElements = [new AffectedElement { ElementId = "equals-sen-test-page", ElementType = "page", Action = "show" }]
            }
        ];

        var result = await _service.ExecuteAsync(
            state,
            Posted("Data[containsSenTest]", "answer"),
            null);

        Assert.Equal(FormEngineOutcomeKind.Redirect, result.Kind);
        Assert.Equal($"/applications/REF-1/{task.TaskId}/equals-sen-test-page", result.RedirectUrl);
        Assert.NotNull(capturedData);
        Assert.True(capturedData!.ContainsKey("significantChangeType"));
        Assert.Equal("answer", capturedData["containsSenTest"]);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldRedirectToTaskSummary_WhenConditionalLogicSkipsRemainingPages()
    {
        var first = CreatePage("p1", returnToSummaryPage: false);
        var hiddenPage = CreatePage("gender-composition-flow-about-page", returnToSummaryPage: false);
        var task = CreateStandardTask(first, hiddenPage);
        Register(task, first);
        _conditionalLogic.GetNextPageAsync(default!, default!, default!, default)
            .ReturnsForAnyArgs((string?)null);

        var state = EditablePageState("p1", task.TaskId, task);
        state.Template!.ConditionalLogic =
        [
            new ConditionalLogic
            {
                Enabled = true,
                ConditionGroup = new ConditionGroup
                {
                    LogicalOperator = "AND",
                    Conditions =
                    [
                        new Condition
                        {
                            TriggerField = "significantChangeType",
                            Operator = "contains",
                            Value = "changeGenderComposition"
                        }
                    ]
                },
                AffectedElements =
                [
                    new AffectedElement
                    {
                        ElementId = "gender-composition-flow-about-page",
                        ElementType = "page",
                        Action = "show"
                    }
                ]
            }
        ];
        state.Data["significantChangeType"] = new[] { "changeSatelliteSite", "changeAgeRange" };

        var result = await _service.ExecuteAsync(
            state,
            Posted("Data[significantChangeType]", "changeSatelliteSite"),
            null);

        Assert.Equal(FormEngineOutcomeKind.Redirect, result.Kind);
        Assert.Equal($"/applications/REF-1/{task.TaskId}", result.RedirectUrl);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldSkipHiddenCollectionFlowPages()
    {
        var fp1 = CreatePage("fp1", returnToSummaryPage: false);
        var fp2 = CreatePage("fp2", returnToSummaryPage: false);
        var fp3 = CreatePage("fp3", returnToSummaryPage: false);
        var task = CreateCollectionFlowTask("f1", "members", fp1, fp2, fp3);
        Register(task, fp1);
        _conditionalLogic.ApplyConditionalLogicAsync(default!, default!, default)
            .ReturnsForAnyArgs(new FormConditionalState { PageVisibility = { ["fp2"] = false } });

        var result = await _service.ExecuteAsync(
            EditablePageState("flow/f1/i1/fp1", task.TaskId),
            Posted("name", "Ada"),
            null);

        Assert.Equal(FormEngineOutcomeKind.Redirect, result.Kind);
        Assert.Equal($"/applications/REF-1/{task.TaskId}/flow/f1/i1/fp3", result.RedirectUrl);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldFinishTheCollectionItem_WhenEveryRemainingFlowPageIsHiddenOrSkipped()
    {
        var fp1 = CreatePage("fp1", returnToSummaryPage: false, fields:
        [
            new Field { FieldId = "name", Type = "text", Label = new Label { Value = "Name" }, Order = 1 }
        ]);
        var fp2 = CreatePage("fp2", returnToSummaryPage: false);
        var fp3 = CreatePage("fp3", returnToSummaryPage: false);
        var task = CreateCollectionFlowTask("f1", "members", fp1, fp2, fp3);
        Register(task, fp1);
        _conditionalLogic.ApplyConditionalLogicAsync(default!, default!, default)
            .ReturnsForAnyArgs(new FormConditionalState { PageVisibility = { ["fp2"] = false }, SkippedPages = { "fp3" } });
        _flowProgress.Load("f1", "i1").Returns(new Dictionary<string, object> { ["name"] = "Ada" });

        Dictionary<string, object>? accumulated = null;
        _responses.When(x => x.AccumulateFormData(Arg.Any<Dictionary<string, object>>()))
            .Do(call => accumulated = call.Arg<Dictionary<string, object>>());

        var result = await _service.ExecuteAsync(
            EditablePageState("flow/f1/i1/fp1", task.TaskId),
            Posted("Data[name]", "Ada"),
            null);

        Assert.Equal(FormEngineOutcomeKind.Redirect, result.Kind);
        Assert.Equal($"/applications/REF-1/{task.TaskId}/summary", result.RedirectUrl);
        Assert.NotNull(accumulated);
        Assert.Contains("i1", accumulated!["members"].ToString()!);
        Assert.Contains("Ada", accumulated["members"].ToString()!);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldCreateNewCollectionItem_WhenInstanceIsNotInSession()
    {
        var fp1 = CreatePage("fp1", returnToSummaryPage: false, fields:
        [
            new Field { FieldId = "name", Type = "text", Label = new Label { Value = "Name" }, Order = 1 }
        ]);
        var task = CreateCollectionFlowTask("f1", "members", fp1);
        Register(task, fp1);

        _flowProgress.Load("f1", "new-item").Returns(new Dictionary<string, object> { ["name"] = "Ada" });

        Dictionary<string, object>? accumulated = null;
        _responses.When(x => x.AccumulateFormData(Arg.Any<Dictionary<string, object>>()))
            .Do(call => accumulated = call.Arg<Dictionary<string, object>>());

        var result = await _service.ExecuteAsync(
            EditablePageState("flow/f1/new-item/fp1", task.TaskId),
            Posted("Data[name]", "Ada"),
            null);

        Assert.Equal(FormEngineOutcomeKind.Redirect, result.Kind);
        Assert.Equal($"/applications/REF-1/{task.TaskId}/summary", result.RedirectUrl);
        Assert.NotNull(accumulated);
        Assert.Contains("new-item", accumulated!["members"].ToString()!);
        Assert.Contains("Ada", accumulated["members"].ToString()!);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldKeepExistingUploadJson_WhenPlaceholderPostedOnCollectionItem()
    {
        var fp1 = CreatePage("fp1", returnToSummaryPage: false, fields:
        [
            new Field { FieldId = "file", Type = "upload", Label = new Label { Value = "File" }, Order = 1 }
        ]);
        var task = CreateCollectionFlowTask("f1", "members", fp1);
        Register(task, fp1);
        _responses.GetAccumulatedFormData().Returns(new Dictionary<string, object>
        {
            ["members"] = """[{"id":"i1","file":"[{\"id\":\"file-1\"}]"}]"""
        });
        _flowProgress.Load("f1", "i1").Returns(new Dictionary<string, object>
        {
            ["file"] = FormEngineConstants.UploadFieldSessionPlaceholder
        });

        Dictionary<string, object>? accumulated = null;
        _responses.When(x => x.AccumulateFormData(Arg.Any<Dictionary<string, object>>()))
            .Do(call => accumulated = call.Arg<Dictionary<string, object>>());

        var state = EditablePageState("flow/f1/i1/fp1", task.TaskId);
        state.Data["file"] = FormEngineConstants.UploadFieldSessionPlaceholder;
        var result = await _service.ExecuteAsync(state, Posted("file", FormEngineConstants.UploadFieldSessionPlaceholder), null);

        Assert.Equal(FormEngineOutcomeKind.Redirect, result.Kind);
        Assert.NotNull(accumulated);
        Assert.Contains("file-1", accumulated!["members"].ToString()!);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldSaveDerivedFlowDeclaration_WhenPageIsValid()
    {
        var page = CreatePage("p1", returnToSummaryPage: false);
        var task = CreateDerivedFlowTask("df1", "sources", page);
        Register(task, page);
        _derivedFlows.When(x => x.SaveItemDeclaration(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<Dictionary<string, object>>(),
                Arg.Any<string>(),
                Arg.Any<Dictionary<string, object>>()))
            .Do(call =>
            {
                var formData = call.ArgAt<Dictionary<string, object>>(4);
                formData["declarations_status_item1"] = "Signed";
                formData["declarations_data_item1"] = "{}";
            });
        _derivedFlows.GenerateItemsFromSourceField("sources", Arg.Any<Dictionary<string, object>>(), Arg.Any<DerivedCollectionFlowConfiguration>())
            .Returns([new DerivedCollectionItem { Id = "item1", DisplayName = "Trust A" }]);

        var result = await _service.ExecuteAsync(
            EditablePageState("df1/derived/item1/p1", task.TaskId, task),
            Posted("Data[chair]", "Jane"),
            null);

        Assert.Equal(FormEngineOutcomeKind.Redirect, result.Kind);
        Assert.Equal($"/applications/REF-1/{task.TaskId}", result.RedirectUrl);
        Assert.Contains("Trust A", result.SuccessMessage!);
        _derivedFlows.Received().SaveItemDeclaration(
            "declarations",
            "item1",
            Arg.Any<Dictionary<string, object>>(),
            "Signed",
            Arg.Any<Dictionary<string, object>>());
    }

    [Fact]
    public async Task ExecuteAsync_ShouldPersistDerivedFlowErrors_WhenDeclarationPageIsInvalid()
    {
        var page = CreatePage("p1", returnToSummaryPage: false);
        var task = CreateDerivedFlowTask("df1", "sources", page);
        Register(task, page);
        _validation.ValidatePage(default!, default!, default)
            .ReturnsForAnyArgs(new FormValidationResult([new FormValidationError("chair", "Sign the declaration")]));

        var result = await _service.ExecuteAsync(
            EditablePageState("df1/derived/item1/p1", task.TaskId, task),
            EmptyPostedFields(),
            null);

        Assert.Equal(FormEngineOutcomeKind.Redirect, result.Kind);
        Assert.Equal($"/applications/REF-1/{task.TaskId}/df1/derived/item1/p1", result.RedirectUrl);
        Assert.True(result.PersistErrors);
        Assert.Contains(result.Errors, e => e.Message == "Sign the declaration");
        _derivedFlows.DidNotReceive().SaveItemDeclaration(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<Dictionary<string, object>>(),
            Arg.Any<string>(),
            Arg.Any<Dictionary<string, object>>());
    }

    [Fact]
    public async Task ExecuteAsync_ShouldStay_WhenDerivedSummaryHasNoItemsAndCompletionRequested()
    {
        var task = CreateDerivedFlowTask("df1", "sources");
        task.Summary!.DerivedFlows![0].NoItemsErrorMessage = "Add an organisation first";
        Register(task);
        _formState.ShouldShowDerivedCollectionFlowSummary(task).Returns(true);
        _derivedFlows.GenerateItemsFromSourceField("sources", Arg.Any<Dictionary<string, object>>(), Arg.Any<DerivedCollectionFlowConfiguration>())
            .Returns([]);

        var state = EditablePageState("", task.TaskId);
        state.CurrentPageId = string.Empty;
        var result = await _service.ExecuteAsync(state, EmptyPostedFields(), "true");

        Assert.Equal(FormEngineOutcomeKind.StayOnPage, result.Kind);
        Assert.Contains(result.Errors, e => e.Message == "Add an organisation first");
    }

    [Fact]
    public async Task ExecuteAsync_ShouldCompleteDerivedSummary_WhenAllItemsAreSigned()
    {
        var task = CreateDerivedFlowTask("df1", "sources");
        Register(task);
        _formState.ShouldShowDerivedCollectionFlowSummary(task).Returns(true);
        _derivedFlows.GenerateItemsFromSourceField("sources", Arg.Any<Dictionary<string, object>>(), Arg.Any<DerivedCollectionFlowConfiguration>())
            .Returns([new DerivedCollectionItem { Id = "item1", DisplayName = "Trust A" }]);
        _derivedFlows.GetItemStatuses("declarations", Arg.Any<Dictionary<string, object>>())
            .Returns(new Dictionary<string, string> { ["item1"] = "Signed" });

        var state = EditablePageState("", task.TaskId);
        state.CurrentPageId = string.Empty;
        var result = await _service.ExecuteAsync(state, EmptyPostedFields(), "on");

        Assert.Equal(FormEngineOutcomeKind.Redirect, result.Kind);
        Assert.Equal("/applications/REF-1", result.RedirectUrl);
        await _applicationState.Received().SaveTaskStatusAsync(
            state.ApplicationId!.Value,
            task.TaskId,
            Domain.Models.TaskStatus.Completed);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldNotChangeStatus_WhenDerivedSummaryFromPageAndTaskAutoCompletes()
    {
        var page = CreatePage("p1", returnToSummaryPage: false);
        var task = CreateDerivedFlowTask("df1", "sources", page);
        task.AutocompleteTaskWhenAllRequiredFieldsAnswered = true;
        Register(task, page);
        _formState.ShouldShowDerivedCollectionFlowSummary(task).Returns(true);

        var result = await _service.ExecuteAsync(EditablePageState("p1", task.TaskId), EmptyPostedFields(), null);

        Assert.Equal(FormEngineOutcomeKind.RedirectToPage, result.Kind);
        await _applicationState.DidNotReceiveWithAnyArgs().SaveTaskStatusAsync(default, default!, default);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldNotChangeStatus_WhenDerivedSummaryFallbackAndTaskAutoCompletes()
    {
        var task = CreateDerivedFlowTask("df1", "sources");
        task.AutocompleteTaskWhenAllRequiredFieldsAnswered = true;
        Register(task);
        _formState.ShouldShowDerivedCollectionFlowSummary(task).Returns(true);
        _applicationState.CalculateTaskStatus(default!, default!, default!, default, default!)
            .ReturnsForAnyArgs(Domain.Models.TaskStatus.Completed);

        var state = EditablePageState("", task.TaskId);
        state.CurrentPageId = string.Empty;
        var result = await _service.ExecuteAsync(state, EmptyPostedFields(), null);

        Assert.Equal(FormEngineOutcomeKind.Redirect, result.Kind);
        Assert.Equal("/applications/REF-1", result.RedirectUrl);
        await _applicationState.DidNotReceiveWithAnyArgs().SaveTaskStatusAsync(default, default!, default);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldMarkDerivedPageIncomplete_WhenCompletionNotRequested()
    {
        var page = CreatePage("p1", returnToSummaryPage: false);
        var task = CreateDerivedFlowTask("df1", "sources", page);
        Register(task, page);
        _formState.ShouldShowDerivedCollectionFlowSummary(task).Returns(true);
        _applicationState.CalculateTaskStatus(default!, default!, default!, default, default!)
            .ReturnsForAnyArgs(Domain.Models.TaskStatus.InProgress);

        var result = await _service.ExecuteAsync(EditablePageState("p1", task.TaskId), EmptyPostedFields(), null);

        Assert.Equal(FormEngineOutcomeKind.RedirectToPage, result.Kind);
        await _applicationState.Received().SaveTaskStatusAsync(
            Arg.Any<Guid>(),
            task.TaskId,
            Domain.Models.TaskStatus.InProgress);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldIgnoreDuplicateAutocompleteValue()
    {
        const string fieldId = "tags";
        var page = CreatePage("p1", returnToSummaryPage: false, fields:
        [
            new Field
            {
                FieldId = fieldId,
                Type = "complexField",
                Label = new Label { Value = "Tags" },
                Order = 1,
                ComplexField = new ComplexField { Id = "cf-tags" }
            }
        ]);
        var task = CreateStandardTask(page);
        Register(task, page);
        _complexFields.GetConfiguration("cf-tags").Returns(new ComplexFieldConfiguration
        {
            Id = "cf-tags",
            FieldType = "autocomplete",
            AllowMultiple = true
        });
        _responses.GetAccumulatedFormData().Returns(new Dictionary<string, object>
        {
            [fieldId] = """["Beta"]"""
        });

        Dictionary<string, object>? accumulated = null;
        _responses.When(x => x.AccumulateFormData(Arg.Any<Dictionary<string, object>>()))
            .Do(call => accumulated = call.Arg<Dictionary<string, object>>());

        var state = EditablePageState("p1", task.TaskId);
        state.Data[fieldId] = "Beta";
        await _service.ExecuteAsync(state, Posted("Data[tags]", "Beta"), null);

        Assert.NotNull(accumulated);
        var merged = JsonSerializer.Deserialize<List<JsonElement>>(accumulated![fieldId].ToString()!)!;
        Assert.Single(merged);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldStayWithNoWritePermission_WhenNotEditable()
    {
        var page = CreatePage("p1", returnToSummaryPage: false);
        var task = CreateStandardTask(page);
        Register(task, page);
        var state = EditablePageState("p1", task.TaskId);
        state.IsEditable = false;

        var result = await _service.ExecuteAsync(state, EmptyPostedFields(), null);

        Assert.Equal(FormEngineOutcomeKind.StayOnPage, result.Kind);
        Assert.Contains(result.Errors, e => e.Message == FormEngineMessages.NoWritePermission);
        await _responses.DidNotReceive().SaveApplicationResponseAsync(
            Arg.Any<Guid>(),
            Arg.Any<Dictionary<string, object>>(),
            Arg.Any<CancellationToken>());
    }

    private void Register(TaskModel task, PageModel? page = null)
    {
        var group = new TaskGroup { GroupId = "g1", GroupName = "g", GroupOrder = 1, GroupStatus = "NotStarted", Tasks = [task] };
        _templates.FindTask(Arg.Any<FormTemplate>(), Arg.Any<string>()).Returns((group, task));
        if (page != null)
            _templates.FindPage(Arg.Any<FormTemplate>(), Arg.Any<string>()).Returns((group, task, page));
    }

    private static FormEngineWorkState EditablePageState(string pageId, string taskId, TaskModel? task = null) =>
        new()
        {
            ReferenceNumber = "REF-1",
            ApplicationId = Guid.NewGuid(),
            TaskId = taskId,
            CurrentPageId = pageId,
            IsEditable = true,
            Template = new FormTemplate
            {
                TemplateId = "tpl",
                TemplateName = "tpl",
                Description = "tpl",
                TaskGroups = task == null
                    ? []
                    :
                    [
                        new TaskGroup
                        {
                            GroupId = "g1",
                            GroupName = "g",
                            GroupOrder = 1,
                            GroupStatus = "NotStarted",
                            Tasks = [task]
                        }
                    ]
            },
            FormData = new Dictionary<string, object>(),
            Data = new Dictionary<string, object>()
        };

    private static PageModel CreatePage(
        string pageId,
        bool returnToSummaryPage,
        List<Field>? fields = null,
        NavigationAfterSave? navigationAfterSave = null) =>
        new()
        {
            PageId = pageId,
            Slug = pageId,
            Title = pageId,
            Description = pageId,
            PageOrder = 1,
            ReturnToSummaryPage = returnToSummaryPage,
            NavigationAfterSave = navigationAfterSave,
            Fields = fields ?? []
        };

    private static TaskModel CreateStandardTask(params PageModel[] pages) =>
        new()
        {
            TaskId = "t1",
            TaskName = "About you",
            TaskOrder = 1,
            TaskStatusString = "NotStarted",
            Pages = [.. pages]
        };

    private static TaskModel CreateCollectionFlowTask(string flowId, string fieldId, params PageModel[] flowPages) =>
        new()
        {
            TaskId = "t1",
            TaskName = "Members",
            TaskOrder = 1,
            TaskStatusString = "NotStarted",
            Pages = [],
            Summary = new TaskSummaryConfiguration
            {
                Mode = FormStepPolicy.MultiCollectionFlowMode,
                Flows =
                [
                    new MultiCollectionFlowConfiguration
                    {
                        FlowId = flowId,
                        FieldId = fieldId,
                        Title = "Members",
                        Pages = [.. flowPages]
                    }
                ]
            }
        };

    private static TaskModel CreateDerivedFlowTask(string flowId, string sourceFieldId, params PageModel[] pages) =>
        new()
        {
            TaskId = "t1",
            TaskName = "Declarations",
            TaskOrder = 1,
            TaskStatusString = "NotStarted",
            Pages = [.. pages],
            Summary = new TaskSummaryConfiguration
            {
                Mode = FormStepPolicy.DerivedCollectionFlowMode,
                DerivedFlows =
                [
                    new DerivedCollectionFlowConfiguration
                    {
                        FlowId = flowId,
                        SourceFieldId = sourceFieldId,
                        FieldId = "declarations",
                        Title = "Declarations",
                        Pages = [.. pages]
                    }
                ]
            }
        };

    private static Dictionary<string, IReadOnlyList<string>> EmptyPostedFields() =>
        new(StringComparer.OrdinalIgnoreCase);

    private static Dictionary<string, IReadOnlyList<string>> Posted(string key, string value) =>
        new(StringComparer.OrdinalIgnoreCase) { [key] = [value] };
}
