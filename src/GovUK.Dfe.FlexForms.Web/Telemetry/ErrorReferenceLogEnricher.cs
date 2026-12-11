using Serilog.Core;
using Serilog.Events;

namespace GovUK.Dfe.FlexForms.Web.Telemetry;

/// <summary>
/// Gives every log line of a failing request the request's 6-digit <see cref="ErrorReference"/> as
/// <c>ErrorId</c>. The first exception logged at Warning or above during a request assigns the
/// reference (the API's ErrorId when the exception carries one), so the ~270 catch blocks that log and
/// show a friendly message need no change. Log lines written after that carry the same id; earlier
/// ones share the request's <c>operation_Id</c> / <c>CorrelationId</c>.
/// A message property named <c>ErrorId</c> is never overwritten. Client aborts never get a reference.
/// </summary>
public sealed class ErrorReferenceLogEnricher(IHttpContextAccessor httpContextAccessor) : ILogEventEnricher
{
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        var context = httpContextAccessor.HttpContext;
        if (context is null)
            return;

        string? reference;
        try
        {
            reference = ErrorReference.Get(context);
            if (reference is null && ShouldAssign(logEvent, context))
                reference = ErrorReference.GetOrCreate(context, ErrorReference.FromException(logEvent.Exception));
        }
        catch (ObjectDisposedException)
        {
            // Logged after the request finished; there is no request left to tag.
            return;
        }

        if (reference is not null)
            logEvent.AddPropertyIfAbsent(propertyFactory.CreateProperty(ErrorReference.PropertyName, reference));
    }

    private static bool ShouldAssign(LogEvent logEvent, HttpContext context) =>
        logEvent.Exception is not null
        && logEvent.Level >= LogEventLevel.Warning
        && !context.RequestAborted.IsCancellationRequested;
}
