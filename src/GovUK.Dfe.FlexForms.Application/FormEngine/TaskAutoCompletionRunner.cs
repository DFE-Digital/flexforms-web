using GovUK.Dfe.FlexForms.Application.Interfaces;
using GovUK.Dfe.FlexForms.Domain.FormEngine;
using Microsoft.Extensions.Logging;
using DomainTask = GovUK.Dfe.FlexForms.Domain.Models.Task;

namespace GovUK.Dfe.FlexForms.Application.FormEngine;

/// <summary>
/// Re-evaluates task auto-completion after a form-engine use case has persisted data.
/// Failures are logged and never break the originating use case.
/// </summary>
public sealed class TaskAutoCompletionRunner(
    ITaskAutoCompletionService autoCompletion,
    IApplicationResponseService applicationResponseService,
    IConditionalLogicOrchestrator conditionalLogicOrchestrator,
    ILogger<TaskAutoCompletionRunner> logger)
{
    /// <summary>
    /// Evaluates the current task (or, when there is none, every task owning a saved field) and any linked derived tasks.
    /// </summary>
    /// <param name="savedFieldIds">Fields the operation changed; used to find linked and owning tasks.</param>
    /// <param name="includeUnsavedData">
    /// True only after a successful save, when <see cref="FormEngineWorkState.Data"/> has been persisted.
    /// On load it may hold session-only answers (for example uploads), which must not drive persisted status.
    /// </param>
    /// <returns>The new status of the current task, or null when unchanged or there is no current task.</returns>
    public async System.Threading.Tasks.Task<Domain.Models.TaskStatus?> RunAsync(
        FormEngineWorkState state,
        IEnumerable<string> savedFieldIds,
        CancellationToken cancellationToken,
        bool includeUnsavedData = true)
    {
        if (!state.ApplicationId.HasValue || state.Template == null)
            return null;

        var savedIds = savedFieldIds.ToHashSet(StringComparer.Ordinal);
        var tasks = state.CurrentTask is { } current
            ? [current]
            : FindTasksOwningFields(state.Template, savedIds);
        if (tasks.Count == 0)
            return null;

        var autoCompletingTasks = tasks.Where(t => t.IsAutoCompleteEnabled(state.Template)).ToList();
        var hasLinkedAutoCompleteTask = HasLinkedAutoCompletingTask(state.Template, savedIds);
        if (autoCompletingTasks.Count == 0 && !hasLinkedAutoCompleteTask)
            return null;

        try
        {
            var formData = new Dictionary<string, object>(state.FormData);
            foreach (var (key, value) in applicationResponseService.GetAccumulatedFormData())
                formData[key] = value;
            // On collection/derived routes state.Data is item-local; saved data already holds the item.
            var isItemRoute = FormRouteParser.IsCollectionFlow(state.CurrentPageId)
                              || FormRouteParser.IsDerivedFlow(state.CurrentPageId);
            if (includeUnsavedData && !isItemRoute)
            {
                foreach (var (key, value) in state.Data)
                    formData[key] = value;
            }

            // Visibility must describe exactly the answers being checked; cached state can be stale.
            var conditionalState = await conditionalLogicOrchestrator.ApplyConditionalLogicAsync(state.Template, formData);

            Domain.Models.TaskStatus? status = null;
            foreach (var task in autoCompletingTasks)
            {
                var visibility = new FormEngineVisibilityEvaluator(
                    state.Template,
                    conditionalState,
                    conditionalLogicOrchestrator,
                    state.CurrentPageId,
                    task.TaskId,
                    logger);

                var taskStatus = await autoCompletion.EvaluateAsync(
                    state.ApplicationId.Value,
                    task,
                    state.Template,
                    formData,
                    state.ApplicationStatus,
                    visibility,
                    cancellationToken);

                if (ReferenceEquals(task, state.CurrentTask))
                    status = taskStatus;
            }

            if (hasLinkedAutoCompleteTask)
            {
                await autoCompletion.EvaluateLinkedTasksAsync(
                    state.ApplicationId.Value,
                    state.Template,
                    formData,
                    savedIds,
                    state.ApplicationStatus,
                    linkedTask => new FormEngineVisibilityEvaluator(
                        state.Template,
                        conditionalState,
                        conditionalLogicOrchestrator,
                        string.Empty,
                        linkedTask.TaskId,
                        logger),
                    cancellationToken);
            }

            return status;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Task auto-completion failed for application {ApplicationId}", state.ApplicationId);
            return null;
        }
    }

    private static bool HasLinkedAutoCompletingTask(Domain.Models.FormTemplate template, IReadOnlySet<string> savedIds)
    {
        if (savedIds.Count == 0)
            return false;

        var triggeredConditionalRule = Services.TaskAutoCompletionService.AnyConditionalRuleTriggered(template, savedIds);
        return template.TaskGroups.SelectMany(g => g.Tasks).Any(task =>
            task.IsAutoCompleteEnabled(template)
            && (triggeredConditionalRule
                || task.Summary?.DerivedFlows?.Any(f => savedIds.Contains(f.SourceFieldId)) == true));
    }

    private static List<DomainTask> FindTasksOwningFields(Domain.Models.FormTemplate template, IReadOnlySet<string> fieldIds)
    {
        if (fieldIds.Count == 0)
            return [];

        return template.TaskGroups.SelectMany(g => g.Tasks).Where(task =>
            (task.Pages ?? []).SelectMany(p => p.Fields ?? []).Any(f => fieldIds.Contains(f.FieldId))
            || task.Summary?.Flows?.Any(f => fieldIds.Contains(f.FieldId)
                                             || f.Pages.SelectMany(p => p.Fields ?? []).Any(pf => fieldIds.Contains(pf.FieldId))) == true
            || task.Summary?.DerivedFlows?.Any(f => fieldIds.Contains(f.FieldId)
                                                    || f.Pages.SelectMany(p => p.Fields ?? []).Any(pf => fieldIds.Contains(pf.FieldId))) == true)
            .ToList();
    }
}
