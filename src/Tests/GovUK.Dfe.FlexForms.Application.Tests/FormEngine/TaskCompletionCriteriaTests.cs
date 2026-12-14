using GovUK.Dfe.FlexForms.Application.FormEngine;
using GovUK.Dfe.FlexForms.Application.Interfaces;
using GovUK.Dfe.FlexForms.Domain.Models;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TaskModel = GovUK.Dfe.FlexForms.Domain.Models.Task;

namespace GovUK.Dfe.FlexForms.Application.Tests.FormEngine;

public class TaskCompletionCriteriaTests
{
    private readonly IFieldRequirementService _requirements = Substitute.For<IFieldRequirementService>();
    private readonly IConditionalLogicOrchestrator _conditional = Substitute.For<IConditionalLogicOrchestrator>();

    public TaskCompletionCriteriaTests()
    {
        _requirements.GetMissingRequiredFieldsWithMessages(
                Arg.Any<TaskModel>(), Arg.Any<FormTemplate>(), Arg.Any<Dictionary<string, object>>(), Arg.Any<Func<string, bool>?>(), Arg.Any<Func<string, bool>?>())
            .Returns(new Dictionary<string, string>());
        _requirements.IsFieldRequired(Arg.Any<Field>(), Arg.Any<FormTemplate>()).Returns(true);
    }

    private FormEngineVisibilityEvaluator Visibility(FormConditionalState? state = null) =>
        new(null, state, _conditional, "p1", "t1", NullLogger.Instance);

    private static TaskModel NewTask(TaskSummaryConfiguration? summary = null) => new()
    {
        TaskId = "t1",
        TaskName = "Task",
        TaskOrder = 1,
        TaskStatusString = "NotStarted",
        Summary = summary
    };

    private static FormTemplate NewTemplate(TaskModel task) => new()
    {
        TemplateId = "tpl",
        TemplateName = "Template",
        Description = "d",
        TaskGroups = [new TaskGroup { GroupId = "g1", GroupName = "G", GroupOrder = 1, GroupStatus = "NotStarted", Tasks = [task] }]
    };

    private static TaskSummaryConfiguration MultiFlow(int? minItems = null) => new()
    {
        Mode = "multiCollectionFlow",
        Flows =
        [
            new MultiCollectionFlowConfiguration
            {
                FlowId = "flow1",
                Title = "People",
                FieldId = "people",
                MinItems = minItems,
                Pages =
                [
                    new Page
                    {
                        PageId = "fp1", Title = "P", Slug = "fp1", Description = "d", PageOrder = 1,
                        Fields = [new Field { FieldId = "name", Type = "text", Label = new Label { Value = "Name" }, Order = 1 }]
                    }
                ]
            }
        ]
    };

    private List<string> Collect(TaskModel task, Dictionary<string, object> data, FormConditionalState? state = null) =>
        TaskCompletionCriteria.CollectErrors(task, NewTemplate(task), data, Visibility(state), _requirements, NullLogger.Instance);

    [Fact]
    public void Returns_message_for_missing_required_field()
    {
        var task = NewTask();
        _requirements.GetMissingRequiredFieldsWithMessages(task, Arg.Any<FormTemplate>(), Arg.Any<Dictionary<string, object>>(), Arg.Any<Func<string, bool>?>(), Arg.Any<Func<string, bool>?>())
            .Returns(new Dictionary<string, string> { ["f1"] = "Enter f1" });

        var errors = Collect(task, new());

        Assert.Equal(["Enter f1"], errors);
    }

    [Fact]
    public void Passes_visibility_predicates_that_treat_hidden_fields_and_pages_as_hidden()
    {
        var task = NewTask();
        Func<string, bool>? capturedField = null;
        Func<string, bool>? capturedPage = null;
        _requirements.GetMissingRequiredFieldsWithMessages(
                task,
                Arg.Any<FormTemplate>(),
                Arg.Any<Dictionary<string, object>>(),
                Arg.Do<Func<string, bool>?>(f => capturedField = f),
                Arg.Do<Func<string, bool>?>(p => capturedPage = p))
            .Returns(new Dictionary<string, string>());
        var state = new FormConditionalState
        {
            FieldVisibility = { ["hidden"] = false, ["shown"] = true },
            PageVisibility = { ["hidden-page"] = false, ["shown-page"] = true },
            SkippedPages = { "skipped-page" }
        };

        Collect(task, new(), state);

        Assert.NotNull(capturedField);
        Assert.True(capturedField!("hidden"));
        Assert.False(capturedField("shown"));
        Assert.NotNull(capturedPage);
        Assert.True(capturedPage!("hidden-page"));
        Assert.True(capturedPage("skipped-page"));
        Assert.False(capturedPage("shown-page"));
    }

    [Fact]
    public void Returns_error_when_collection_below_default_minimum()
    {
        var errors = Collect(NewTask(MultiFlow()), new());

        Assert.Contains(errors, e => e.Contains("Add at least 1 item(s) to People"));
    }

