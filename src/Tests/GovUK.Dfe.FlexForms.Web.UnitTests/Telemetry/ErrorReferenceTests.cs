using GovUK.Dfe.CoreLibs.Http.Models;
using GovUK.Dfe.FlexForms.Api.Client.Contracts;
using GovUK.Dfe.FlexForms.Web.Telemetry;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Serilog.Core;
using Serilog.Events;
using Serilog.Parsing;

namespace GovUK.Dfe.FlexForms.Web.UnitTests.Telemetry;

public class ErrorReferenceTests
{
    [Theory]
    [InlineData("123456", true)]
    [InlineData("000001", true)]
    [InlineData("12345", false)]
    [InlineData("1234567", false)]
    [InlineData("12345a", false)]
    [InlineData("Exchange-401", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsValid_AcceptsExactlySixDigits(string? value, bool expected) =>
        Assert.Equal(expected, ErrorReference.IsValid(value));

    [Fact]
    public void GetOrCreate_GeneratesASixDigitReference_AndKeepsItForTheRequest()
    {
        var context = new DefaultHttpContext();

        var first = ErrorReference.GetOrCreate(context);
        var second = ErrorReference.GetOrCreate(context, "654321");

        Assert.True(ErrorReference.IsValid(first));
        Assert.Equal(first, second);
        Assert.Equal(first, ErrorReference.Get(context));
    }

    [Fact]
    public void GetOrCreate_UsesTheApiErrorId_WhenItIsValid()
    {
        var context = new DefaultHttpContext();

        Assert.Equal("654321", ErrorReference.GetOrCreate(context, "654321"));
    }

    [Fact]
    public void GetOrCreate_IgnoresAnInvalidPreferredId()
    {
        var context = new DefaultHttpContext();

        var reference = ErrorReference.GetOrCreate(context, "Exchange-401");

        Assert.True(ErrorReference.IsValid(reference));
    }

    [Fact]
    public void Get_ReturnsNull_WhenNothingFailed() =>
        Assert.Null(ErrorReference.Get(new DefaultHttpContext()));

    [Fact]
    public void Resolve_ConsumesTheReferenceCarriedInTempData()
    {
        var context = new DefaultHttpContext();
        var tempData = new TempDataDictionary(context, Substitute.For<ITempDataProvider>())
        {
            [ErrorReference.TempDataKey] = "112233"
        };

        Assert.Equal("112233", ErrorReference.Resolve(context, tempData));
        Assert.Equal("112233", ErrorReference.Get(context));
        Assert.False(tempData.ContainsKey(ErrorReference.TempDataKey));
    }

    [Fact]
    public void Resolve_PrefersThisRequestsReference_AndDropsACarriedOne()
    {
        var context = new DefaultHttpContext();
        ErrorReference.GetOrCreate(context, "445566");
        var tempData = new TempDataDictionary(context, Substitute.For<ITempDataProvider>())
        {
            [ErrorReference.TempDataKey] = "112233"
        };

        Assert.Equal("445566", ErrorReference.Resolve(context, tempData));
        Assert.False(tempData.ContainsKey(ErrorReference.TempDataKey));
    }

    [Fact]
    public void Resolve_ReadsAValidQueryReference_AndIgnoresAnInvalidOne()
    {
        var valid = new DefaultHttpContext();
        valid.Request.QueryString = new QueryString("?errorReference=778899");
        var invalid = new DefaultHttpContext();
        invalid.Request.QueryString = new QueryString("?errorReference=<script>");

        Assert.Equal("778899", ErrorReference.Resolve(valid, null));
        Assert.Null(ErrorReference.Resolve(invalid, null));
    }

    [Fact]
    public void Resolve_PrefersQueryReferenceOverStaleTempData_AndDiscardsTempData()
    {
        var context = new DefaultHttpContext();
        context.Request.QueryString = new QueryString("?errorReference=222222");
        var tempData = new TempDataDictionary(context, Substitute.For<ITempDataProvider>())
        {
            [ErrorReference.TempDataKey] = "111111"
        };

        var resolved = ErrorReference.Resolve(context, tempData);

        Assert.Equal("222222", resolved);
        Assert.Equal("222222", ErrorReference.Get(context));
        Assert.False(tempData.ContainsKey(ErrorReference.TempDataKey));
    }

    [Fact]
    public void FromException_FindsTheApiErrorId_InAnInnerException()
    {
        var api = new ExternalApplicationsException<ExceptionResponse>(
            "Boom", 500, "", new Dictionary<string, IEnumerable<string>>(),
            new ExceptionResponse { ErrorId = "246802" }, null);
        var wrapped = new InvalidOperationException("outer", api);

        Assert.Equal("246802", ErrorReference.FromException(wrapped));
        Assert.Null(ErrorReference.FromException(new InvalidOperationException("no api")));
    }

    [Fact]
    public void RedirectToErrorPage_PutsTheReferenceInTheQueryString()
    {
        var context = new DefaultHttpContext();

        var reference = ErrorReference.RedirectToErrorPage(context, "/Error/Forbidden", NullLogger.Instance, "test");

        Assert.Equal($"/Error/Forbidden?errorReference={reference}", context.Response.Headers.Location.ToString());
        Assert.True(ErrorReference.IsValid(reference));
    }
}

public class ErrorReferenceLogEnricherTests
{
    private static (ErrorReferenceLogEnricher Enricher, DefaultHttpContext Context) Create()
    {
        var context = new DefaultHttpContext();
        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns(context);
        return (new ErrorReferenceLogEnricher(accessor), context);
    }

    private static LogEvent Event(LogEventLevel level, Exception? exception = null, string template = "Something happened") =>
        new(DateTimeOffset.UtcNow, level, exception, new MessageTemplateParser().Parse(template), []);

    private static string? ErrorId(LogEvent logEvent) =>
        logEvent.Properties.TryGetValue(ErrorReference.PropertyName, out var value)
            ? ((ScalarValue)value).Value as string
            : null;

    private static void Enrich(ErrorReferenceLogEnricher enricher, LogEvent logEvent) =>
        enricher.Enrich(logEvent, new PropertyFactory());

    [Fact]
    public void LoggedException_AssignsAReference_AndTagsTheEvent()
    {
        var (enricher, context) = Create();
        var logEvent = Event(LogEventLevel.Error, new InvalidOperationException("boom"));

        Enrich(enricher, logEvent);

        Assert.True(ErrorReference.IsValid(ErrorId(logEvent)));
        Assert.Equal(ErrorId(logEvent), ErrorReference.Get(context));
    }

    [Fact]
    public void LoggedApiException_UsesTheApiErrorId()
    {
        var (enricher, context) = Create();
        var api = new ExternalApplicationsException<ExceptionResponse>(
            "Boom", 500, "", new Dictionary<string, IEnumerable<string>>(),
            new ExceptionResponse { ErrorId = "135791" }, null);

        Enrich(enricher, Event(LogEventLevel.Warning, api));

        Assert.Equal("135791", ErrorReference.Get(context));
    }

    [Fact]
    public void InformationWithoutException_DoesNotAssignAReference()
    {
        var (enricher, context) = Create();
        var logEvent = Event(LogEventLevel.Information);

        Enrich(enricher, logEvent);

        Assert.Null(ErrorReference.Get(context));
        Assert.Null(ErrorId(logEvent));
    }

    [Fact]
    public void LaterEvents_CarryTheReference()
    {
        var (enricher, context) = Create();
        ErrorReference.GetOrCreate(context, "102030");
        var logEvent = Event(LogEventLevel.Information);

        Enrich(enricher, logEvent);

        Assert.Equal("102030", ErrorId(logEvent));
    }

    [Fact]
    public void ClientAbort_DoesNotAssignAReference()
    {
        var (enricher, context) = Create();
        using var aborted = new CancellationTokenSource();
        aborted.Cancel();
        context.RequestAborted = aborted.Token;

        Enrich(enricher, Event(LogEventLevel.Error, new OperationCanceledException()));

        Assert.Null(ErrorReference.Get(context));
    }

    [Fact]
    public void ExistingErrorIdMessageProperty_IsNotOverwritten()
    {
        var (enricher, context) = Create();
        ErrorReference.GetOrCreate(context, "102030");
        var logEvent = Event(LogEventLevel.Warning, template: "Failed ErrorId={ErrorId}");
        logEvent.AddOrUpdateProperty(new LogEventProperty(ErrorReference.PropertyName, new ScalarValue("999888")));

        Enrich(enricher, logEvent);

        Assert.Equal("999888", ErrorId(logEvent));
    }

    [Fact]
    public void NoHttpContext_DoesNothing()
    {
        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns((HttpContext?)null);
        var logEvent = Event(LogEventLevel.Error, new InvalidOperationException());

        Enrich(new ErrorReferenceLogEnricher(accessor), logEvent);

        Assert.Null(ErrorId(logEvent));
    }

    private sealed class PropertyFactory : ILogEventPropertyFactory
    {
        public LogEventProperty CreateProperty(string name, object? value, bool destructureObjects = false) =>
            new(name, new ScalarValue(value));
    }
}
