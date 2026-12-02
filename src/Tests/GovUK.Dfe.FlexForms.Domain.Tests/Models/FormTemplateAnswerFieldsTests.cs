using GovUK.Dfe.FlexForms.Domain.Models;
using TaskModel = GovUK.Dfe.FlexForms.Domain.Models.Task;

namespace GovUK.Dfe.FlexForms.Domain.Tests.Models;

public class FormTemplateAnswerFieldsTests
{
    [Fact]
    public void CollectAnswerFieldIds_skips_display_only_fields()
    {
        var template = new FormTemplate
        {
            TemplateId = "t",
            TemplateName = "t",
            Description = "t",
            TaskGroups =
            [
                new TaskGroup
                {
                    GroupId = "g",
                    GroupName = "g",
                    GroupOrder = 1,
                    GroupStatus = "NotStarted",
                    Tasks =
                    [
                        new TaskModel
                        {
                            TaskId = "task",
                            TaskName = "task",
                            TaskOrder = 1,
                            TaskStatusString = "NotStarted",
                            Pages =
                            [
                                new Page
                                {
                                    PageId = "p",
                                    Slug = "p",
                                    Title = "p",
                                    Description = "p",
                                    PageOrder = 1,
                                    Fields =
                                    [
                                        Field("chair", "text"),
                                        Field("sign", "dynamic-text-display"),
                                    ]
                                }
                            ]
                        }
                    ]
                }
            ]
        };

        var ids = FormTemplateAnswerFields.CollectAnswerFieldIds(template);

        Assert.Equal(["chair"], ids);
    }

    private static Field Field(string id, string type) =>
        new()
        {
            FieldId = id,
            Type = type,
            Order = 1,
            Label = new Label { Value = id },
            Content = type == "dynamic-text-display" ? "Hello" : null,
        };
}