    [Fact]
    public void Returns_error_when_collection_below_configured_minimum()
    {
        var data = new Dictionary<string, object> { ["people"] = """[{"name":"A"}]""" };

        var errors = Collect(NewTask(MultiFlow(2)), data);

        Assert.Contains(errors, e => e.Contains("Add at least 2 item(s) to People"));
    }

    [Fact]
    public void Returns_error_when_item_missing_required_field()
    {
        var data = new Dictionary<string, object> { ["people"] = """[{"name":"A"},{"name":""}]""" };

        var errors = Collect(NewTask(MultiFlow()), data);

        Assert.Equal(["Complete all required questions for each item in People"], errors);
    }

    [Fact]
    public void Returns_no_errors_when_everything_answered()
    {
        var data = new Dictionary<string, object> { ["people"] = """[{"name":"A"}]""" };

        var errors = Collect(NewTask(MultiFlow()), data);

        Assert.Empty(errors);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("{}")]
    public void Returns_error_when_item_required_field_is_empty_json_container(string emptyJson)
    {
        var data = new Dictionary<string, object> { ["people"] = $$"""[{"name":"{{emptyJson}}"}]""" };

        var errors = Collect(NewTask(MultiFlow()), data);

        Assert.Equal(["Complete all required questions for each item in People"], errors);
    }

    [Fact]
    public void Ignores_required_fields_on_item_hidden_collection_page()
    {
        var summary = MultiFlow();
        summary.Flows![0].Pages.Add(new Page
        {
            PageId = "fp2", Title = "Hidden", Slug = "fp2", Description = "d", PageOrder = 2,
            Fields = [new Field { FieldId = "extra", Type = "text", Label = new Label { Value = "Extra" }, Order = 1 }]
        });
        var task = NewTask(summary);
        var template = NewTemplate(task);
        template.ConditionalLogic =
        [
            new ConditionalLogic
            {
                Id = "r1",
                Enabled = true,
                ConditionGroup = new ConditionGroup
                {
                    LogicalOperator = "AND",
                    Conditions = [new Condition { TriggerField = "name", Operator = "equals", Value = "show" }]
                },
                AffectedElements = [new AffectedElement { ElementId = "fp2", ElementType = "page", Action = "show" }]
            }
        ];
        _conditional.ApplyConditionalLogicAsync(template, Arg.Any<Dictionary<string, object>>(), Arg.Any<ConditionalLogicContext?>())
            .Returns(new FormConditionalState { PageVisibility = { ["fp2"] = false } });
        var visibility = new FormEngineVisibilityEvaluator(template, new FormConditionalState(), _conditional, "p1", "t1", NullLogger.Instance);
        var data = new Dictionary<string, object> { ["people"] = """[{"name":"A"}]""" };

        var errors = TaskCompletionCriteria.CollectErrors(task, template, data, visibility, _requirements, NullLogger.Instance);

        Assert.Empty(errors);
    }

    [Fact]
    public void Uses_top_level_answers_when_evaluating_collection_page_visibility()
    {
        var summary = MultiFlow();
        summary.Flows![0].Pages.Add(new Page
        {
            PageId = "fp2", Title = "Conditional", Slug = "fp2", Description = "d", PageOrder = 2,
            Fields = [new Field { FieldId = "extra", Type = "text", Label = new Label { Value = "Extra" }, Order = 1 }]
        });
        var task = NewTask(summary);
        var template = NewTemplate(task);
        template.ConditionalLogic =
        [
            new ConditionalLogic
            {
                Id = "r1",
                Enabled = true,
                ConditionGroup = new ConditionGroup
                {
                    LogicalOperator = "AND",
                    Conditions = [new Condition { TriggerField = "topLevelToggle", Operator = "equals", Value = "yes" }]
                },
                AffectedElements = [new AffectedElement { ElementId = "fp2", ElementType = "page", Action = "show" }]
            }
        ];
        _conditional.ApplyConditionalLogicAsync(template, Arg.Any<Dictionary<string, object>>(), Arg.Any<ConditionalLogicContext?>())
            .Returns(ci =>
            {
                var evalData = ci.ArgAt<Dictionary<string, object>>(1);
                var show = evalData.TryGetValue("topLevelToggle", out var v) && v?.ToString() == "yes";
                return new FormConditionalState { PageVisibility = { ["fp2"] = show } };
            });
        var visibility = new FormEngineVisibilityEvaluator(template, new FormConditionalState(), _conditional, "p1", "t1", NullLogger.Instance);
        var data = new Dictionary<string, object>
        {
            ["topLevelToggle"] = "yes",
            ["people"] = """[{"name":"A"}]"""
        };

        var errors = TaskCompletionCriteria.CollectErrors(task, template, data, visibility, _requirements, NullLogger.Instance);

        Assert.Equal(["Complete all required questions for each item in People"], errors);
    }
}
