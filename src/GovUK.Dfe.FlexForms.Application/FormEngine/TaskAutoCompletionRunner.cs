using GovUK.Dfe.FlexForms.Application.Interfaces;
using Microsoft.Extensions.Logging;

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
    public async System.Threading.Tasks.Task<Domain.Models.TaskStatus?> RunAsync(
        FormEngineWorkState state,
        IEnumerable<string> savedFieldIds,
        CancellationToken cancellationToken)
    {
        if (!state.ApplicationId.HasValue || state.Template == null || state.CurrentTask == null)
            return null;

        try
        {
            var formData = new Dictionary<string, object>(state.FormData);
            foreach (var (key, value) in applicationResponseService.GetAccumulatedFormData())
                formData[key] = value;
            foreach (var (key, value) in state.Data)
                formData[key] = value;

            var visibility = new FormEngineVisibilityEvaluator(
                state.Template,
                state.ConditionalState,
                conditionalLogicOrchestrator,
                state.CurrentPageId,
                state.TaskId,
                logger);

            var status = await autoCompletion.EvaluateAsync(
                state.ApplicationId.Value,
                state.CurrentTask,
                state.Template,
                formData,
                state.ApplicationStatus,
                visibility,
                cancellationToken);

            await autoCompletion.EvaluateLinkedTasksAsync(
                state.ApplicationId.Value,
                state.Template,
                formData,
                savedFieldIds,
                state.ApplicationStatus,
                visibility,
                cancellationToken);

            return status;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Task auto-completion failed for application {ApplicationId}", state.ApplicationId);
            return null;
        }
    }
}
