namespace GovUK.Dfe.FlexForms.Application.Interfaces;

/// <summary>
/// Resolves a read-only field's <c>prefillValue</c> template (plain text and <c>{user.*}</c>/<c>{field.*}</c>
/// placeholders) on the server so modified POST requests cannot overwrite authoritative read-only values.
/// </summary>
public interface IReadOnlyFieldPrefillResolver
{
    string Resolve(string prefillTemplate, IReadOnlyDictionary<string, object> formData);
}
