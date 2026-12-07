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
                Arg.Any<TaskModel>(), Arg.Any<FormTemplate>(), Arg.Any<Dictionary<string, object>>(), Arg.Any<Func<string, bool>?>())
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
        _requirements.GetMissingRequiredFieldsWithMessages(task, Arg.Any<FormTemplate>(), Arg.Any<Dictionary<string, object>>(), Arg.Any<Func<string, bool>?>())
            .Returns(new Dictionary<string, string> { ["f1"] = "Enter f1" });

        var errors = Collect(task, new());

        Assert.Equal(["Enter f1"], errors);
    }

    [Fact]
    public void Passes_visibility_predicate_that_treats_hidden_fields_as_hidden()
    {
        var task = NewTask();
        Func<string, bool>? captured = null;
        _requirements.GetMissingRequiredFieldsWithMessages(task, Arg.Any<FormTemplate>(), Arg.Any<Dictionary<string, object>>(), Arg.Do<Func<string, bool>?>(f => captured = f))
            .Returns(new Dictionary<string, string>());
        var state = new FormConditionalState { FieldVisibility = { ["hidden"] = false, ["shown"] = true } };

        Collect(task, new(), state);

        Assert.NotNull(captured);
        Assert.True(captured!("hidden"));
        Assert.False(captured("shown"));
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
}
