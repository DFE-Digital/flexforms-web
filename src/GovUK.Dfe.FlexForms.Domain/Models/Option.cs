using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;

namespace GovUK.Dfe.FlexForms.Domain.Models;

[ExcludeFromCodeCoverage]
public class Option
{
    [JsonPropertyName("value")]
    public required string Value { get; set; }

    [JsonPropertyName("label")]
    public required string Label { get; set; }

    /// <summary>Optional hint shown under this option's label (Markdown). Currently rendered for radios only.</summary>
    [JsonPropertyName("tooltip")]
    public string? Tooltip { get; set; }
}