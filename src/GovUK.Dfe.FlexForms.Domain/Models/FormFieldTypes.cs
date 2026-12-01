namespace GovUK.Dfe.FlexForms.Domain.Models;

/// <summary>
/// Well-known field type names that need special handling outside the generic input pipeline.
/// </summary>
public static class FormFieldTypes
{
    /// <summary>
    /// Read-only block of Markdown text whose <c>{placeholders}</c> are filled in when the page is shown,
    /// for example the signed-in user's name and email. It never stores an answer.
    /// </summary>
    public const string DynamicTextDisplay = "dynamic-text-display";

    /// <summary>
    /// True for field types that only display content and never store an answer, so they are never required,
    /// never summarised as "Not answered", and never written to the catalogue as data.
    /// </summary>
    public static bool IsDisplayOnly(string? type) =>
        string.Equals(type?.Trim(), DynamicTextDisplay, StringComparison.OrdinalIgnoreCase);
}
