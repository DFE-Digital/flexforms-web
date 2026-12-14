using Microsoft.Extensions.DependencyInjection;
using GovUK.Dfe.FlexForms.Web.Filters;
using GovUK.Dfe.FlexForms.Web.TagHelpers;
using GovUK.Dfe.FlexForms.Web.Telemetry;
using Microsoft.ApplicationInsights.Channel;
using Microsoft.ApplicationInsights.DataContracts;
using Microsoft.ApplicationInsights.Extensibility;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NSubstitute;
using Serilog.Events;
using Serilog.Parsing;

namespace GovUK.Dfe.FlexForms.Web.UnitTests.Telemetry;

public class ErrorReferenceTempDataFilterTests
{
    private const string SessionCookie = ".FlexForms.Session";

    private readonly TempDataDictionary _tempData;
    private readonly ErrorReferenceTempDataFilter _filter;
    private readonly DefaultHttpContext _context = new();

    public ErrorReferenceTempDataFilterTests()
    {
        _tempData = new TempDataDictionary(_context, Substitute.For<ITempDataProvider>());
        var factory = Substitute.For<ITempDataDictionaryFactory>();
        factory.GetTempData(Arg.Any<HttpContext>()).Returns(_tempData);
        var sessionOptions = Options.Create(new SessionOptions { Cookie = { Name = SessionCookie } });
        _filter = new ErrorReferenceTempDataFilter(factory, sessionOptions);
    }

    private ResultExecutingContext Executing(IActionResult result) =>
        new(new ActionContext(_context, new RouteData(), new ActionDescriptor()), [], result, new object());

    [Fact]
    public void Redirect_CarriesTheReferenceInTempData()
    {
        ErrorReference.GetOrCreate(_context, "123456");

        _filter.OnResultExecuting(Executing(new RedirectResult("/applications/REF-1")));

        Assert.Equal("123456", _tempData[ErrorReference.TempDataKey]);
    }

    [Fact]
    public void Redirect_WithoutAFailure_WritesNothing()
    {
        _filter.OnResultExecuting(Executing(new RedirectToPageResult("/Index")));

        Assert.False(_tempData.ContainsKey(ErrorReference.TempDataKey));
    }

    [Fact]
    public void RenderedPage_ConsumesTheCarriedReference()
    {
        _context.Request.Headers.Cookie = $"{SessionCookie}=abc";
        _tempData[ErrorReference.TempDataKey] = "654321";

        _filter.OnResultExecuting(Executing(new PageResult()));

        Assert.Equal("654321", ErrorReference.Get(_context));
        Assert.False(_tempData.ContainsKey(ErrorReference.TempDataKey));
    }

    [Fact]
    public void RenderedPage_WithoutSessionCookie_NeverTouchesTempData()
    {
        _tempData[ErrorReference.TempDataKey] = "654321";

        _filter.OnResultExecuting(Executing(new PageResult()));

        Assert.Null(ErrorReference.Get(_context));
        Assert.True(_tempData.ContainsKey(ErrorReference.TempDataKey));
    }
}

public class ErrorSummaryReferenceTagHelperTests
{
    private static (TagHelperOutput Output, ErrorSummaryReferenceTagHelper Helper) Create(HttpContext httpContext)
    {
        var helper = new ErrorSummaryReferenceTagHelper
        {
            ViewContext = new ViewContext { HttpContext = httpContext }
        };
        var output = new TagHelperOutput(
            "div",
            new TagHelperAttributeList { { "class", "govuk-error-summary" } },
            (_, _) => Task.FromResult<TagHelperContent>(new DefaultTagHelperContent()));
        return (output, helper);
    }

    private static TagHelperContext Context() =>
        new(new TagHelperAttributeList(), new Dictionary<object, object>(), "id");

    [Fact]
    public void AddsTheReference_WhenTheRequestFailed()
    {
        var httpContext = new DefaultHttpContext();
        ErrorReference.GetOrCreate(httpContext, "123456");
        var (output, helper) = Create(httpContext);

        helper.Process(Context(), output);

        var html = output.PostContent.GetContent();
        Assert.Contains("error reference <strong>123456</strong>", html);
        Assert.Contains("data-error-reference=\"123456\"", html);
    }

    [Fact]
    public void AddsNothing_ForOrdinaryValidationErrors()
    {
        var (output, helper) = Create(new DefaultHttpContext());

        helper.Process(Context(), output);

        Assert.True(output.PostContent.IsEmptyOrWhiteSpace);
    }

