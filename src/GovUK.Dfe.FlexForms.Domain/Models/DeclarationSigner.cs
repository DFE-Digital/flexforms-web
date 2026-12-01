namespace GovUK.Dfe.FlexForms.Domain.Models;

/// <summary>
/// Stores who signed a derived-collection declaration, so the summary can show it later.
/// The details are captured at signing time, not read from the current viewer.
/// </summary>
public static class DeclarationSigner
{
    public const string NameKey = "signedByName";
    public const string EmailKey = "signedByEmail";

    /// <summary>
    /// Returns a copy of <paramref name="declarationData"/> with the signer details set. Any previous signer
    /// details are removed first, so a declaration never keeps a signer from an earlier signing.
    /// </summary>
    public static Dictionary<string, object> WithSigner(
        IReadOnlyDictionary<string, object> declarationData,
        string? fullName,
        string? email)
    {
        var result = new Dictionary<string, object>(declarationData);
        result.Remove(NameKey);
        result.Remove(EmailKey);

        if (!string.IsNullOrWhiteSpace(fullName))
        {
            result[NameKey] = fullName.Trim();
        }

        if (!string.IsNullOrWhiteSpace(email))
        {
            result[EmailKey] = email.Trim();
        }

        return result;
    }

    /// <summary>
    /// The stored signer name, or null when the declaration was signed before signer details were recorded.
    /// </summary>
    public static string? GetName(IReadOnlyDictionary<string, object> declarationData) =>
        GetValue(declarationData, NameKey);

    /// <summary>
    /// The stored signer email, or null when the declaration was signed before signer details were recorded.
    /// </summary>
    public static string? GetEmail(IReadOnlyDictionary<string, object> declarationData) =>
        GetValue(declarationData, EmailKey);

    private static string? GetValue(IReadOnlyDictionary<string, object> declarationData, string key) =>
        declarationData.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value?.ToString())
            ? value!.ToString()!.Trim()
            : null;
}
