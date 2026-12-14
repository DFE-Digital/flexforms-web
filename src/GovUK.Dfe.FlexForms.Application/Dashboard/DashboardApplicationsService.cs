using System.Text.Json;
using GovUK.Dfe.CoreLibs.Contracts.ExternalApplications.Models.Request;
using GovUK.Dfe.FlexForms.Api.Client.Contracts;
using GovUK.Dfe.FlexForms.Application.DisplayCopy;
using GovUK.Dfe.FlexForms.Application.FormEngine;
using GovUK.Dfe.FlexForms.Application.Interfaces;
using GovUK.Dfe.FlexForms.Domain.Models;
using Microsoft.Extensions.Logging;
using Task = System.Threading.Tasks.Task;

namespace GovUK.Dfe.FlexForms.Application.Dashboard;

/// <summary>
/// Loads dashboard columns and lists or creates applications for the current template.
/// </summary>
public interface IDashboardApplications
{
    Task<IReadOnlyList<DashboardColumn>> ResolveColumnsAsync(
        Guid? templateId,
        CancellationToken cancellationToken = default);

    Task<DashboardApplicationListResult> ListAsync(
        DashboardApplicationListQuery query,
        CancellationToken cancellationToken = default);

    Task<DashboardCreateApplicationResult> CreateAsync(
        Guid templateId,
        CancellationToken cancellationToken = default);
}

