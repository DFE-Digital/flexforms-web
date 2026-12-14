using GovUK.Dfe.FlexForms.Application.FormEngine;
using GovUK.Dfe.FlexForms.Application.Interfaces;
using GovUK.Dfe.FlexForms.Application.Services;
using GovUK.Dfe.FlexForms.Domain.Models;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Task = System.Threading.Tasks.Task;
using TaskModel = GovUK.Dfe.FlexForms.Domain.Models.Task;
using TaskStatusModel = GovUK.Dfe.FlexForms.Domain.Models.TaskStatus;

namespace GovUK.Dfe.FlexForms.Application.Tests.Services;

public class TaskAutoCompletionServiceTests
{
    private static readonly Guid AppId = Guid.NewGuid();

    private readonly IApplicationStateService _state = Substitute.For<IApplicationStateService>();
    private readonly IFieldRequirementService _requirements = Substitute.For<IFieldRequirementService>();
    private readonly IDerivedCollectionFlowService _derived = Substitute.For<IDerivedCollectionFlowService>();
    private readonly IConditionalLogicOrchestrator _conditional = Substitute.For<IConditionalLogicOrchestrator>();
    private readonly TaskAutoCompletionService _service;
    private FormEngineVisibilityEvaluator Visibility => new(null, null, _conditional, "p1", "t1", NullLogger.Instance);

    public TaskAutoCompletionServiceTests()
    {
        _service = new TaskAutoCompletionService(
            _state, _requirements, _derived, NullLogger<TaskAutoCompletionService>.Instance);
    }

    private static TaskModel NewTask(bool? setting = null, bool required = true) => new()
    {
        TaskId = "t1",
        TaskName = "Task",
        TaskOrder = 1,
        TaskStatusString = "NotStarted",
        AutocompleteTaskWhenAllRequiredFieldsAnswered = setting,
        Pages = [new Page
        {
            PageId = "p1", Title = "P", Slug = "p1", Description = "d", PageOrder = 1,
            Fields = [new Field { FieldId = "f1", Type = "text", Label = new Label { Value = "F1" }, Order = 1, Required = required }]
        }]
    };

    private static FormTemplate NewTemplate(bool? setting = null, params TaskModel[] tasks) => new()
    {
        TemplateId = "tpl",
        TemplateName = "Template",
        Description = "d",
        AutocompleteTaskWhenAllRequiredFieldsAnswered = setting,
        TaskGroups = [new TaskGroup { GroupId = "g1", GroupName = "G", GroupOrder = 1, GroupStatus = "NotStarted", Tasks = [.. tasks] }]
    };

    private void Arrange(TaskModel task, FormTemplate template, TaskStatusModel current, List<string> required, List<string> missing)
    {
        _requirements.GetRequiredFieldsForTask(task, template, Arg.Any<Func<string, bool>?>()).Returns(required);
        _requirements.GetMissingRequiredFieldsWithMessages(task, template, Arg.Any<Dictionary<string, object>>(), Arg.Any<Func<string, bool>?>(), Arg.Any<Func<string, bool>?>()).Returns(missing.ToDictionary(m => m, m => "missing " + m));
        _state.CalculateTaskStatus(task.TaskId, template, Arg.Any<Dictionary<string, object>>(), AppId, Arg.Any<string?>()).Returns(current);
    }

    [Fact]
    public async Task EvaluateAsync_does_nothing_when_disabled()
    {
        var task = NewTask();
        var template = NewTemplate(null, task);

        await _service.EvaluateAsync(AppId, task, template, new(), "InProgress", Visibility);

        await _state.DidNotReceiveWithAnyArgs().SaveTaskStatusAsync(default, default!, default);
    }

    [Fact]
    public async Task EvaluateAsync_completes_task_when_all_required_fields_answered()
    {
        var task = NewTask(true);
        var template = NewTemplate(null, task);
        Arrange(task, template, TaskStatusModel.InProgress, ["f1"], []);

        await _service.EvaluateAsync(AppId, task, template, new() { ["f1"] = "x" }, "InProgress", Visibility);

        await _state.Received(1).SaveTaskStatusAsync(AppId, "t1", TaskStatusModel.Completed);
    }

    [Fact]
    public async Task EvaluateAsync_uses_template_setting_when_task_inherits()
    {
        var task = NewTask();
        var template = NewTemplate(true, task);
        Arrange(task, template, TaskStatusModel.InProgress, ["f1"], []);

        await _service.EvaluateAsync(AppId, task, template, new() { ["f1"] = "x" }, "InProgress", Visibility);

        await _state.Received(1).SaveTaskStatusAsync(AppId, "t1", TaskStatusModel.Completed);
    }

    [Fact]
    public async Task EvaluateAsync_task_setting_false_overrides_template_true()
    {
        var task = NewTask(false);
        var template = NewTemplate(true, task);
        Arrange(task, template, TaskStatusModel.InProgress, ["f1"], []);

        await _service.EvaluateAsync(AppId, task, template, new() { ["f1"] = "x" }, "InProgress", Visibility);

        await _state.DidNotReceiveWithAnyArgs().SaveTaskStatusAsync(default, default!, default);
    }

