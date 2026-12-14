using GovUK.Dfe.FlexForms.Domain.FormEngine;

namespace GovUK.Dfe.FlexForms.Application.FormEngine;

/// <summary>
/// Decorates the form-engine save/remove/delete use cases so a successful operation
/// re-evaluates task auto-completion.
/// </summary>
public sealed class AutoCompletingSaveFormPage(ISaveFormPage inner, TaskAutoCompletionRunner runner) : ISaveFormPage
{
    public async System.Threading.Tasks.Task<FormEngineOutcome> ExecuteAsync(
        FormEngineWorkState state,
        IReadOnlyDictionary<string, IReadOnlyList<string>> postedFields,
        string? isTaskCompletedValue,
        CancellationToken cancellationToken = default)
    {
        var outcome = await inner.ExecuteAsync(state, postedFields, isTaskCompletedValue, cancellationToken);
        if (outcome.Errors.Count == 0)
            await runner.RunAsync(state, SavedFieldIds(state), cancellationToken);
        return outcome;
    }

    // Collection pages save into the collection field, which is what derived flows link to.
    private static List<string> SavedFieldIds(FormEngineWorkState state)
    {
        var savedFieldIds = state.Data.Keys.ToList();
        if (FormRouteParser.TryParseCollectionFlow(state.CurrentPageId, out var route)
            && FormStepPolicy.GetCollectionFlowFieldId(state.CurrentTask, route.FlowId) is { Length: > 0 } collectionFieldId)
        {
            savedFieldIds.Add(collectionFieldId);
        }

        return savedFieldIds;
    }
}

public sealed class AutoCompletingRemoveCollectionItem(IRemoveCollectionItem inner, TaskAutoCompletionRunner runner) : IRemoveCollectionItem
{
    public async System.Threading.Tasks.Task<FormEngineOutcome> ExecuteAsync(
        FormEngineWorkState state,
        string fieldId,
        string itemId,
        string? flowId,
        bool confirmed,
        CancellationToken cancellationToken = default)
    {
        var outcome = await inner.ExecuteAsync(state, fieldId, itemId, flowId, confirmed, cancellationToken);
        if (confirmed && outcome.Errors.Count == 0)
            await runner.RunAsync(state, [fieldId], cancellationToken, includeUnsavedData: false);
        return outcome;
    }
}

public sealed class AutoCompletingDeleteFormFile(IDeleteFormFile inner, TaskAutoCompletionRunner runner) : IDeleteFormFile
{
    public async System.Threading.Tasks.Task<FormEngineOutcome> ExecuteAsync(
        FormEngineWorkState state,
        DeleteFormFileRequest request,
        CancellationToken cancellationToken = default)
    {
        var outcome = await inner.ExecuteAsync(state, request, cancellationToken);
        if (request.Confirmed && outcome.Errors.Count == 0)
        {
            state.ApplicationId ??= request.ApplicationId;
            await runner.RunAsync(state, [request.FieldId], cancellationToken, includeUnsavedData: false);
        }
        return outcome;
    }
}