public sealed class DashboardApplicationsService(
    IApplicationsClient applicationsClient,
    IFormTemplateProvider formTemplateProvider,
    IContributorPatternService contributorPatternService,
    ITemplateCopyContext templateCopyContext,
    ILogger<DashboardApplicationsService> logger,
    IConditionalLogicOrchestrator conditionalLogicOrchestrator) : IDashboardApplications
{
    public async Task<IReadOnlyList<DashboardColumn>> ResolveColumnsAsync(
        Guid? templateId,
        CancellationToken cancellationToken = default)
    {
        if (!templateId.HasValue)
            return DashboardColumnResolver.DefaultColumns;

        try
        {
            var template = await formTemplateProvider.GetTemplateAsync(templateId.Value.ToString(), cancellationToken);
            templateCopyContext.Use(template);
            return DashboardColumnResolver.Resolve(template);
        }
        catch (Exception ex)
        {
            logger.LogWarning(
                ex,
                "Failed to load dashboard columns from latest template {TemplateId}; using defaults",
                templateId);
            return DashboardColumnResolver.DefaultColumns;
        }
    }

    public async Task<DashboardApplicationListResult> ListAsync(
        DashboardApplicationListQuery query,
        CancellationToken cancellationToken = default)
    {
        var includeSchema = query.IncludeCustomColumns && query.Columns.Any(c => c.CollectionTaskId is not null);
        var result = query.Scope == DashboardApplicationListScope.AllForTemplate
            ? await applicationsClient.GetApplicationsByTemplateAsync(
                templateId: query.TemplateId,
                includeSchema: includeSchema ? true : null,
                pageNumber: query.CurrentPage,
                pageSize: query.PageSize,
                applicationReference: string.IsNullOrWhiteSpace(query.SearchReference) ? null : query.SearchReference,
                dateStartedFrom: query.DateStartedFrom,
                dateStartedTo: query.DateStartedTo,
                dateSubmittedFrom: query.DateSubmittedFrom,
                dateSubmittedTo: query.DateSubmittedTo,
                status: query.Status,
                cancellationToken: cancellationToken)
            : await applicationsClient.GetMyApplicationsAsync(
                templateId: query.TemplateId,
                includeSchema: includeSchema ? true : null,
                pageNumber: query.CurrentPage,
                pageSize: query.PageSize,
                applicationReference: string.IsNullOrWhiteSpace(query.SearchReference) ? null : query.SearchReference,
                dateStartedFrom: query.DateStartedFrom,
                dateStartedTo: query.DateStartedTo,
                dateSubmittedFrom: query.DateSubmittedFrom,
                dateSubmittedTo: query.DateSubmittedTo,
                status: query.Status,
                cancellationToken: cancellationToken);

        var totalPages = result.TotalPages;
        var currentPage = Math.Clamp(query.CurrentPage, 1, Math.Max(1, totalPages));
        var fieldColumns = query.IncludeCustomColumns
            ? query.Columns
                .Where(c => c.Kind == DashboardColumnKind.Field)
                .DistinctBy(c => c.Key, StringComparer.OrdinalIgnoreCase)
                .ToList()
            : [];

        var templatesByVersion = new Dictionary<Guid, FormTemplate>();
        var applications = result.Items
            .Select(app =>
            {
                IReadOnlyDictionary<string, string> customValues =
                    new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                var collectionValues = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);

                if (fieldColumns.Count > 0)
                {
                    var formData = DashboardAnswerReader.ParseFormData(app.LatestResponse?.ResponseBody);
                    FormTemplate? version = null;
                    if (includeSchema && !string.IsNullOrWhiteSpace(app.TemplateSchema?.JsonSchema))
                    {
                        if (app.TemplateVersionId != Guid.Empty
                            && templatesByVersion.TryGetValue(app.TemplateVersionId, out var cachedVersion))
                        {
                            version = cachedVersion;
                        }
                        else
                        {
                            try
                            {
                                version = JsonSerializer.Deserialize<FormTemplate>(app.TemplateSchema.JsonSchema);
                                if (version is not null && app.TemplateVersionId != Guid.Empty)
                                    templatesByVersion[app.TemplateVersionId] = version;
                            }
                            catch (JsonException ex)
                            {
                                logger.LogWarning(ex, "Unable to read dashboard template version {TemplateVersionId}", app.TemplateVersionId);
                            }
                        }
                    }
                    customValues = fieldColumns.Where(c => c.CollectionTaskId is null).ToDictionary(
                        c => c.Key,
                        c => DashboardAnswerReader.GetDisplayValue(c.FieldId!, formData),
                        StringComparer.OrdinalIgnoreCase);

                    foreach (var column in fieldColumns.Where(c => c.CollectionTaskId is not null))
                        collectionValues[column.Key] = GetCollectionValues(column, formData, version);
                }

                return new ApplicationWithCalculatedStatus
                {
                    Application = app,
                    CalculatedStatus = DashboardApplicationStatusCalculator.GetCalculatedStatus(
                        app,
                        query.CustomStatuses,
                        logger),
                    CustomColumnValues = customValues,
                    CollectionColumnValues = collectionValues
                };
            })
            .OrderByDescending(a => a.DateCreated)
            .ToList();

        return new DashboardApplicationListResult
        {
            Applications = applications,
            TotalPages = totalPages,
            CurrentPage = currentPage
        };
    }

    private IReadOnlyList<string> GetCollectionValues(
        DashboardColumn column, IReadOnlyDictionary<string, object> formData, FormTemplate? template)
    {
        if (template is null)
            return [];

        var collection = template.TaskGroups.SelectMany(group => group.Tasks)
            .SelectMany(task => (task.Summary?.Flows ?? []).Select(flow => (task.TaskId, Flow: flow)))
            .FirstOrDefault(entry => string.Equals(entry.Flow.FieldId, column.FieldId, StringComparison.OrdinalIgnoreCase));
        if (collection.Flow is null)
            return [];

        var availableFields = collection.Flow.Pages
            .SelectMany(page => page.Fields.Select(field => new DashboardCollectionField(field.FieldId, page.PageId)))
            .DistinctBy(field => field.FieldId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(field => field.FieldId, StringComparer.OrdinalIgnoreCase);
        var fields = new List<DashboardCollectionField>();
        foreach (var selected in column.CollectionFields)
        {
            if (availableFields.TryGetValue(selected.FieldId, out var field))
                fields.Add(field);
        }

        var visibility = new FormEngineVisibilityEvaluator(
            template, null, conditionalLogicOrchestrator, string.Empty, collection.TaskId, logger);
        var values = new List<string>();
        foreach (var item in DashboardAnswerReader.GetCollectionItems(column.FieldId!, formData))
        {
            var evaluationData = new Dictionary<string, object>(formData, StringComparer.OrdinalIgnoreCase);
            foreach (var answer in item)
                evaluationData[answer.Key] = answer.Value;

            visibility.EnsureItemFieldVisibility(evaluationData, fields.Select(field => field.FieldId));
            foreach (var field in fields)
            {
                if (visibility.IsFieldHiddenForItem(field.FieldId, evaluationData)
                    || visibility.IsPageHiddenForItem(field.PageId, evaluationData))
                    continue;

                var value = DashboardAnswerReader.GetDisplayValue(field.FieldId, item);
                if (!string.IsNullOrWhiteSpace(value))
                    values.Add(value);
            }
        }

        return values;
    }

    public async Task<DashboardCreateApplicationResult> CreateAsync(
        Guid templateId,
        CancellationToken cancellationToken = default)
    {
        var response = await applicationsClient.CreateApplicationAsync(
            new CreateApplicationRequest
            {
                InitialResponseBody = "{}",
                TemplateId = templateId
            },
            cancellationToken);

        var contributorsEnabled = await contributorPatternService.IsEnabledAsync(
            templateId.ToString(),
            cancellationToken: cancellationToken);

        return new DashboardCreateApplicationResult
        {
            Application = response,
            ContributorsEnabled = contributorsEnabled
        };
    }
}