    [Fact]
    public void GovUkErrorSummary_InjectsReferenceInsideTheSummaryDiv_WhenRequestFailed()
    {
        var httpContext = new DefaultHttpContext();
        ErrorReference.GetOrCreate(httpContext, "123456");
        var helper = new ErrorSummaryReferenceTagHelper
        {
            ViewContext = new ViewContext { HttpContext = httpContext }
        };
        var context = new TagHelperContext(
            "govuk-error-summary",
            new TagHelperAttributeList(),
            new Dictionary<object, object>(),
            "id");
        var output = new TagHelperOutput(
            "govuk-error-summary",
            new TagHelperAttributeList(),
            (_, _) => Task.FromResult<TagHelperContent>(new DefaultTagHelperContent()));
        output.TagName = null;
        output.Content.SetHtmlContent(
            "<div class=\"govuk-error-summary\"><div role=\"alert\"><div class=\"govuk-error-summary__body\"><ul><li>Error</li></ul></div></div></div>");

        helper.Process(context, output);

        var html = output.Content.GetContent();
        Assert.Contains("data-error-reference=\"123456\"", html);
        Assert.EndsWith("</div>", html);
        Assert.True(html.IndexOf("data-error-reference=\"123456\"", StringComparison.Ordinal) < html.LastIndexOf("</div>", StringComparison.Ordinal));
    }

    [Fact]
    public void GovUkErrorSummary_DoesNothing_WhenSuppressed()
    {
        var httpContext = new DefaultHttpContext();
        ErrorReference.GetOrCreate(httpContext, "123456");
        var helper = new ErrorSummaryReferenceTagHelper
        {
            ViewContext = new ViewContext { HttpContext = httpContext }
        };
        var context = new TagHelperContext(
            "govuk-error-summary",
            new TagHelperAttributeList(),
            new Dictionary<object, object>(),
            "id");
        var output = new TagHelperOutput(
            "govuk-error-summary",
            new TagHelperAttributeList(),
            (_, _) => Task.FromResult<TagHelperContent>(new DefaultTagHelperContent()));
        output.SuppressOutput();

        helper.Process(context, output);

        Assert.True(string.IsNullOrEmpty(output.Content.GetContent()));
    }

    [Fact]
    public async Task RedirectOnOidcAuthenticationFailed_PreservesExistingErrorReferenceInRedirect()
    {
        var httpContext = new DefaultHttpContext
        {
            RequestServices = Substitute.For<IServiceProvider>()
        };
        ErrorReference.GetOrCreate(httpContext, "654321");
        var authContext = new Microsoft.AspNetCore.Authentication.OpenIdConnect.AuthenticationFailedContext(
            httpContext,
            new Microsoft.AspNetCore.Authentication.AuthenticationScheme("oidc", null, typeof(Microsoft.AspNetCore.Authentication.OpenIdConnect.OpenIdConnectHandler)),
            new Microsoft.AspNetCore.Authentication.OpenIdConnect.OpenIdConnectOptions())
        {
            Exception = new InvalidOperationException("OIDC failure")
        };

        await Program.RedirectOnOidcAuthenticationFailed(authContext);

        Assert.Equal("/Error/ServerError?errorReference=654321", httpContext.Response.Headers.Location.ToString());
    }
}

public class ErrorPreservingSamplingTelemetryProcessorTests
{
    private sealed class Recorder : ITelemetryProcessor
    {
        public List<ITelemetry> Items { get; } = [];
        public void Process(ITelemetry item) => Items.Add(item);
    }

    [Fact]
    public void FailuresAndReferencedItems_SkipTheSampler()
    {
        var next = new Recorder();
        var sampler = new Recorder();
        var processor = new ErrorPreservingSamplingTelemetryProcessor(next, sampler);
        var trace = new TraceTelemetry("x");
        trace.Properties[ErrorReference.PropertyName] = "123456";

        processor.Process(new RequestTelemetry { Success = false });
        processor.Process(new DependencyTelemetry { Success = false });
        processor.Process(trace);

        Assert.Equal(3, next.Items.Count);
        Assert.Empty(sampler.Items);
    }

    [Fact]
    public void OrdinaryItems_GoThroughTheSampler()
    {
        var next = new Recorder();
        var sampler = new Recorder();
        var processor = new ErrorPreservingSamplingTelemetryProcessor(next, sampler);

        processor.Process(new RequestTelemetry { Success = true });
        processor.Process(new TraceTelemetry("ordinary"));

        Assert.Empty(next.Items);
        Assert.Equal(2, sampler.Items.Count);
    }

    [Fact]
    public void DefaultConstructor_ExcludesExceptionsFromSampling() =>
        Assert.Contains("Exception", ErrorPreservingSamplingTelemetryProcessor.ExcludedTypes);
}

public class ReportingTelemetryInitializerErrorReferenceTests
{
    private static ReportingTelemetryInitializer CreateInitializer(HttpContext context)
    {
        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns(context);
        return new ReportingTelemetryInitializer(accessor, new ReportingUserIdGenerator(null));
    }

