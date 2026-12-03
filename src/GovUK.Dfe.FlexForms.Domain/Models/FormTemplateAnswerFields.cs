namespace GovUK.Dfe.FlexForms.Domain.Models;

/// <summary>
/// Questions in a template whose answers are stored and can be referenced from <c>dynamic-text-display</c> placeholders.
/// </summary>
public static class FormTemplateAnswerFields
{
  public static IReadOnlySet<string> CollectAnswerFieldIds(FormTemplate template)
  {
    var ids = new HashSet<string>(StringComparer.Ordinal);

    foreach (var task in template.TaskGroups?.SelectMany(group => group.Tasks ?? []) ?? [])
    {
      AddFromPages(task.Pages ?? [], ids);
      AddFromPages(task.Summary?.Flows?.SelectMany(flow => flow.Pages ?? []) ?? [], ids);
      AddFromPages(task.Summary?.DerivedFlows?.SelectMany(flow => flow.Pages ?? []) ?? [], ids);
    }

    return ids;
  }

  private static void AddFromPages(IEnumerable<Page> pages, ISet<string> ids)
  {
    foreach (var page in pages)
    {
      foreach (var field in page.Fields ?? [])
      {
        if (string.IsNullOrWhiteSpace(field.FieldId) || FormFieldTypes.IsDisplayOnly(field.Type))
        {
          continue;
        }

        ids.Add(field.FieldId);
      }
    }
  }
}