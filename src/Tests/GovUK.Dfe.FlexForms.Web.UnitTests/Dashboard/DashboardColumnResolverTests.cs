using GovUK.Dfe.FlexForms.Application.Dashboard;
using GovUK.Dfe.FlexForms.Domain.Models;

namespace GovUK.Dfe.FlexForms.Web.UnitTests.Dashboard;

public class DashboardColumnResolverTests
{
    [Fact]
    public void Resolve_WhenNoDashboard_ReturnsDefaultSystemColumns()
    {
        var template = CreateTemplate(dashboard: null);

        var columns = DashboardColumnResolver.Resolve(template);

        Assert.Equal(5, columns.Count);
        Assert.All(columns, c => Assert.Equal(DashboardColumnKind.System, c.Kind));
        Assert.Equal(
            [
                DashboardColumnResolver.SystemReference,
                DashboardColumnResolver.SystemDateStarted,
                DashboardColumnResolver.SystemDateSubmitted,
                DashboardColumnResolver.SystemStatus,
                DashboardColumnResolver.SystemAction
            ],
            columns.Select(c => c.Key));
    }

    [Fact]
    public void Resolve_WhenOnlyFieldColumns_MergesDefaultsAndRespectsOrder()
    {
        var template = CreateTemplate(new DashboardConfiguration
        {
            Columns =
            [
                new DashboardColumnDefinition
                {
                    FieldId = "incomingTrustName",
                    Header = "Trust name",
                    Order = 15
                }
            ]
        });

        var columns = DashboardColumnResolver.Resolve(template);

        Assert.Equal(6, columns.Count);
        Assert.Equal(DashboardColumnResolver.SystemReference, columns[0].Key);
        Assert.Equal("field:incomingTrustName", columns[1].Key);
        Assert.Equal("Trust name", columns[1].Header);
        Assert.Equal(DashboardColumnResolver.SystemDateStarted, columns[2].Key);
    }

    [Fact]
    public void Resolve_CapsCustomFieldColumnsAtThree()
    {
        var template = CreateTemplate(new DashboardConfiguration
        {
            Columns =
            [
                new DashboardColumnDefinition { FieldId = "a", Header = "A", Order = 1 },
                new DashboardColumnDefinition { FieldId = "b", Header = "B", Order = 2 },
                new DashboardColumnDefinition { FieldId = "c", Header = "C", Order = 3 },
                new DashboardColumnDefinition { FieldId = "d", Header = "D", Order = 4 }
            ]
        });

        var columns = DashboardColumnResolver.Resolve(template);

        Assert.Equal(3, columns.Count(c => c.Kind == DashboardColumnKind.Field));
        Assert.DoesNotContain(columns, c => c.FieldId == "d");
    }

    [Fact]
    public void Resolve_FullLayout_UsesConfiguredSystemAndFieldOrder()
    {
        var template = CreateTemplate(new DashboardConfiguration
        {
            Columns =
            [
                new DashboardColumnDefinition { Type = "system", Id = "reference", Order = 10 },
                new DashboardColumnDefinition
                {
                    Type = "field",
                    FieldId = "proposedTransferDate",
                    Header = "Proposed date",
                    Order = 20
                },
                new DashboardColumnDefinition { Type = "system", Id = "status", Order = 30 },
                new DashboardColumnDefinition { Type = "system", Id = "action", Order = 40 }
            ]
        });

        var columns = DashboardColumnResolver.Resolve(template);

        Assert.Equal(
            ["reference", "field:proposedTransferDate", "status", "action"],
            columns.Select(c => c.Key));
    }

    [Fact]
    public void Resolve_DuplicateFieldColumns_KeepsFirstAndDoesNotCountDuplicateTowardsCap()
    {
        var template = CreateTemplate(new DashboardConfiguration
        {
            Columns =
            [
                new DashboardColumnDefinition { FieldId = "dateVisited", Header = "Date visited", Order = 1 },
                new DashboardColumnDefinition { FieldId = " DateVisited ", Header = "Visit date", Order = 2 },
                new DashboardColumnDefinition { FieldId = "b", Header = "B", Order = 3 },
                new DashboardColumnDefinition { FieldId = "c", Header = "C", Order = 4 }
            ]
        });

        var columns = DashboardColumnResolver.Resolve(template);
        var fieldColumns = columns.Where(c => c.Kind == DashboardColumnKind.Field).ToList();

        Assert.Equal(["field:dateVisited", "field:b", "field:c"], fieldColumns.Select(c => c.Key));
        Assert.Equal("Date visited", fieldColumns[0].Header);
    }

