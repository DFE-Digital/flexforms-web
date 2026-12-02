using System.Text.RegularExpressions;

namespace GovUK.Dfe.FlexForms.Domain.Models;

/// <summary>
/// A value that template authors can put in <c>{braces}</c> inside a <c>dynamic-text-display</c> field.
/// </summary>
public sealed record DynamicPlaceholder(string Key, string Description);

/// <summary>
/// Placeholder keys for <c>dynamic-text-display</c> content. Template answers use <see cref="FieldKey"/> and
/// are validated against the template's questions. Session values use the <c>user.</c> prefix and are supplied
/// at render time by the host; those are not listed or whitelisted here.
/// </summary>
public static class DynamicContentPlaceholders
{
    public const string UserKeyPrefix = "user.";
    public const string FieldKeyPrefix = "field.";

    /// <summary>Authoring UIs derive placeholders from the template; there is no fixed catalogue of field ids.</summary>
    public static IReadOnlyList<DynamicPlaceholder> All { get; } = [];

    public static string FieldKey(string fieldId) => FieldKeyPrefix + fieldId;

    public static bool TryGetFieldId(string key, out string fieldId)
    {
        if (key.StartsWith(FieldKeyPrefix, StringComparison.Ordinal) && key.Length > FieldKeyPrefix.Length)
        {
            fieldId = key[FieldKeyPrefix.Length..];
            return true;
        }

        fieldId = string.Empty;
        return false;
    }

    public static bool IsUserKey(string key) =>
        key.StartsWith(UserKeyPrefix, StringComparison.Ordinal) && key.Length > UserKeyPrefix.Length;

    /// <summary>Tags the host may replace at render time (<c>user.*</c> or <c>field.*</c>).</summary>
    public static bool IsResolvablePlaceholderKey(string key) =>
        IsUserKey(key) || TryGetFieldId(key, out _);

    // Same shape as InterpolatedString tags: {key} or {key ?? default}.
    private static readonly Regex TagPattern = new(
        @"\{\s*(?<key>[^{}?]*?)\s*(?:\?\?[^{}]*)?\}",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>The key of every <c>{tag}</c> in <paramref name="content"/>, without any default value.</summary>
    public static IReadOnlyList<string> FindKeys(string? content) =>
        string.IsNullOrEmpty(content)
            ? []
            : TagPattern.Matches(content).Select(match => match.Groups["key"].Value).ToList();

    /// <summary>
    /// <c>field.*</c> tags that do not match a question on the template. <c>user.*</c> and other braces are not checked here.
    /// </summary>
    public static IReadOnlyList<string> FindUnknown(string? content, IReadOnlySet<string>? answerFieldIds = null)
    {
        return FindKeys(content)
            .Where(key => TryGetFieldId(key, out var fieldId)
                          && (answerFieldIds is null || !answerFieldIds.Contains(fieldId)))
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }
}