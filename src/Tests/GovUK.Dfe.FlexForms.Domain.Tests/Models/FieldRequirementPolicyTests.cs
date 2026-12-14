using System.Text.Json;
using GovUK.Dfe.FlexForms.Domain.Models;
using TaskModel = GovUK.Dfe.FlexForms.Domain.Models.Task;

namespace GovUK.Dfe.FlexForms.Domain.Tests.Models;

public class FieldRequirementPolicyTests
{
    private static FormTemplate Template(string? policy = null) =>
        new() { TemplateId = "tpl", TemplateName = "T", Description = "d", TaskGroups = [], DefaultFieldRequirementPolicy = policy };

    private static Field Question(string id = "f1", bool? required = null, string type = "text", string? validation = null) => new()
    {
        FieldId = id, Type = type, Label = new Label { Value = id }, Order = 1, Required = required,
        Validations = validation is null ? null : [new ValidationRule { Type = validation, Rule = "", Message = "Enter a value" }]
    };

    private static TaskModel Task(params Field[] fields) => new()
    {
        TaskId = "t1", TaskName = "T", TaskOrder = 1, TaskStatusString = "NotStarted",
        AutocompleteTaskWhenAllRequiredFieldsAnswered = true,
        Pages = [new Page { PageId = "p1", Title = "P", Slug = "p1", Description = "d", PageOrder = 1, Fields = [.. fields] }]
    };

    [Fact]
    public void Display_only_fields_are_never_required() =>
        Assert.False(FieldRequirementPolicy.IsRequired(Question(type: FormFieldTypes.DynamicTextDisplay, required: true), Template()));

    [Fact]
    public void Required_validation_wins_over_required_false() =>
        Assert.True(FieldRequirementPolicy.IsRequired(Question(required: false, validation: "required"), Template()));

    [Theory]
    [InlineData("required", true)]
    [InlineData("optional", false)]
    [InlineData(null, false)]
    public void Default_policy_applies_when_field_does_not_say(string? policy, bool expected) =>
        Assert.Equal(expected, FieldRequirementPolicy.IsRequired(Question(), Template(policy)));

    [Fact]
    public void Auto_completion_not_applicable_without_required_questions() =>
        Assert.False(TaskModel.IsAutoCompletionApplicable(Task(Question(required: false)), Template(), null, null));

    [Fact]
    public void Auto_completion_applicable_with_visible_required_question() =>
        Assert.True(TaskModel.IsAutoCompletionApplicable(Task(Question(required: true)), Template(), _ => false, _ => false));

    [Fact]
    public void Auto_completion_not_applicable_when_required_question_hidden() =>
        Assert.False(TaskModel.IsAutoCompletionApplicable(Task(Question(required: true)), Template(), id => id == "f1", null));

    [Fact]
    public void Auto_completion_not_applicable_when_page_hidden() =>
        Assert.False(TaskModel.IsAutoCompletionApplicable(Task(Question(required: true)), Template(), null, id => id == "p1"));

    [Fact]
    public void Lists_and_repeated_pages_count_as_requirements()
    {
        var withList = Task();
        withList.Summary = new TaskSummaryConfiguration
        {
            Mode = "multiCollectionFlow",
            Flows = [new MultiCollectionFlowConfiguration { FieldId = "people" }]
        };
        var withDerived = Task();
        withDerived.Summary = new TaskSummaryConfiguration
        {
            Mode = "derivedCollectionFlow",
            DerivedFlows = [new DerivedCollectionFlowConfiguration { FieldId = "decl" }]
        };

        Assert.True(TaskModel.IsAutoCompletionApplicable(withList, Template(), null, null));
        Assert.True(TaskModel.IsAutoCompletionApplicable(withDerived, Template(), null, null));
    }

    [Fact]
    public void Lists_and_repeated_pages_ignored_when_summary_mode_does_not_match()
    {
        var staleList = Task();
        staleList.Summary = new TaskSummaryConfiguration
        {
            Mode = "standard",
            Flows = [new MultiCollectionFlowConfiguration { FieldId = "people" }]
        };
        var staleDerived = Task();
        staleDerived.Summary = new TaskSummaryConfiguration
        {
            Mode = "standard",
            DerivedFlows = [new DerivedCollectionFlowConfiguration { FieldId = "decl" }]
        };

        Assert.False(TaskModel.IsAutoCompletionApplicable(staleList, Template(), null, null));
        Assert.False(TaskModel.IsAutoCompletionApplicable(staleDerived, Template(), null, null));
    }

    [Fact]
    public void Task_setting_is_read_from_camel_case_json()
    {
        var task = JsonSerializer.Deserialize<TaskModel>(
            "{\"taskId\":\"t1\",\"taskName\":\"T\",\"taskOrder\":1,\"taskStatus\":\"NotStarted\",\"autocompleteTaskWhenAllRequiredFieldsAnswered\":false}");

        Assert.False(task!.AutocompleteTaskWhenAllRequiredFieldsAnswered);
    }
}
