using GovUK.Dfe.FlexForms.Application.FormEngine;
using GovUK.Dfe.FlexForms.Application.Interfaces;
using GovUK.Dfe.FlexForms.Domain.FormEngine;
using GovUK.Dfe.FlexForms.Domain.Models;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Task = System.Threading.Tasks.Task;
using TaskModel = GovUK.Dfe.FlexForms.Domain.Models.Task;
using TaskStatusModel = GovUK.Dfe.FlexForms.Domain.Models.TaskStatus;

namespace GovUK.Dfe.FlexForms.Application.Tests.FormEngine;

public class CompleteFormTaskServiceAutoCompletionTests
{
    private readonly IApplicationStateService _applicationState = Substitute.For<IApplicationStateService>();
    private readonly IFieldRequirementService _fieldRequirements = Substitute.For<IFieldRequirementService>();
    private readonly IConditionalLogicOrchestrator _conditionalLogic = Substitute.For<IConditionalLogicOrchestrator>();
    private readonly CompleteFormTaskService _service;

    public CompleteFormTaskServiceAutoCompletionTests()
    {
        _conditionalLogic.ApplyConditionalLogicAsync(default!, default!, default)
            .ReturnsForAnyArgs(new FormConditionalState());
        _fieldRequirements.GetMissingRequiredFieldsWithMessages(default!, default!, default!, default)
            .ReturnsForAnyArgs(new Dictionary<string, string>());
        _service = new CompleteFormTaskService(_applicationState, _fieldRequirements, _conditionalLogic, NullLogger<CompleteFormTaskService>.Instance);
    }

    [Fact]
    public async Task Completes_manually_on_fresh_post_when_all_required_questions_are_hidden()
    {
        var state = State(AutoCompletingTaskWithRequiredName(), isTaskCompleted: true);
        _conditionalLogic.ApplyConditionalLogicAsync(default!, default!, default)
            .ReturnsForAnyArgs(new FormConditionalState { FieldVisibility = { ["name"] = false } });

        var result = await _service.ExecuteAsync(state);

        Assert.Equal(FormEngineOutcomeKind.Redirect, result.Kind);
        await _applicationState.Received(1).SaveTaskStatusAsync(state.ApplicationId!.Value, "t1", TaskStatusModel.Completed);
    }

    [Fact]
    public async Task Ignores_manual_checkbox_when_a_required_question_is_visible()
    {
        var state = State(AutoCompletingTaskWithRequiredName(), isTaskCompleted: true);

        var result = await _service.ExecuteAsync(state);

        Assert.Equal(FormEngineOutcomeKind.Redirect, result.Kind);
        await _applicationState.DidNotReceiveWithAnyArgs().SaveTaskStatusAsync(default, default!, default);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("{}")]
    public async Task Reverts_to_not_started_when_saved_collection_is_empty(string emptyValue)
    {
        var state = State(ManualCollectionTask(), isTaskCompleted: false);
        state.FormData["members"] = emptyValue;
        _applicationState.CalculateTaskStatus(default!, default!, default!, default, default)
            .ReturnsForAnyArgs(TaskStatusModel.Completed);

        await _service.ExecuteAsync(state);

        await _applicationState.Received(1).SaveTaskStatusAsync(state.ApplicationId!.Value, "t1", TaskStatusModel.NotStarted);
    }

    [Fact]
    public async Task Reverts_to_in_progress_when_task_has_answers()
    {
        var state = State(ManualCollectionTask(), isTaskCompleted: false);
        state.FormData["members"] = "[{\"id\":\"i1\"}]";
        _applicationState.CalculateTaskStatus(default!, default!, default!, default, default)
            .ReturnsForAnyArgs(TaskStatusModel.Completed);

        await _service.ExecuteAsync(state);

        await _applicationState.Received(1).SaveTaskStatusAsync(state.ApplicationId!.Value, "t1", TaskStatusModel.InProgress);
    }

    private static TaskModel AutoCompletingTaskWithRequiredName()
    {
        var task = NewTask();
        task.AutocompleteTaskWhenAllRequiredFieldsAnswered = true;
        task.Pages[0].Fields = [new Field { FieldId = "name", Type = "text", Label = new Label { Value = "Name" }, Order = 1, Required = true }];
        return task;
    }

    private static TaskModel ManualCollectionTask()
    {
        var task = NewTask();
        task.Summary = new TaskSummaryConfiguration
        {
            Mode = FormStepPolicy.MultiCollectionFlowMode,
            Flows = [new MultiCollectionFlowConfiguration { FlowId = "f1", FieldId = "members", Title = "Members", Pages = [] }]
        };
        return task;
    }

    private static TaskModel NewTask() => new()
    {
        TaskId = "t1",
        TaskName = "About you",
        TaskOrder = 1,
        TaskStatusString = "NotStarted",
        Pages = [new Page { PageId = "p1", Slug = "p1", Title = "p1", Description = "p1", PageOrder = 1, Fields = [] }],
        Summary = new TaskSummaryConfiguration { Mode = "standard" }
    };

    // A non-empty rule list makes the service evaluate visibility; ConditionalState starts null like a fresh POST.
    private static FormEngineWorkState State(TaskModel task, bool isTaskCompleted) => new()
    {
        ReferenceNumber = "REF-1",
        TaskId = task.TaskId,
        CurrentPageId = string.Empty,
        ApplicationId = Guid.NewGuid(),
        ApplicationStatus = "InProgress",
        Template = new FormTemplate
        {
            TemplateId = "tpl",
            TemplateName = "tpl",
            Description = "tpl",
            TaskGroups = [],
            ConditionalLogic =
            [
                new ConditionalLogic
                {
                    ConditionGroup = new ConditionGroup { LogicalOperator = "AND", Conditions = [] },
                    AffectedElements = []
                }
            ]
        },
        FormData = new Dictionary<string, object>(),
        CurrentTask = task,
        IsTaskCompleted = isTaskCompleted,
        ConditionalState = null
    };
}
