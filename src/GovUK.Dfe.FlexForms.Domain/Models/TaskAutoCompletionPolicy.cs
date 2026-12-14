namespace GovUK.Dfe.FlexForms.Domain.Models;

/// <summary>
/// Pure domain rule describing how a task status changes when auto-completion is evaluated.
/// </summary>
public static class TaskAutoCompletionPolicy
{
    /// <summary>
    /// Returns the status the task should move to, or null when no change is needed.
    /// </summary>
    public static TaskStatus? DecideStatus(bool criteriaMet, TaskStatus current, bool hasData)
    {
        if (criteriaMet)
            return current == TaskStatus.Completed ? null : TaskStatus.Completed;

        if (current != TaskStatus.Completed)
            return null;

        return hasData ? TaskStatus.InProgress : TaskStatus.NotStarted;
    }
}
