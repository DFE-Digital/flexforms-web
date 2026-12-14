using GovUK.Dfe.FlexForms.Domain.Models;
using TaskModel = GovUK.Dfe.FlexForms.Domain.Models.Task;
using TaskStatusModel = GovUK.Dfe.FlexForms.Domain.Models.TaskStatus;

namespace GovUK.Dfe.FlexForms.Domain.Tests.Models;

public class TaskAutoCompletionPolicyTests
{
    [Theory]
    [InlineData(true, TaskStatusModel.NotStarted, false, TaskStatusModel.Completed)]
    [InlineData(true, TaskStatusModel.InProgress, true, TaskStatusModel.Completed)]
    [InlineData(true, TaskStatusModel.Completed, true, null)]
    [InlineData(false, TaskStatusModel.Completed, true, TaskStatusModel.InProgress)]
    [InlineData(false, TaskStatusModel.Completed, false, TaskStatusModel.NotStarted)]
    [InlineData(false, TaskStatusModel.InProgress, true, null)]
    [InlineData(false, TaskStatusModel.NotStarted, false, null)]
    public void DecideStatus_returns_expected_transition(
        bool criteriaMet,
        TaskStatusModel current,
        bool hasData,
        TaskStatusModel? expected)
    {
        Assert.Equal(expected, TaskAutoCompletionPolicy.DecideStatus(criteriaMet, current, hasData));
    }

    [Theory]
    [InlineData(null, null, false)]
    [InlineData(null, true, true)]
    [InlineData(null, false, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, false)]
    public void IsAutoCompleteEnabled_task_overrides_template(bool? taskSetting, bool? templateSetting, bool expected)
    {
        var task = new TaskModel
        {
            TaskId = "t1",
            TaskName = "Task",
            TaskOrder = 1,
            TaskStatusString = "NotStarted",
            AutocompleteTaskWhenAllRequiredFieldsAnswered = taskSetting
        };
        var template = new FormTemplate
        {
            TemplateId = "tpl",
            TemplateName = "Template",
            Description = "d",
            TaskGroups = [],
            AutocompleteTaskWhenAllRequiredFieldsAnswered = templateSetting
        };

        Assert.Equal(expected, task.IsAutoCompleteEnabled(template));
    }
}
