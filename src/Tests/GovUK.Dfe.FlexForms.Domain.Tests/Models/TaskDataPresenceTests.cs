using GovUK.Dfe.FlexForms.Domain.Models;
using TaskModel = GovUK.Dfe.FlexForms.Domain.Models.Task;

namespace GovUK.Dfe.FlexForms.Domain.Tests.Models;

public class TaskDataPresenceTests
{
    private static TaskModel Task(TaskSummaryConfiguration? summary = null) => new()
    {
        TaskId = "t1", TaskName = "T", TaskOrder = 1, TaskStatusString = "NotStarted",
        Pages = [new Page { PageId = "p", Title = "P", Slug = "p", Description = "d", PageOrder = 1,
            Fields = [new Field { FieldId = "contact", Type = "text", Label = new Label { Value = "C" }, Order = 1 }] }],
        Summary = summary
    };

    [Theory]
    [InlineData("contact", "x", true)]
    [InlineData("contact", "[]", false)]
    [InlineData("contact", "{}", false)]
    [InlineData("contact", " ", false)]
    [InlineData("contact_email", "a@b.c", false)]
    [InlineData("Contact", "x", false)]
    public void Page_fields_match_exact_ids_only(string key, string value, bool expected)
    {
        Assert.Equal(expected, TaskDataPresence.HasAnyData(Task(), new Dictionary<string, object> { [key] = value }));
    }

    [Fact]
    public void Collection_fields_match_exact_ids_only()
    {
        var task = Task(new TaskSummaryConfiguration { Flows = [new MultiCollectionFlowConfiguration { FieldId = "trusts" }] });

        Assert.True(TaskDataPresence.HasAnyData(task, new Dictionary<string, object> { ["trusts"] = "[{\"id\":\"1\"}]" }));
        Assert.False(TaskDataPresence.HasAnyData(task, new Dictionary<string, object> { ["trusts_other"] = "x" }));
    }

    [Fact]
    public void Derived_fields_match_prefixed_item_keys()
    {
        var task = Task(new TaskSummaryConfiguration { DerivedFlows = [new DerivedCollectionFlowConfiguration { FieldId = "decl" }] });

        Assert.True(TaskDataPresence.HasAnyData(task, new Dictionary<string, object> { ["decl_status_1"] = "Signed" }));
        Assert.False(TaskDataPresence.HasAnyData(task, new Dictionary<string, object> { ["declaration"] = "x" }));
    }
}
