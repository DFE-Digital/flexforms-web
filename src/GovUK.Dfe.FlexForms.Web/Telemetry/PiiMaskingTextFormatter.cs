using Serilog.Events;
using Serilog.Formatting;
using Serilog.Formatting.Compact;
using Serilog.Formatting.Display;

namespace GovUK.Dfe.FlexForms.Web.Telemetry;

/// <summary>
/// Console formatter that masks email addresses in the rendered log line (text or JSON).
/// Azure Container Apps log stream is stdout from Serilog's Console sink;
/// Application Insights converters do not apply to that path.
/// </summary>
public sealed class PiiMaskingTextFormatter : ITextFormatter
{
    internal const string DefaultOutputTemplate =
        "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj}{NewLine}{Exception}";

    /// <summary>Configuration key: <c>json</c> or <c>text</c>. Default: text in Development, JSON elsewhere.</summary>
    public const string FormatConfigurationKey = "Logging:Console:Format";

    private readonly ITextFormatter _inner;

    /// <summary>
    /// JSON (one object per line, every property and scope value, plus <c>@tr</c>/<c>@sp</c> trace and
    /// span ids) so container console logs can be filtered on ErrorId, CorrelationId, TenantId or
    /// ApplicationReference with <c>parse_json(Log_s)</c>. Plain text is easier to read locally.
    /// </summary>
    public static PiiMaskingTextFormatter Create(IConfiguration configuration, IHostEnvironment environment)
    {
        var format = configuration[FormatConfigurationKey];
        var useJson = string.IsNullOrWhiteSpace(format)
            ? !environment.IsDevelopment()
            : string.Equals(format, "json", StringComparison.OrdinalIgnoreCase);

        return useJson
            ? new PiiMaskingTextFormatter(new RenderedCompactJsonFormatter())
            : new PiiMaskingTextFormatter();
    }

    public PiiMaskingTextFormatter(ITextFormatter? inner = null)
    {
        _inner = inner ?? new MessageTemplateTextFormatter(DefaultOutputTemplate);
    }

    public void Format(LogEvent logEvent, TextWriter output)
    {
        using var buffer = new StringWriter();
        _inner.Format(logEvent, buffer);
        output.Write(PiiMasking.MaskEmailsInText(buffer.ToString()));
    }
}
