using System.Text.RegularExpressions;

namespace GovUK.Dfe.FlexForms.Domain.Models;

/// <summary>
/// A value that template authors can put in <c>{braces}</c> inside a <c>dynamic-text-display</c> field.
/// </summary>
public sealed record DynamicPlaceholder(string Key, string Description);

/// <summary>
/// The placeholders available to <c>dynamic-text-display</c> content. Template validation, Template Studio and the
/// renderer all read this list, so a placeholder cannot be offered to authors without also being known to the
/// renderer's sources (a unit test checks that every key here has a source).
/// To add one: add it here, then return its value from an <c>IDynamicContentSource</c>.
/// </summary>
public static class DynamicContentPlaceholders
{
    public const string UserFullName = "user.fullName";
    public const string UserEmail = "user.email";

    public static IReadOnlyList<DynamicPlaceholder> All { get; } =
    [
        new(UserFullName, "Full name of the signed-in user"),
        new(UserEmail, "Email address of the signed-in user"),
    ];

    // Same shape as InterpolatedString tags: {key} or {key ?? default}.
    private static readonly Regex TagPattern = new(
        @"\{\s*(?<key>[^{}?]*?)\s*(?:\?\?[^{}]*)?\}",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static bool IsKnown(string key) =>
        All.Any(placeholder => string.Equals(placeholder.Key, key, StringComparison.Ordinal));

    /// <summary>The key of every <c>{tag}</c> in <paramref name="content"/>, without any default value.</summary>
    public static IReadOnlyList<string> FindKeys(string? content) =>
        string.IsNullOrEmpty(content)
            ? []
            : TagPattern.Matches(content).Select(match => match.Groups["key"].Value).ToList();

    /// <summary>
    /// Tags that start with the name of a known source, such as <c>user.</c>, but are not a known placeholder.
    /// These are almost certainly typos. Other braces are left alone because they may be ordinary text.
    /// </summary>
    public static IReadOnlyList<string> FindUnknown(string? content)
    {
        var prefixes = All
            .Select(placeholder => placeholder.Key[..placeholder.Key.IndexOf('.')] + ".")
            .Distinct(StringComparer.Ordinal)
            .ToList();

        return FindKeys(content)
            .Where(key => !IsKnown(key) && prefixes.Any(prefix => key.StartsWith(prefix, StringComparison.Ordinal)))
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }
}
