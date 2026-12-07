using GovUK.Dfe.FlexForms.Application.FormEngine;
using GovUK.Dfe.FlexForms.Domain.Models;
using DomainTask = GovUK.Dfe.FlexForms.Domain.Models.Task;
using Task = System.Threading.Tasks.Task;

namespace GovUK.Dfe.FlexForms.Application.Interfaces;

/// <summary>
/// Marks tasks as completed (or reverts them) when all required fields have been answered
/// </summary>
public interface ITaskAutoCompletionService
{
    /// <summary>
    /// Returns true when the task is configured to auto-complete (task override, then template default)
    /// </summary>
    bool IsAutoCompleteEnabled(DomainTask task, FormTemplate template);

    /// <summary>
    /// Evaluates the task and persists Completed or the calculated incomplete status when it changes.
    /// Returns the new status, or null when unchanged.
    /// </summary>
    System.Threading.Tasks.Task<Domain.Models.TaskStatus?> EvaluateAsync(
        Guid applicationId,
        DomainTask task,
        FormTemplate template,
        Dictionary<string, object> formData,
        string? applicationStatus,
        FormEngineVisibilityEvaluator visibility,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Re-evaluates every auto-complete task whose derived flow is sourced from one of the given fields
    /// </summary>
    Task EvaluateLinkedTasksAsync(
        Guid applicationId,
        FormTemplate template,
        Dictionary<string, object> formData,
        IEnumerable<string> savedFieldIds,
        string? applicationStatus,
        FormEngineVisibilityEvaluator visibility,
        CancellationToken cancellationToken = default);
}