    [Fact]
    public async Task EvaluateAsync_does_not_complete_when_required_field_missing()
    {
        var task = NewTask(true);
        var template = NewTemplate(null, task);
        Arrange(task, template, TaskStatusModel.InProgress, ["f1"], ["f1"]);

        await _service.EvaluateAsync(AppId, task, template, new(), "InProgress", Visibility);

        await _state.DidNotReceiveWithAnyArgs().SaveTaskStatusAsync(default, default!, default);
    }

    [Fact]
    public async Task EvaluateAsync_does_not_complete_task_without_required_fields()
    {
        var task = NewTask(true);
        var template = NewTemplate(null, task);
        Arrange(task, template, TaskStatusModel.NotStarted, [], []);

        await _service.EvaluateAsync(AppId, task, template, new(), "InProgress", Visibility);

        await _state.DidNotReceiveWithAnyArgs().SaveTaskStatusAsync(default, default!, default);
    }

    [Fact]
    public async Task EvaluateAsync_reverts_completed_task_to_in_progress_when_data_remains()
    {
        var task = NewTask(true);
        var template = NewTemplate(null, task);
        Arrange(task, template, TaskStatusModel.Completed, ["f1"], ["f1"]);

        await _service.EvaluateAsync(AppId, task, template, new() { ["f1"] = "x" }, "InProgress", Visibility);

        await _state.Received(1).SaveTaskStatusAsync(AppId, "t1", TaskStatusModel.InProgress);
    }

    [Fact]
    public async Task EvaluateAsync_reverts_completed_task_to_not_started_when_no_data()
    {
        var task = NewTask(true);
        var template = NewTemplate(null, task);
        Arrange(task, template, TaskStatusModel.Completed, ["f1"], ["f1"]);

        await _service.EvaluateAsync(AppId, task, template, new(), "InProgress", Visibility);

        await _state.Received(1).SaveTaskStatusAsync(AppId, "t1", TaskStatusModel.NotStarted);
    }

    [Fact]
    public async Task EvaluateAsync_does_not_resave_when_already_completed_and_still_complete()
    {
        var task = NewTask(true);
        var template = NewTemplate(null, task);
        Arrange(task, template, TaskStatusModel.Completed, ["f1"], []);

        await _service.EvaluateAsync(AppId, task, template, new() { ["f1"] = "x" }, "InProgress", Visibility);

        await _state.DidNotReceiveWithAnyArgs().SaveTaskStatusAsync(default, default!, default);
    }

    [Fact]
    public async Task EvaluateAsync_derived_flow_requires_every_generated_item_signed()
    {
        var derivedConfig = new DerivedCollectionFlowConfiguration { SourceFieldId = "src", FieldId = "decl", StatusField = "status", Pages = [] };
        var task = NewTask(true);
        task.Summary = new TaskSummaryConfiguration { Mode = "derivedCollectionFlow", DerivedFlows = [derivedConfig] };
        var template = NewTemplate(null, task);
        Arrange(task, template, TaskStatusModel.InProgress, [], []);
        _derived.GenerateItemsFromSourceField("src", Arg.Any<Dictionary<string, object>>(), derivedConfig)
            .Returns([new DerivedCollectionItem { Id = "a" }, new DerivedCollectionItem { Id = "b" }]);
        _derived.GetItemStatuses("decl", Arg.Any<Dictionary<string, object>>())
            .Returns(new Dictionary<string, string> { ["a"] = "Signed" });

        await _service.EvaluateAsync(AppId, task, template, new(), "InProgress", Visibility);

        await _state.DidNotReceiveWithAnyArgs().SaveTaskStatusAsync(default, default!, default);
    }

    [Fact]
    public async Task EvaluateAsync_derived_flow_completes_when_all_generated_items_signed()
    {
        var derivedConfig = new DerivedCollectionFlowConfiguration { SourceFieldId = "src", FieldId = "decl", StatusField = "status", Pages = [] };
        var task = NewTask(true);
        task.Summary = new TaskSummaryConfiguration { Mode = "derivedCollectionFlow", DerivedFlows = [derivedConfig] };
        var template = NewTemplate(null, task);
        Arrange(task, template, TaskStatusModel.InProgress, [], []);
        _derived.GenerateItemsFromSourceField("src", Arg.Any<Dictionary<string, object>>(), derivedConfig)
            .Returns([new DerivedCollectionItem { Id = "a" }]);
        _derived.GetItemStatuses("decl", Arg.Any<Dictionary<string, object>>())
            .Returns(new Dictionary<string, string> { ["a"] = "Signed" });

        var data = new Dictionary<string, object> { ["decl_a"] = "Signed" };
        await _service.EvaluateAsync(AppId, task, template, data, "InProgress", Visibility);

        await _state.Received(1).SaveTaskStatusAsync(AppId, "t1", TaskStatusModel.Completed);
    }

