using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;

namespace GovUK.Dfe.FlexForms.Domain.Models;

[ExcludeFromCodeCoverage]
public class Field
{
    [JsonPropertyName("fieldId")]
    public required string FieldId { get; set; }

    [JsonPropertyName("type")]
    public required string Type { get; set; }

    [JsonPropertyName("label")]
    public required Label Label { get; set; }

    [JsonPropertyName("placeholder")]
    public string? Placeholder { get; set; }

    [JsonPropertyName("tooltip")]
    public string? Tooltip { get; set; }

    /// <summary>
    /// Markdown text shown by display-only fields such as <c>dynamic-text-display</c>. It can contain
    /// <c>{placeholders}</c>, for example <c>{user.fullName}</c>, resolved when the page is shown.
    /// </summary>
    [JsonPropertyName("content")]
    public string? Content { get; set; }

    /// <summary>
    /// For display-only fields such as <c>dynamic-text-display</c>: whether the text is also shown on the
    /// application preview page. Defaults to <c>false</c>, so the text appears on the form page only.
    /// </summary>
    [JsonPropertyName("showInPreview")]
    public bool ShowInPreview { get; set; }

    /// <summary>
    /// Optional template for the left-hand label on the application preview page. Supports the same
    /// <c>{placeholders}</c> as <see cref="Content"/>, for example <c>Signed by: {user.fullName}</c>.
    /// When omitted, the preview uses <see cref="Label"/> instead.
    /// </summary>
    [JsonPropertyName("previewLabel")]
    public string? PreviewLabel { get; set; }

    /// <summary>
    /// Optional Markdown for the right-hand value on the application preview page. Supports the same
    /// <c>{placeholders}</c> as <see cref="Content"/>. When omitted, the preview reuses <see cref="Content"/>.
    /// </summary>
    [JsonPropertyName("previewContent")]
    public string? PreviewContent { get; set; }

    [JsonPropertyName("required")]
    public bool? Required { get; set; }

    [JsonPropertyName("order")]
    public required int Order { get; set; }

    [JsonPropertyName("visibility")]
    public Visibility? Visibility { get; set; }
    [JsonPropertyName("validations")]
    public List<ValidationRule>? Validations { get; set; }

    [JsonPropertyName("options")]
    public List<Option>? Options { get; set; }

    [JsonPropertyName("complexField")]
    public ComplexField? ComplexField { get; set; }

    public string? Value { get; set; }
}