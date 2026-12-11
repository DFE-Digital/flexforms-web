using GovUK.Dfe.CoreLibs.Http.Logging;
using Microsoft.ApplicationInsights.Channel;
using Microsoft.ApplicationInsights.DataContracts;
using Microsoft.ApplicationInsights.Extensibility;
using Microsoft.ApplicationInsights.WindowsServer.TelemetryChannel;

namespace GovUK.Dfe.FlexForms.Web.Telemetry;

/// <summary>
/// Adaptive sampling that never drops what a support investigation needs. Failed requests, failed
/// dependencies and anything carrying an <c>ErrorId</c> (the user-facing error reference) skip the
/// sampler and go straight on; exceptions and custom events are excluded from sampling; everything else
/// is sampled exactly as the SDK default would (5 items a second per replica).
/// Replaces the SDK's built-in adaptive sampling: <see cref="Register"/> turns that off first.
/// Traces written before a request failed can still be sampled away under heavy load; they share the
/// request's <c>operation_Id</c>.
/// </summary>
public sealed class ErrorPreservingSamplingTelemetryProcessor : ITelemetryProcessor, IDisposable
{
    /// <summary>The SDK default excludes Event; Exception is added so no logged exception is ever lost.</summary>
    internal const string ExcludedTypes = "Event;Exception";

    private readonly ITelemetryProcessor _next;
    private readonly ITelemetryProcessor _sampler;

    public ErrorPreservingSamplingTelemetryProcessor(ITelemetryProcessor next)
        : this(next, new AdaptiveSamplingTelemetryProcessor(next) { ExcludedTypes = ExcludedTypes })
    {
    }

    internal ErrorPreservingSamplingTelemetryProcessor(ITelemetryProcessor next, ITelemetryProcessor sampler)
    {
        _next = next;
        _sampler = sampler;
    }

    /// <summary>
    /// Uses this processor in place of the SDK's adaptive sampling, unless
    /// <c>ApplicationInsights:EnableAdaptiveSampling</c> is false (then nothing is sampled, as before).
    /// The processor is appended to the end of the chain the SDK builds, just before transmission, which is
    /// where the SDK's own sampler sits. It must stay after <c>AutocollectedMetricsExtractor</c> and
    /// <c>QuickPulseTelemetryProcessor</c>: those count every item as one, so sampling in front of them would
    /// make standard metrics (request counts, failure rate, response time) and Live Metrics see sampled data.
    /// <c>AddApplicationInsightsTelemetryProcessor</c> cannot be used here because it puts processors in front
    /// of the SDK's. Rebuilding the chain is the SDK-documented way to add custom sampling in ASP.NET Core;
    /// the first chain's processors are left unused and send nothing.
    /// </summary>
    public static void Register(IServiceCollection services, IConfiguration configuration)
    {
        if (!configuration.GetValue("ApplicationInsights:EnableAdaptiveSampling", true))
            return;

        services.PostConfigure<Microsoft.ApplicationInsights.AspNetCore.Extensions.ApplicationInsightsServiceOptions>(
            options => options.EnableAdaptiveSampling = false);
        services.Configure<TelemetryConfiguration>(telemetryConfiguration =>
        {
            var chain = telemetryConfiguration.DefaultTelemetrySink.TelemetryProcessorChainBuilder;
            chain.Use(next => new ErrorPreservingSamplingTelemetryProcessor(next));
            chain.Build();
        });
    }

    public void Process(ITelemetry item)
    {
        if (MustKeep(item))
            _next.Process(item);
        else
            _sampler.Process(item);
    }

    internal static bool MustKeep(ITelemetry item) => item switch
    {
        RequestTelemetry { Success: false } => true,
        DependencyTelemetry { Success: false } => true,
        ISupportProperties withProperties when withProperties.Properties.ContainsKey(LogContextKeys.ErrorId) => true,
        _ => false
    };

    public void Dispose() => (_sampler as IDisposable)?.Dispose();
}
