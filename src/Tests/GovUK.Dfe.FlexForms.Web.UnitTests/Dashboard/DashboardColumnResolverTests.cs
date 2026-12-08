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
    public void Resolve_OrganisationNamesColumn_WithCompleteBinding_KeepsBindingAndDefaultHeader()
    {
        var binding = CreateBinding();
        var template = CreateOrganisationNamesTemplate(binding);

        var columns = DashboardColumnResolver.Resolve(template);

        var column = Assert.Single(columns, c => c.Key == DashboardColumnResolver.SystemOrganisationNames);
        Assert.Equal(DashboardColumnKind.System, column.Kind);
        Assert.Equal("Organisation names", column.Header);
        Assert.Same(binding, column.OrganisationNames);
    }

    [Fact]
    public void Resolve_OrganisationNamesColumn_UsesConfiguredHeader()
    {
        var template = CreateOrganisationNamesTemplate(CreateBinding(), header: "Schools and trusts");

        var columns = DashboardColumnResolver.Resolve(template);

        Assert.Equal("Schools and trusts", columns.Single(c => c.Key == DashboardColumnResolver.SystemOrganisationNames).Header);
    }

    [Fact]
    public void Resolve_OrganisationNamesColumn_WithoutBinding_IsSkipped()
    {
        var template = CreateOrganisationNamesTemplate(null);

        var columns = DashboardColumnResolver.Resolve(template);

        Assert.DoesNotContain(columns, c => c.Key == DashboardColumnResolver.SystemOrganisationNames);
        Assert.Equal(
            [DashboardColumnResolver.SystemReference, DashboardColumnResolver.SystemAction],
            columns.Select(c => c.Key));
    }

    [Theory]
    [InlineData("", "type", true)]
    [InlineData("   ", "type", true)]
    [InlineData("organisations", "", true)]
    [InlineData("organisations", "   ", true)]
    [InlineData("organisations", "type", false)]
    public void Resolve_OrganisationNamesColumn_WithInvalidBinding_IsSkipped(
        string collectionFieldId,
        string typeFieldId,
        bool hasMappings)
    {
        var binding = CreateBinding();
        binding.CollectionFieldId = collectionFieldId;
        binding.TypeFieldId = typeFieldId;
        if (!hasMappings)
            binding.NamePathsByType = new Dictionary<string, string>();

        var columns = DashboardColumnResolver.Resolve(CreateOrganisationNamesTemplate(binding));

        Assert.DoesNotContain(columns, c => c.Key == DashboardColumnResolver.SystemOrganisationNames);
    }

    [Fact]
    public void Resolve_OrganisationNamesColumn_WithNullMappings_IsSkipped()
    {
        var binding = CreateBinding();
        binding.NamePathsByType = null!;

        var columns = DashboardColumnResolver.Resolve(CreateOrganisationNamesTemplate(binding));

        Assert.DoesNotContain(columns, c => c.Key == DashboardColumnResolver.SystemOrganisationNames);
    }

    [Fact]
    public void Resolve_OtherSystemColumns_DoNotCarryOrganisationNamesBinding()
    {
        var template = CreateOrganisationNamesTemplate(CreateBinding());

        var columns = DashboardColumnResolver.Resolve(template);

        Assert.All(
            columns.Where(c => c.Key != DashboardColumnResolver.SystemOrganisationNames),
            c => Assert.Null(c.OrganisationNames));
    }

    private static OrganisationNamesBinding CreateBinding() =>
        new()
        {
            CollectionFieldId = "organisations",
            TypeFieldId = "type",
            NamePathsByType = new Dictionary<string, string>
            {
                ["school"] = "school.name",
                ["trust"] = "trust.name"
            }
        };

    private static FormTemplate CreateOrganisationNamesTemplate(
        OrganisationNamesBinding? binding,
        string? header = null) =>
        new()
        {
            TemplateId = "t1",
            TemplateName = "Test",
            Description = "Test",
            TaskGroups = [],
            Dashboard = new DashboardConfiguration
            {
                Columns =
                [
                    new DashboardColumnDefinition { Type = "system", Id = "reference", Order = 10 },
                    new DashboardColumnDefinition { Type = "system", Id = "organisationNames", Header = header, Order = 20 },
                    new DashboardColumnDefinition { Type = "system", Id = "action", Order = 30 }
                ]
            },
            OrganisationNames = binding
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
