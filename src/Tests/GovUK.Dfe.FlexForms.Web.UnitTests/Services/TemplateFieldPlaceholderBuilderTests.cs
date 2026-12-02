using GovUK.Dfe.FlexForms.Application.Interfaces;
using GovUK.Dfe.FlexForms.Domain.Models;
using GovUK.Dfe.FlexForms.Web.Services.DynamicContent;
using NSubstitute;
using TaskModel = GovUK.Dfe.FlexForms.Domain.Models.Task;

namespace GovUK.Dfe.FlexForms.Web.UnitTests.Services;

public class TemplateFieldPlaceholderBuilderTests
{
    [Fact]
    public void Build_uses_formatted_answers_for_field_placeholders()
    {
        var formatting = Substitute.For<IFieldFormattingService>();
        formatting.HasFieldValue("chair", Arg.Any<Dictionary<string, object>>()).Returns(true);
        formatting.GetFormattedFieldValue("chair", Arg.Any<Dictionary<string, object>>()).Returns("Prof A");
        var template = TemplateWithChairField();

        var values = new TemplateFieldPlaceholderBuilder(formatting).Build(
            template,
            new Dictionary<string, object> { ["chair"] = "Prof A" });

        Assert.Equal("Prof A", values[DynamicContentPlaceholders.FieldKey("chair")]);
    }

    [Fact]
    public void ToPlainTextForMarkdown_strips_line_break_markup()
    {
        var plain = TemplateFieldPlaceholderBuilder.ToPlainTextForMarkdown("One<br />Two");

        Assert.Equal("One\nTwo", plain);
    }

    private static FormTemplate TemplateWithChairField() =>
        new()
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
                                    Fields = [new Field { FieldId = "chair", Type = "text", Order = 1, Label = new Label { Value = "chair" } }],
                                }
                            ]
                        }
                    ]
                }
            ]
        };
}