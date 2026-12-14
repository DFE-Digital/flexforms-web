using System.Text.Json;
using GovUK.Dfe.CoreLibs.Contracts.ExternalApplications.Enums;
using GovUK.Dfe.CoreLibs.Contracts.ExternalApplications.Models.Request;
using GovUK.Dfe.CoreLibs.Contracts.ExternalApplications.Models.Response;
using GovUK.Dfe.FlexForms.Api.Client.Contracts;
using GovUK.Dfe.FlexForms.Application.Dashboard;
using GovUK.Dfe.FlexForms.Application.DisplayCopy;
using GovUK.Dfe.FlexForms.Application.Interfaces;
using GovUK.Dfe.FlexForms.Domain.Models;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Task = System.Threading.Tasks.Task;

namespace GovUK.Dfe.FlexForms.Application.Tests.Dashboard;

public class DashboardApplicationsServiceTests
{
    private readonly IApplicationsClient _applications = Substitute.For<IApplicationsClient>();
    private readonly IFormTemplateProvider _templates = Substitute.For<IFormTemplateProvider>();
    private readonly IContributorPatternService _contributors = Substitute.For<IContributorPatternService>();
    private readonly DashboardApplicationsService _service;

    public DashboardApplicationsServiceTests()
    {
        _service = new DashboardApplicationsService(
            _applications,
            _templates,
            _contributors,
            new TemplateCopyContext(),
            NullLogger<DashboardApplicationsService>.Instance,
            Substitute.For<IConditionalLogicOrchestrator>());
    }

    [Fact]
    public async Task ResolveColumnsAsync_ShouldReturnDefaults_WhenTemplateIdIsMissing()
    {
        var columns = await _service.ResolveColumnsAsync(null);

        Assert.Equal(DashboardColumnResolver.DefaultColumns, columns);
    }

    [Fact]
    public async Task ResolveColumnsAsync_ShouldResolveFromTemplate_WhenTemplateLoads()
    {
        var templateId = Guid.NewGuid();
        _templates.GetTemplateAsync(templateId.ToString(), Arg.Any<CancellationToken>())
            .Returns(new FormTemplate
            {
                TemplateId = templateId.ToString(),
                TemplateName = "Transfers",
                Description = "desc",
                TaskGroups = []
            });

        var columns = await _service.ResolveColumnsAsync(templateId);

        Assert.Equal(DashboardColumnResolver.DefaultColumns.Count, columns.Count);
    }

    [Fact]
    public async Task ListAsync_ShouldQueryMyApplications_WhenScopeIsMine()
    {
        var templateId = Guid.NewGuid();
        var app = new ApplicationDto
        {
            ApplicationId = Guid.NewGuid(),
            ApplicationReference = "REF-1",
            DateCreated = DateTime.UtcNow
        };
        _applications.GetMyApplicationsAsync(
                Arg.Any<Guid?>(),
                Arg.Any<bool?>(),
                Arg.Any<int?>(),
                Arg.Any<int?>(),
                Arg.Any<string>(),
                Arg.Any<DateTime?>(),
                Arg.Any<DateTime?>(),
                Arg.Any<DateTime?>(),
                Arg.Any<DateTime?>(),
                Arg.Any<ApplicationStatus?>(),
                Arg.Any<CancellationToken>())
            .Returns(new PagedResultOfApplicationDto
            {
                Items = [app],
                TotalPages = 2,
                PageNumber = 1,
                PageSize = 50,
                TotalCount = 2
            });

        var result = await _service.ListAsync(new DashboardApplicationListQuery
        {
            TemplateId = templateId,
            CurrentPage = 9,
            PageSize = 50,
            Scope = DashboardApplicationListScope.Mine
        });

        Assert.Equal(2, result.TotalPages);
        Assert.Equal(2, result.CurrentPage);
        Assert.Equal("REF-1", Assert.Single(result.Applications).ApplicationReference);
        await _applications.DidNotReceive().GetApplicationsByTemplateAsync(
            Arg.Any<Guid>(),
            Arg.Any<bool?>(),
            Arg.Any<int?>(),
            Arg.Any<int?>(),
            Arg.Any<string>(),
            Arg.Any<DateTime?>(),
            Arg.Any<DateTime?>(),
            Arg.Any<DateTime?>(),
            Arg.Any<DateTime?>(),
            Arg.Any<ApplicationStatus?>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ListAsync_ShouldQueryByTemplate_WhenScopeIsAllForTemplate()
    {
        var templateId = Guid.NewGuid();
        _applications.GetApplicationsByTemplateAsync(
                Arg.Any<Guid>(),
                Arg.Any<bool?>(),
                Arg.Any<int?>(),
                Arg.Any<int?>(),
                Arg.Any<string>(),
                Arg.Any<DateTime?>(),
                Arg.Any<DateTime?>(),
                Arg.Any<DateTime?>(),
                Arg.Any<DateTime?>(),
                Arg.Any<ApplicationStatus?>(),
                Arg.Any<CancellationToken>())
            .Returns(new PagedResultOfApplicationDto
            {
                Items = [],
                TotalPages = 1
            });

        var result = await _service.ListAsync(new DashboardApplicationListQuery
        {
            TemplateId = templateId,
            Scope = DashboardApplicationListScope.AllForTemplate
        });

        Assert.Empty(result.Applications);
        await _applications.Received(1).GetApplicationsByTemplateAsync(
            templateId,
            Arg.Any<bool?>(),
            Arg.Any<int?>(),
            Arg.Any<int?>(),
            Arg.Any<string>(),
            Arg.Any<DateTime?>(),
            Arg.Any<DateTime?>(),
            Arg.Any<DateTime?>(),
            Arg.Any<DateTime?>(),
            Arg.Any<ApplicationStatus?>(),
            Arg.Any<CancellationToken>());
    }

    private static ApplicationDto CreateCollectionApplication(
        Guid templateId, Guid versionId, string versionNumber, string schemaFieldId, string answer)
    {
        var schema = $$"""
            {
              "templateId": "{{templateId}}",
              "templateName": "Test",
              "description": "Test",
              "taskGroups": [{
                "groupId": "contacts-group",
                "groupName": "Contacts",
                "groupOrder": 1,
                "groupStatus": "NotStarted",
                "tasks": [{
                  "taskId": "contacts-task",
                  "taskName": "Contacts",
                  "taskOrder": 1,
                  "taskStatus": "NotStarted",
                  "summary": {
                    "mode": "multiCollectionFlow",
                    "flows": [{
                      "fieldId": "contacts",
                      "pages": [{
                        "pageId": "contacts-page",
                        "slug": "contacts",
                        "title": "Contacts",
                        "description": "",
                        "pageOrder": 1,
                        "fields": [{
                          "fieldId": "{{schemaFieldId}}",
                          "type": "text",
                          "label": { "value": "Contact name" },
                          "order": 1
                        }]
                      }]
                    }]
                  }
                }]
              }]
            }
            """;
        var responseBody = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["contacts"] = new
            {
                value = JsonSerializer.Serialize(new[]
                {
                    new Dictionary<string, object> { ["contactName"] = new { value = answer } }
                })
            }
        });
        return new ApplicationDto
        {
            ApplicationId = Guid.NewGuid(),
            ApplicationReference = $"REF-{versionNumber}",
            TemplateVersionId = versionId,
            TemplateSchema = new TemplateSchemaDto
            {
                TemplateId = templateId,
                TemplateVersionId = versionId,
                VersionNumber = versionNumber,
                JsonSchema = schema
            },
            LatestResponse = new ApplicationResponseDetailsDto { ResponseBody = responseBody }
        };
    }