    [Fact]
    public void Resolve_DuplicateSystemColumns_KeepsFirst()
    {
        var template = CreateTemplate(new DashboardConfiguration
        {
            Columns =
            [
                new DashboardColumnDefinition { Type = "system", Id = "reference", Header = "Ref", Order = 10 },
                new DashboardColumnDefinition { Type = "system", Id = "status", Order = 20 },
                new DashboardColumnDefinition { Type = "system", Id = "reference", Header = "Reference again", Order = 30 },
                new DashboardColumnDefinition { Type = "system", Id = "action", Order = 40 }
            ]
        });

        var columns = DashboardColumnResolver.Resolve(template);

        Assert.Equal(["reference", "status", "action"], columns.Select(c => c.Key));
        Assert.Equal("Ref", columns[0].Header);
    }

    [Fact]
    public void Resolve_LeadApplicantColumns_AreOptionalAndKeepDefaultHeaders()
    {
        var template = CreateTemplate(new DashboardConfiguration
        {
            Columns =
            [
                new DashboardColumnDefinition { Type = "system", Id = "reference", Order = 10 },
                new DashboardColumnDefinition { Type = "system", Id = "leadApplicantName", Order = 20 },
                new DashboardColumnDefinition { Type = "system", Id = "leadApplicantEmail", Header = "Email", Order = 30 },
                new DashboardColumnDefinition { Type = "system", Id = "action", Order = 40 }
            ]
        });

        var columns = DashboardColumnResolver.Resolve(template);

        Assert.Equal(
            [
                DashboardColumnResolver.SystemReference,
                DashboardColumnResolver.SystemLeadApplicantName,
                DashboardColumnResolver.SystemLeadApplicantEmail,
                DashboardColumnResolver.SystemAction
            ],
            columns.Select(c => c.Key));
        Assert.Equal("Lead applicant", columns[1].Header);
        Assert.Equal("Email", columns[2].Header);
        Assert.All(columns, c => Assert.Equal(DashboardColumnKind.System, c.Kind));
    }

    [Fact]
    public void Resolve_CollectionColumn_UsesOnlySelectedQuestionsFromMatchingFlow()
    {
        var template = CreateCollectionTemplate("CONTACTS",
            ["email", "NAME", "name", "intro", "unselectedFlowField", "missing", " "]);

        var column = Assert.Single(DashboardColumnResolver.Resolve(template),
            c => c.Kind == DashboardColumnKind.Field);

        Assert.Equal("contacts-task", column.CollectionTaskId);
        Assert.Equal("Contacts", column.Header);
        Assert.Equal(
            [new DashboardCollectionField("email", "contact-page"), new DashboardCollectionField("name", "contact-page")],
            column.CollectionFields);
    }

    [Theory]
    [InlineData("missing-flow", "name")]
    [InlineData("contacts", "missing-question")]
    [InlineData("contacts", "intro")]
    [InlineData("contacts", " ")]
    public void Resolve_CollectionColumn_SkipsUnresolvableSelections(string fieldId, string questionId)
    {
        var columns = DashboardColumnResolver.Resolve(CreateCollectionTemplate(fieldId, [questionId]));

        Assert.Equal(["reference", "action"], columns.Select(c => c.Key));
    }

    private static FormTemplate CreateCollectionTemplate(string fieldId, List<string> selectedFields)
    {
        var template = CreateTemplate(new DashboardConfiguration
        {
            Columns =
            [
                new() { Type = "system", Id = "reference" },
                new() { Type = "field", FieldId = fieldId, Header = "Contacts", CollectionFields = selectedFields }
            ]
        });
        template.TaskGroups =
        [
            new()
            {
                GroupId = "group", GroupName = "Group", GroupOrder = 1, GroupStatus = "NotStarted",
                Tasks =
                [
                    new()
                    {
                        TaskId = "contacts-task", TaskName = "Contacts", TaskOrder = 1, TaskStatusString = "NotStarted",
                        Summary = new()
                        {
                            Flows =
                            [
                                new() { FieldId = "other-list", Pages = [CreateCollectionPage("unselectedFlowField")] },
                                new() { FieldId = "contacts", Pages = [CreateCollectionPage("name", "email", "intro")] }
                            ]
                        }
                    }
                ]
            }
        ];
        return template;
    }

    private static Page CreateCollectionPage(params string[] ids) => new()
    {
        PageId = "contact-page", Slug = "contact", Title = "Contact", Description = "", PageOrder = 1,
        Fields = ids.Select((id, index) => new Field
        {
            FieldId = id,
            Type = id == "intro" ? FormFieldTypes.DynamicTextDisplay : "text",
            Label = new() { Value = id },
            Order = index + 1
        }).ToList()
    };

    private static FormTemplate CreateTemplate(DashboardConfiguration? dashboard) =>
        new()
        {
            TemplateId = "t1",
            TemplateName = "Test",
            Description = "Test",
            TaskGroups = [],
            Dashboard = dashboard
        };
}
