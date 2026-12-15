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
    public void Resolve_SupportsMultipleFieldIds_AndInfersFieldKind()
    {
        var template = CreateTemplate(new DashboardConfiguration
        {
            Columns =
            [
                new DashboardColumnDefinition { Type = "system", Id = "reference", Order = 10 },
                new DashboardColumnDefinition
                {
                    Header = "Organisation",
                    FieldIds =
                    [
                        "visitOrganisations.incomingTrustsSearch-field-flow",
                        "visitOrganisations.academiesSearch",
                        " visitOrganisations.academiesSearch ",
                        "visitOrganisations.organisation-other-type-field"
                    ],
                    Order = 20
                },
                new DashboardColumnDefinition { Type = "system", Id = "action", Order = 30 }
            ]
        });

        var columns = DashboardColumnResolver.Resolve(template);

        var orgCol = columns[1];
        Assert.Equal(DashboardColumnKind.Field, orgCol.Kind);
        Assert.Equal("Organisation", orgCol.Header);
        Assert.Equal("visitOrganisations.incomingTrustsSearch-field-flow", orgCol.FieldId);
        Assert.Equal(
            [
                "visitOrganisations.incomingTrustsSearch-field-flow",
                "visitOrganisations.academiesSearch",
                "visitOrganisations.organisation-other-type-field"
            ],
            orgCol.ResolvedFieldIds);
    }

    [Fact]
    public void DashboardColumn_ResolvedFieldIds_FallsBackToFieldId_OrEmpty()
    {
        var withSingle = new DashboardColumn("field:a", "A", DashboardColumnKind.Field, "a", 10);
        var withEmptyList = new DashboardColumn("field:a", "A", DashboardColumnKind.Field, "a", 10, FieldIds: []);
        var withNeither = new DashboardColumn("reference", "Reference", DashboardColumnKind.System, null, 10);
        var withBlank = new DashboardColumn("field:", "Blank", DashboardColumnKind.Field, "   ", 10);

        Assert.Equal(["a"], withSingle.ResolvedFieldIds);
        Assert.Equal(["a"], withEmptyList.ResolvedFieldIds);
        Assert.Empty(withNeither.ResolvedFieldIds);
        Assert.Empty(withBlank.ResolvedFieldIds);
    }

    [Fact]
    public void Resolve_IgnoresBlankEntriesInFieldIds_AndFallsBackToFieldId_WhenAllEntriesBlank()
    {
        var template = CreateTemplate(new DashboardConfiguration
        {
            Columns =
            [
                new DashboardColumnDefinition
                {
                    Header = "Filtered",
                    FieldIds = ["", "   ", "firstField", "  secondField  "],
                    Order = 10
                },
                new DashboardColumnDefinition
                {
                    Type = "field",
                    Header = "Fallback",
                    FieldIds = ["", "   "],
                    FieldId = "  fallbackField  ",
                    Order = 20
                },
                new DashboardColumnDefinition
                {
                    Type = "field",
                    Header = "Empty",
                    FieldIds = ["", "   "],
                    FieldId = "   ",
                    Order = 30
                },
                new DashboardColumnDefinition
                {
                    Header = "BlankFieldIdsNoType",
                    FieldIds = ["", "   "],
                    Order = 40
                }
            ]
        });

        var columns = DashboardColumnResolver.Resolve(template);
        var fieldColumns = columns.Where(c => c.Kind == DashboardColumnKind.Field).ToList();

        Assert.Equal(2, fieldColumns.Count);
        Assert.Equal("field:firstField|secondField", fieldColumns[0].Key);
        Assert.Equal(["firstField", "secondField"], fieldColumns[0].ResolvedFieldIds);
        Assert.Equal("field:fallbackField", fieldColumns[1].Key);
        Assert.Equal(["fallbackField"], fieldColumns[1].ResolvedFieldIds);
    }

    [Fact]
    public void Resolve_DeduplicatesIdenticalMultiFieldColumns()
    {
        var template = CreateTemplate(new DashboardConfiguration
        {
            Columns =
            [
                new DashboardColumnDefinition { Type = "system", Id = "reference", Order = 10 },
                new DashboardColumnDefinition { Header = "First", FieldIds = ["a", "b"], Order = 20 },
                new DashboardColumnDefinition { Header = "Duplicate", FieldIds = ["A", "B"], Order = 30 },
                new DashboardColumnDefinition { Type = "system", Id = "action", Order = 40 }
            ]
        });

        var columns = DashboardColumnResolver.Resolve(template);
        var fieldColumn = Assert.Single(columns, c => c.Kind == DashboardColumnKind.Field);

        Assert.Equal("First", fieldColumn.Header);
        Assert.Equal("field:a|b", fieldColumn.Key);
    }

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