    [Fact]
    public async Task ListAsync_ShouldUseEachApplicationsSavedTemplateVersionForCollectionAnswers()
    {
        var templateId = Guid.NewGuid();
        var firstVersionId = Guid.NewGuid();
        var secondVersionId = Guid.NewGuid();
        var apps = new[]
        {
            CreateCollectionApplication(templateId, firstVersionId, "1.0", "oldContactName", "Oak"),
            CreateCollectionApplication(templateId, secondVersionId, "2.0", "contactName", "Elm")
        };
        _applications.GetMyApplicationsAsync(
                Arg.Any<Guid?>(), Arg.Any<bool?>(), Arg.Any<int?>(), Arg.Any<int?>(), Arg.Any<string>(),
                Arg.Any<DateTime?>(), Arg.Any<DateTime?>(), Arg.Any<DateTime?>(), Arg.Any<DateTime?>(),
                Arg.Any<ApplicationStatus?>(), Arg.Any<CancellationToken>())
            .Returns(new PagedResultOfApplicationDto { Items = apps, TotalPages = 1 });

        var column = new DashboardColumn(
            "collection:contacts:1", "Contacts", DashboardColumnKind.Field, "contacts", 10)
        {
            CollectionTaskId = "contacts-task",
            CollectionFields = [new DashboardCollectionField("contactName", "contacts-page")]
        };
        var result = await _service.ListAsync(new DashboardApplicationListQuery
        {
            TemplateId = templateId,
            Scope = DashboardApplicationListScope.Mine,
            IncludeCustomColumns = true,
            Columns = [column]
        });

        var firstApplication = Assert.Single(
            result.Applications, app => app.Application.TemplateVersionId == firstVersionId);
        var secondApplication = Assert.Single(
            result.Applications, app => app.Application.TemplateVersionId == secondVersionId);
        Assert.Empty(firstApplication.CollectionColumnValues[column.Key]);
        Assert.Equal(["Elm"], secondApplication.CollectionColumnValues[column.Key]);
        await _applications.Received(1).GetMyApplicationsAsync(
            templateId, true, Arg.Any<int?>(), Arg.Any<int?>(), Arg.Any<string>(),
            Arg.Any<DateTime?>(), Arg.Any<DateTime?>(), Arg.Any<DateTime?>(), Arg.Any<DateTime?>(),
            Arg.Any<ApplicationStatus?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_ShouldReturnContributorsFlag_WhenPatternIsEnabled()
    {
        var templateId = Guid.NewGuid();
        var created = new ApplicationDto
        {
            ApplicationId = Guid.NewGuid(),
            ApplicationReference = "REF-9",
            Status = ApplicationStatus.InProgress
        };
        _applications.CreateApplicationAsync(Arg.Any<CreateApplicationRequest>(), Arg.Any<CancellationToken>())
            .Returns(created);
        _contributors.IsEnabledAsync(templateId.ToString(), Arg.Any<ApplicationDto?>(), Arg.Any<CancellationToken>())
            .Returns(true);

        var result = await _service.CreateAsync(templateId);

        Assert.Same(created, result.Application);
        Assert.True(result.ContributorsEnabled);
        await _applications.Received(1).CreateApplicationAsync(
            Arg.Is<CreateApplicationRequest>(r => r.TemplateId == templateId && r.InitialResponseBody == "{}"),
            Arg.Any<CancellationToken>());
    }
}