    [Fact]
    public void AddsErrorIdAndAzureRef_ToTheRequest()
    {
        var context = new DefaultHttpContext();
        context.Request.Path = "/applications/dashboard";
        context.Request.Headers["X-Azure-Ref"] = "20261211T101010Z-abc";
        ErrorReference.GetOrCreate(context, "123456");
        var request = new RequestTelemetry();

        CreateInitializer(context).Initialize(request);

        Assert.Equal("123456", request.Properties[ErrorReference.PropertyName]);
        Assert.Equal("20261211T101010Z-abc", request.Properties["AzureRef"]);
    }

    [Fact]
    public void AddsNoErrorId_WhenNothingFailed()
    {
        var context = new DefaultHttpContext();
        var request = new RequestTelemetry();

        CreateInitializer(context).Initialize(request);

        Assert.False(request.Properties.ContainsKey(ErrorReference.PropertyName));
        Assert.False(request.Properties.ContainsKey("AzureRef"));
    }
}

public class PiiMaskingTextFormatterFormatTests
{
    private static string Render(string? format, string environmentName)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [PiiMaskingTextFormatter.FormatConfigurationKey] = format })
            .Build();
        var environment = Substitute.For<IHostEnvironment>();
        environment.EnvironmentName.Returns(environmentName);
        var logEvent = new LogEvent(
            DateTimeOffset.UtcNow,
            LogEventLevel.Warning,
            null,
            new MessageTemplateParser().Parse("Failed for {UserEmail}"),
            [
                new LogEventProperty("UserEmail", new ScalarValue("ada.lovelace@education.gov.uk")),
                new LogEventProperty("ErrorId", new ScalarValue("123456"))
            ]);

        using var writer = new StringWriter();
        PiiMaskingTextFormatter.Create(configuration, environment).Format(logEvent, writer);
        return writer.ToString();
    }

    [Fact]
    public void Production_WritesJson_WithEveryProperty_AndMaskedEmails()
    {
        var output = Render(null, Environments.Production);

        Assert.StartsWith("{", output.TrimStart());
        Assert.Contains("\"ErrorId\":\"123456\"", output);
        Assert.DoesNotContain("ada.lovelace@education.gov.uk", output);
    }

    [Fact]
    public void Development_WritesText_UnlessJsonIsAskedFor()
    {
        Assert.StartsWith("[", Render(null, Environments.Development));
        Assert.StartsWith("{", Render("json", Environments.Development).TrimStart());
        Assert.StartsWith("[", Render("text", Environments.Production));
    }
}

/// <summary>
/// Builds the real Application Insights processor chain. Sampling must sit after the SDK's metric
/// extractor and Live Metrics processor, otherwise standard metrics and Live Metrics see sampled data.
/// </summary>
public class ErrorPreservingSamplingChainOrderTests
{
    private static List<string> BuildChain(bool? enableAdaptiveSampling = null)
    {
        var settings = new Dictionary<string, string?>
        {
            ["ApplicationInsights:ConnectionString"] = "InstrumentationKey=00000000-0000-0000-0000-000000000000",
        };
        if (enableAdaptiveSampling is { } enabled)
            settings["ApplicationInsights:EnableAdaptiveSampling"] = enabled.ToString();

        var builder = Microsoft.AspNetCore.Builder.WebApplication.CreateBuilder();
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Services.AddApplicationInsightsTelemetry(builder.Configuration);
        builder.Services.AddApplicationInsightsTelemetryProcessor<ClientAbortedRequestTelemetryProcessor>();
        ErrorPreservingSamplingTelemetryProcessor.Register(builder.Services, builder.Configuration);

        using var app = builder.Build();
        var configuration = app.Services.GetRequiredService<TelemetryConfiguration>();
        return configuration.DefaultTelemetrySink.TelemetryProcessors.Select(p => p.GetType().Name).ToList();
    }

    [Fact]
    public void Sampling_RunsAfterMetricsAndLiveMetrics_JustBeforeTransmission()
    {
        var chain = BuildChain();

        Assert.Equal(
            ["ClientAbortedRequestTelemetryProcessor", "AutocollectedMetricsExtractor", "QuickPulseTelemetryProcessor",
             "ErrorPreservingSamplingTelemetryProcessor", "TransmissionProcessor"],
            chain);
    }

    [Fact]
    public void SdkAdaptiveSampling_IsReplaced_NotDoubled() =>
        Assert.DoesNotContain("AdaptiveSamplingTelemetryProcessor", BuildChain());

    [Fact]
    public void SamplingDisabledInConfiguration_NothingIsSampled()
    {
        var chain = BuildChain(enableAdaptiveSampling: false);

        Assert.DoesNotContain("ErrorPreservingSamplingTelemetryProcessor", chain);
        Assert.DoesNotContain("AdaptiveSamplingTelemetryProcessor", chain);
    }
}
