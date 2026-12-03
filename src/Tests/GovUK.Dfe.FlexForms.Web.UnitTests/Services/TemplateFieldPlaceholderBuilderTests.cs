using System.Text.Json;
using GovUK.Dfe.FlexForms.Application.Interfaces;
using GovUK.Dfe.FlexForms.Domain.Models;
using GovUK.Dfe.FlexForms.Infrastructure.Services;
using GovUK.Dfe.FlexForms.Web.Services.DynamicContent;
using NSubstitute;
using TaskModel = GovUK.Dfe.FlexForms.Domain.Models.Task;

namespace GovUK.Dfe.FlexForms.Web.UnitTests.Services;

public class TemplateFieldPlaceholderBuilderTests
{
    private static TemplateFieldPlaceholderBuilder CreateBuilder(
        IFieldFormattingService formatting,
        IDerivedCollectionFlowService? derived = null) =>
        new(formatting, derived ?? Substitute.For<IDerivedCollectionFlowService>());

    [Fact]
    public void Build_uses_formatted_answers_for_field_placeholders()
    {
        var formatting = Substitute.For<IFieldFormattingService>();
        formatting.HasFieldValue("chair", Arg.Any<Dictionary<string, object>>()).Returns(true);
        formatting.GetFormattedFieldValue("chair", Arg.Any<Dictionary<string, object>>()).Returns("Prof A");
        var template = TemplateWithChairField();

        var values = CreateBuilder(formatting).Build(
            template,
            new Dictionary<string, object> { ["chair"] = "Prof A" });

        Assert.Equal("Prof A", values[DynamicContentPlaceholders.FieldKey("chair")]);
    }

    [Fact]
    public void Build_reads_answers_stored_inside_collection_item_lists()
    {
        var formatting = new FieldFormattingService(Substitute.For<IComplexFieldConfigurationService>());
        var template = TemplateWithCollectionRoleField();
        var items = JsonSerializer.Serialize(new[]
        {
            new Dictionary<string, object> { ["id"] = "i1", ["role"] = "Lead" },
            new Dictionary<string, object> { ["id"] = "i2", ["role"] = "Member" }
        });
        var formData = new Dictionary<string, object> { ["memberList"] = items };

        var values = CreateBuilder(formatting).Build(template, formData);

        Assert.Equal("Lead, Member", values[DynamicContentPlaceholders.FieldKey("role")]);
    }

    [Fact]
    public void Build_does_not_mutate_the_callers_form_data_when_aggregating_collections()
    {
        var formatting = new FieldFormattingService(Substitute.For<IComplexFieldConfigurationService>());
        var template = TemplateWithCollectionRoleField();
        var items = JsonSerializer.Serialize(new[] { new Dictionary<string, object> { ["id"] = "i1", ["role"] = "Lead" } });
        var formData = new Dictionary<string, object> { ["memberList"] = items };

        _ = CreateBuilder(formatting).Build(template, formData);

        Assert.False(formData.ContainsKey("role"));
    }

    [Fact]
    public void Build_does_not_aggregate_collection_values_when_root_key_exists_even_if_empty()
    {
        var formatting = new FieldFormattingService(Substitute.For<IComplexFieldConfigurationService>());
        var template = TemplateWithCollectionRoleField();
        var items = JsonSerializer.Serialize(new[] { new Dictionary<string, object> { ["id"] = "i1", ["role"] = "Lead" } });
        var formData = new Dictionary<string, object>
        {
            ["memberList"] = items,
            ["role"] = string.Empty
        };

        var values = CreateBuilder(formatting).Build(template, formData);

        Assert.DoesNotContain(DynamicContentPlaceholders.FieldKey("role"), values.Keys);
    }

    [Fact]
    public void Build_reads_answers_from_derived_flow_declaration_json()
    {
        var formatting = new FieldFormattingService(Substitute.For<IComplexFieldConfigurationService>());
        var derived = Substitute.For<IDerivedCollectionFlowService>();
        var template = TemplateWithDerivedChairField();
        var formData = new Dictionary<string, object>
        {
            ["orgs"] = "[]",
            ["decls_data_d1"] = JsonSerializer.Serialize(new Dictionary<string, object> { ["chair"] = "Jane" })
        };
        derived.GenerateItemsFromSourceField(
                Arg.Any<string>(),
                Arg.Any<Dictionary<string, object>>(),
                Arg.Any<DerivedCollectionFlowConfiguration>())
            .Returns([new DerivedCollectionItem { Id = "d1", DisplayName = "Trust A" }]);
        derived.GetItemDeclarationData("decls", "d1", Arg.Any<Dictionary<string, object>>())
            .Returns(new Dictionary<string, object> { ["chair"] = "Jane" });

        var values = CreateBuilder(formatting, derived).Build(template, formData);

        Assert.Equal("Jane", values[DynamicContentPlaceholders.FieldKey("chair")]);
    }

    [Fact]
    public void Build_preserves_angle_brackets_in_aggregated_collection_answers()
    {
        var formatting = new FieldFormattingService(Substitute.For<IComplexFieldConfigurationService>());
        var template = TemplateWithCollectionRoleField();
        var items = JsonSerializer.Serialize(new[]
        {
            new Dictionary<string, object> { ["id"] = "i1", ["role"] = "&lt;portal&gt;" }
        });
        var formData = new Dictionary<string, object> { ["memberList"] = items };

        var values = CreateBuilder(formatting).Build(template, formData);

        Assert.Equal("<portal>", values[DynamicContentPlaceholders.FieldKey("role")]);
    }

    [Fact]
    public void ToPlainTextForMarkdown_strips_line_break_markup()
    {
        var plain = TemplateFieldPlaceholderBuilder.ToPlainTextForMarkdown("One<br />Two");

        Assert.Equal("One\nTwo", plain);
    }

    private static FormTemplate TemplateWithCollectionRoleField() =>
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
                            Pages = null,
                            Summary = new TaskSummaryConfiguration
                            {
                                Mode = "multiCollectionFlow",
                                Flows =
                                [
                                    new MultiCollectionFlowConfiguration
                                    {
                                        FlowId = "members",
                                        FieldId = "memberList",
                                        Pages =
                                        [
                                            new Page
                                            {
                                                PageId = "p",
                                                Slug = "p",
                                                Title = "p",
                                                Description = "p",
                                                PageOrder = 1,
                                                Fields = [new Field { FieldId = "role", Type = "text", Order = 1, Label = new Label { Value = "Role" } }],
                                            }
                                        ]
                                    }
                                ]
                            }
                        }
                    ]
                }
            ]
        };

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

    private static FormTemplate TemplateWithDerivedChairField() =>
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
                            Pages = null,
                            Summary = new TaskSummaryConfiguration
                            {
                                Mode = "derivedCollectionFlow",
                                DerivedFlows =
                                [
                                    new DerivedCollectionFlowConfiguration
                                    {
                                        FlowId = "decl",
                                        FieldId = "decls",
                                        SourceFieldId = "orgs",
                                        SourceType = "collection",
                                        Pages =
                                        [
                                            new Page
                                            {
                                                PageId = "p",
                                                Slug = "p",
                                                Title = "p",
                                                Description = "p",
                                                PageOrder = 1,
                                                Fields = [new Field { FieldId = "chair", Type = "text", Order = 1, Label = new Label { Value = "Chair" } }],
                                            }
                                        ]
                                    }
                                ]
                            }
                        }
                    ]
                }
            ]
        };
}