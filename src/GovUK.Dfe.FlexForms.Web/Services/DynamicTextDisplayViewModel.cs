namespace GovUK.Dfe.FlexForms.Web.Services;

/// <summary>
/// The sanitised HTML shown by a <c>dynamic-text-display</c> field once its placeholders are filled in.
/// </summary>
public sealed record DynamicTextDisplayViewModel(string FieldId, string Html);
