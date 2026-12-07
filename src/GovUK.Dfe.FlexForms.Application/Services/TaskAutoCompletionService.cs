using GovUK.Dfe.FlexForms.Application.FormEngine;
using GovUK.Dfe.FlexForms.Application.Interfaces;
using GovUK.Dfe.FlexForms.Domain.Models;
using Microsoft.Extensions.Logging;
using DomainTask = GovUK.Dfe.FlexForms.Domain.Models.Task;
using Task = System.Threading.Tasks.Task;

namespace GovUK.Dfe.FlexForms.Application.Services;

public sealed class TaskAutoCompletionService(
    IApplicationStateService applicationStateService,
    IFieldRequirementService fieldRequirementService,
    IDerivedCollectionFlowService derivedCollectionFlowService,
    ILogger<TaskAutoCompletionService> logger) : ITaskAutoCompletionService
{
    public bool IsAutoCompleteEnabled(DomainTask task, FormTemplate template) =>
        task.IsAutoCompleteEnabled(template);

    public async System.Threading.Tasks.Task<Domain.Models.TaskStatus?> EvaluateAsync(
        Guid applicationId,
        DomainTask task,
        FormTemplate template,
        Dictionary<string, object> formData,
        string? applicationStatus,
        FormEngineVisibilityEvaluator visibility,
        CancellationToken cancellationToken = default)
    {
        if (!IsAutoCompleteEnabled(task, template))
            return null;

        var isComplete = IsTaskComplete(task, template, formData, visibility);
        var currentStatus = applicationStateService.CalculateTaskStatus(
            task.TaskId, template, formData, applicationId, applicationStatus);

        var newStatus = TaskAutoCompletionPolicy.DecideStatus(isComplete, currentStatus, HasAnyTaskData(task, formData));
        if (newStatus is null)
            return null;

        await applicationStateService.SaveTaskStatusAsync(applicationId, task.TaskId, newStatus.Value);
        logger.LogInformation("Auto-completion moved task {TaskId} to {Status}", task.TaskId, newStatus.Value);
        return newStatus;
    }

    public async Task EvaluateLinkedTasksAsync(
        Guid applicationId,
        FormTemplate template,
        Dictionary<string, object> formData,
        IEnumerable<string> savedFieldIds,
        string? applicationStatus,
        FormEngineVisibilityEvaluator visibility,
        CancellationToken cancellationToken = default)
    {
        var savedIds = savedFieldIds.ToHashSet(StringComparer.Ordinal);
        if (savedIds.Count == 0)
            return;

        foreach (var task in template.TaskGroups.SelectMany(g => g.Tasks))
        {
            var linked = task.Summary?.DerivedFlows?.Any(f => savedIds.Contains(f.SourceFieldId)) == true;
            if (!linked)
                continue;

            await EvaluateAsync(applicationId, task, template, formData, applicationStatus, visibility, cancellationToken);
        }
    }

    private bool IsTaskComplete(
        DomainTask task,
        FormTemplate template,
        Dictionary<string, object> formData,
        FormEngineVisibilityEvaluator visibility)
    {
        var summary = task.Summary;
        var isDerived = summary?.Mode?.Equals("derivedCollectionFlow", StringComparison.OrdinalIgnoreCase) == true
                        && summary.DerivedFlows is { Count: > 0 };
        var isMulti = summary?.Mode?.Equals("multiCollectionFlow", StringComparison.OrdinalIgnoreCase) == true;

        var requiredFields = fieldRequirementService.GetRequiredFieldsForTask(task, template, visibility.IsFieldHidden);
        if (requiredFields.Count == 0 && !isDerived && !isMulti)
            return false;

        if (TaskCompletionCriteria.CollectErrors(task, template, formData, visibility, fieldRequirementService, logger).Count > 0)
            return false;

        return !isDerived || AllDerivedItemsSigned(summary!, formData);
    }

    private bool AllDerivedItemsSigned(TaskSummaryConfiguration summary, Dictionary<string, object> formData)
    {
        foreach (var derived in summary.DerivedFlows!)
        {
            var generated = derivedCollectionFlowService.GenerateItemsFromSourceField(derived.SourceFieldId, formData, derived);
            if (generated.Count == 0)
                return false;

            var statuses = derivedCollectionFlowService.GetItemStatuses(derived.FieldId, formData);
            if (generated.Any(i => !statuses.TryGetValue(i.Id, out var s)
                                   || !string.Equals(s, "Signed", StringComparison.OrdinalIgnoreCase)))
                return false;
        }

        return true;
    }

    private static bool HasAnyTaskData(DomainTask task, Dictionary<string, object> formData)
    {
        return task.Pages?
            .SelectMany(p => p.Fields ?? [])
            .Any(f => formData.TryGetValue(f.FieldId, out var v) && v != null && !string.IsNullOrWhiteSpace(v.ToString())) == true;
    }
}