    [Fact]
    public async Task EvaluateAsync_leaves_optional_only_task_to_the_manual_checkbox()
    {
        var task = NewTask(true, required: false);
        var template = NewTemplate(null, task);
        Arrange(task, template, TaskStatusModel.InProgress, [], []);

        await _service.EvaluateAsync(AppId, task, template, new() { ["f1"] = "x" }, "InProgress", Visibility);

        await _state.DidNotReceiveWithAnyArgs().SaveTaskStatusAsync(default, default!, default);
    }

    [Fact]
    public async Task EvaluateAsync_leaves_task_to_the_manual_checkbox_when_required_field_is_hidden()
    {
        var task = NewTask(true);
        var template = NewTemplate(null, task);
        Arrange(task, template, TaskStatusModel.Completed, [], []);
        var hidden = new FormConditionalState { FieldVisibility = { ["f1"] = false } };
        var visibility = new FormEngineVisibilityEvaluator(template, hidden, _conditional, "p1", "t1", NullLogger.Instance);

        await _service.EvaluateAsync(AppId, task, template, new(), "InProgress", visibility);

        await _state.DidNotReceiveWithAnyArgs().SaveTaskStatusAsync(default, default!, default);
    }

    [Fact]
    public void HasAnyTaskData_counts_collection_and_derived_data_but_not_empty_collections()
    {
        var task = NewTask(true);
        task.Summary = new TaskSummaryConfiguration
        {
            Flows = [new MultiCollectionFlowConfiguration { FieldId = "people" }],
            DerivedFlows = [new DerivedCollectionFlowConfiguration { FieldId = "decl" }]
        };

        Assert.True(TaskAutoCompletionService.HasAnyTaskData(task, new() { ["people"] = "[{\"id\":\"1\"}]" }));
        Assert.True(TaskAutoCompletionService.HasAnyTaskData(task, new() { ["decl_a"] = "Signed" }));
        Assert.False(TaskAutoCompletionService.HasAnyTaskData(task, new() { ["people"] = "[]" }));
        Assert.False(TaskAutoCompletionService.HasAnyTaskData(task, new() { ["other"] = "x" }));
    }

    [Fact]
    public async Task EvaluateLinkedTasksAsync_only_evaluates_tasks_whose_derived_source_was_saved()
    {
        var derivedConfig = new DerivedCollectionFlowConfiguration { SourceFieldId = "src", FieldId = "decl", StatusField = "status", Pages = [] };
        var linked = NewTask(true);
        linked.Summary = new TaskSummaryConfiguration { Mode = "derivedCollectionFlow", DerivedFlows = [derivedConfig] };
        var other = NewTask(true);
        other.TaskId = "t2";
        var template = NewTemplate(null, linked, other);
        Arrange(linked, template, TaskStatusModel.Completed, [], []);
        _derived.GenerateItemsFromSourceField("src", Arg.Any<Dictionary<string, object>>(), derivedConfig)
            .Returns([new DerivedCollectionItem { Id = "a" }]);
        _derived.GetItemStatuses("decl", Arg.Any<Dictionary<string, object>>())
            .Returns(new Dictionary<string, string>());

        TaskModel? passedToFactory = null;
        await _service.EvaluateLinkedTasksAsync(AppId, template, new(), ["src"], "InProgress", t =>
        {
            passedToFactory = t;
            return Visibility;
        });

        Assert.Same(linked, passedToFactory);
        await _state.Received(1).SaveTaskStatusAsync(AppId, "t1", Arg.Any<TaskStatusModel>());
        await _state.DidNotReceive().SaveTaskStatusAsync(AppId, "t2", Arg.Any<TaskStatusModel>());
    }

    [Fact]
    public async Task EvaluateLinkedTasksAsync_evaluates_tasks_when_saved_field_triggers_conditional_rule()
    {
        var taskA = NewTask(true);
        taskA.TaskId = "t1";
        var taskB = NewTask(true);
        taskB.TaskId = "t2";
        var template = NewTemplate(null, taskA, taskB);
        template.ConditionalLogic =
        [
            new ConditionalLogic
            {
                Id = "r1",
                Enabled = true,
                ConditionGroup = new ConditionGroup
                {
                    LogicalOperator = "AND",
                    Conditions = [new Condition { TriggerField = "trigger", Operator = "equals", Value = "yes" }]
                },
                AffectedElements = [new AffectedElement { ElementId = "f1", ElementType = "field", Action = "show" }]
            }
        ];
        Arrange(taskA, template, TaskStatusModel.InProgress, ["f1"], []);
        Arrange(taskB, template, TaskStatusModel.Completed, ["f1"], ["f1"]);

        await _service.EvaluateLinkedTasksAsync(AppId, template, new() { ["f1"] = "a" }, ["trigger"], "InProgress", _ => Visibility);

        await _state.Received(1).SaveTaskStatusAsync(AppId, "t2", TaskStatusModel.InProgress);
    }
}
