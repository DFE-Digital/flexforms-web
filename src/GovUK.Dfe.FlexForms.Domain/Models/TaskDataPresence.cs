namespace GovUK.Dfe.FlexForms.Domain.Models;

/// <summary>
/// Pure domain rule deciding whether a task holds any answers.
/// Page and collection fields match their exact IDs; only derived-flow fields own prefixed keys
/// (for example <c>{fieldId}_status_{itemId}</c>). Blank, <c>[]</c> and <c>{}</c> values don't count.
/// </summary>
public static class TaskDataPresence
{
    public static bool HasAnyData(Task task, IReadOnlyDictionary<string, object> formData)
    {
        var exactIds = (task.Pages ?? []).SelectMany(p => p.Fields ?? []).Select(f => f.FieldId)
            .Concat(task.Summary?.Flows?.Select(f => f.FieldId) ?? [])
            .Concat(task.Summary?.DerivedFlows?.Select(f => f.FieldId) ?? [])
            .Where(id => !string.IsNullOrEmpty(id))
            .ToHashSet(StringComparer.Ordinal);
        var derivedPrefixes = task.Summary?.DerivedFlows?
            .Select(f => f.FieldId)
            .Where(id => !string.IsNullOrEmpty(id))
            .Select(id => id + "_")
            .ToList() ?? [];

        return formData.Any(kv =>
            HasValue(kv.Value)
            && (exactIds.Contains(kv.Key)
                || derivedPrefixes.Any(prefix => kv.Key.StartsWith(prefix, StringComparison.Ordinal))));
    }

    public static bool HasValue(object? value)
    {
        var text = value?.ToString()?.Trim();
        return !string.IsNullOrEmpty(text) && text != "[]" && text != "{}";
    }
}
