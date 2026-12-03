namespace GovUK.Dfe.FlexForms.Domain.Models;

public static class FormFieldTypes
{
    public const string DynamicTextDisplay = "dynamic-text-display";

    public static bool IsDisplayOnly(string? type) =>
        string.Equals(type?.Trim(), DynamicTextDisplay, StringComparison.OrdinalIgnoreCase);
}