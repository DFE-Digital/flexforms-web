using System.Net;
using System.Text;
using GovUK.Dfe.FlexForms.Web.Services;
using GovUK.Dfe.FlexForms.Web.Telemetry;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace GovUK.Dfe.FlexForms.Web.UnitTests.Services;

public class UpstreamResponseDiagnosticsHandlerTests
{
    private const string GatewayBlockPage =
        "<html><head><title>403 Forbidden</title><style>body{color:red}</style></head>" +
        "<body><center><h1>403 Forbidden</h1></center><hr><center>Microsoft-Azure-Application-Gateway/v2</center></body></html>";

    private readonly DefaultHttpContext _context = new();
    private readonly CapturingLogger _logger = new();

    private HttpClient CreateClient(HttpResponseMessage response)
    {
        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns(_context);
        var handler = new UpstreamResponseDiagnosticsHandler(accessor, _logger)
        {
            InnerHandler = new StubHandler(_ => response)
        };
        return new HttpClient(handler) { BaseAddress = new Uri("https://api.example.test") };
    }

    private static HttpResponseMessage Html(HttpStatusCode status, string body)
    {
        var response = new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "text/html") };
        response.Headers.TryAddWithoutValidation("Server", "Microsoft-Azure-Application-Gateway/v2");
        response.Headers.TryAddWithoutValidation("X-Azure-Ref", "0abc123");
        return response;
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    [Fact]
    public async Task GatewayHtml403_IsLoggedAsNonApi_WithSnippetHeadersAndAReference()
    {
        using var client = CreateClient(Html(HttpStatusCode.Forbidden, GatewayBlockPage));

        using var response = await client.PostAsync("/v1/applications/7c9e6679-7425-40de-944b-e07fc1f90ae7/files", new StringContent("x"));

        var entry = Assert.Single(_logger.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Equal("NonApi", entry.Properties["ResponseOrigin"]);
        Assert.Equal("Microsoft-Azure-Application-Gateway/v2", entry.Properties["Server"]);
        Assert.Equal("0abc123", entry.Properties["AzureRef"]);
        Assert.Equal("/v1/applications/{id}/files", entry.Properties["Path"]);
        var snippet = Assert.IsType<string>(entry.Properties["BodySnippet"]);
        Assert.Contains("403 Forbidden", snippet);
        Assert.DoesNotContain("<", snippet);
        Assert.DoesNotContain("color:red", snippet);
        var reference = ErrorReference.Get(_context);
        Assert.True(ErrorReference.IsValid(reference));
        Assert.Equal(reference, entry.Properties["ErrorId"]);
    }

    [Fact]
    public async Task BodyStaysReadable_ForTheGeneratedClient()
    {
        using var client = CreateClient(Html(HttpStatusCode.Forbidden, GatewayBlockPage));

        using var response = await client.GetAsync("/v1/x");

        Assert.Equal(GatewayBlockPage, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ApiJson500_UsesTheApiErrorIdAsTheReference()
    {
        using var client = CreateClient(Json(HttpStatusCode.InternalServerError,
            "{\"errorId\":\"314159\",\"statusCode\":500,\"message\":\"Something went wrong\"}"));

        using var response = await client.GetAsync("/v1/x");

        var entry = Assert.Single(_logger.Entries);
        Assert.Equal("Api", entry.Properties["ResponseOrigin"]);
        Assert.Equal("314159", entry.Properties["ApiErrorId"]);
        Assert.Equal("314159", ErrorReference.Get(_context));
        Assert.Null(entry.Properties["BodySnippet"]);
    }

    [Fact]
    public async Task ApiJson404_IsLoggedButGetsNoReference()
    {
        using var client = CreateClient(Json(HttpStatusCode.NotFound, "{\"errorId\":\"271828\",\"statusCode\":404}"));

        using var response = await client.GetAsync("/v1/x");

        var entry = Assert.Single(_logger.Entries);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Equal("271828", entry.Properties["ApiErrorId"]);
        Assert.Null(ErrorReference.Get(_context));
    }

    [Fact]
    public async Task Success_IsNotLogged()
    {
        using var client = CreateClient(Json(HttpStatusCode.OK, "{}"));

        using var response = await client.GetAsync("/v1/x");

        Assert.Empty(_logger.Entries);
        Assert.Null(ErrorReference.Get(_context));
    }

    [Fact]
    public async Task TransportFailure_IsLoggedWithAReference_AndRethrown()
    {
        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns(_context);
        var handler = new UpstreamResponseDiagnosticsHandler(accessor, _logger)
        {
            InnerHandler = new StubHandler(_ => throw new HttpRequestException("connection refused"))
        };
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://api.example.test") };

        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync("/v1/x"));

        var entry = Assert.Single(_logger.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.True(ErrorReference.IsValid(ErrorReference.Get(_context)));
    }

    [Fact]
    public async Task GatewayPageWithoutContentLength_IsStillQuoted_AndStaysReadable()
    {
        var content = new StreamContent(new NonSeekableStream(Encoding.UTF8.GetBytes(GatewayBlockPage)));
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("text/html");
        using var client = CreateClient(new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = content });

        using var response = await client.GetAsync("/v1/x");

        var entry = Assert.Single(_logger.Entries);
        Assert.Contains("403 Forbidden", Assert.IsType<string>(entry.Properties["BodySnippet"]));
        Assert.Equal(GatewayBlockPage, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ApiJson401_UsesTheApiErrorIdAsTheReference()
    {
        using var client = CreateClient(Json(HttpStatusCode.Unauthorized,
            "{\"errorId\":\"246810\",\"statusCode\":401,\"message\":\"Unauthorized\"}"));

        using var response = await client.GetAsync("/v1/users/me/permissions");

        var entry = Assert.Single(_logger.Entries);
        Assert.Equal("Api", entry.Properties["ResponseOrigin"]);
        Assert.Equal("246810", entry.Properties["ApiErrorId"]);
        Assert.Equal("246810", ErrorReference.Get(_context));
        Assert.Equal("246810", entry.Properties["ErrorId"]);
    }

    [Fact]
    public async Task JsonWithoutContentLength_ReadsApiErrorId_AndStaysReadable()
    {
        const string body = "{\"errorId\":\"123456\",\"statusCode\":500}";
        var content = new StreamContent(new NonSeekableStream(Encoding.UTF8.GetBytes(body)));
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
        using var client = CreateClient(new HttpResponseMessage(HttpStatusCode.InternalServerError) { Content = content });

        using var response = await client.GetAsync("/v1/x");

        var entry = Assert.Single(_logger.Entries);
        Assert.Equal("123456", entry.Properties["ApiErrorId"]);
        Assert.Equal("123456", ErrorReference.Get(_context));
        Assert.Equal("123456", entry.Properties["ErrorId"]);
        Assert.Equal(body, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task OversizedJsonError_DefersFallbackReferenceToDownstream()
    {
        var oversizedBody = "{\"errorId\":\"123456\",\"detail\":\"" + new string('a', (int)UpstreamResponseDiagnosticsHandler.MaxBodyBytesToRead + 100) + "\"}";
        using var client = CreateClient(Json(HttpStatusCode.InternalServerError, oversizedBody));

        using var response = await client.GetAsync("/v1/x");

        var entry = Assert.Single(_logger.Entries);
        Assert.Null(entry.Properties["ApiErrorId"]);
        Assert.Null(ErrorReference.Get(_context));
        Assert.Equal(oversizedBody, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task OversizedChunkedJsonError_PreservesCompleteBody_AndDefersFallbackReference()
    {
        var oversizedBody = "{\"errorId\":\"123456\",\"detail\":\"" + new string('a', (int)UpstreamResponseDiagnosticsHandler.MaxBodyBytesToRead + 4096) + "\"}";
        var content = new StreamContent(new NonSeekableStream(Encoding.UTF8.GetBytes(oversizedBody)));
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
        using var client = CreateClient(new HttpResponseMessage(HttpStatusCode.InternalServerError) { Content = content });

        using var response = await client.GetAsync("/v1/x");

        var entry = Assert.Single(_logger.Entries);
        Assert.Null(entry.Properties["ApiErrorId"]);
        Assert.Null(ErrorReference.Get(_context));
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(oversizedBody, await response.Content.ReadAsStringAsync());
    }

    /// <summary>A body whose length is not known in advance, as a chunked response is.</summary>
    private sealed class NonSeekableStream(byte[] data) : MemoryStream(data)
    {
        public override bool CanSeek => false;
    }

    [Theory]
    [InlineData("{\"errorId\":\"123456\"}", "123456")]
    [InlineData("{\"ErrorId\":\"654321\"}", "654321")]
    [InlineData("[1,2]", null)]
    [InlineData("not json", null)]
    [InlineData(null, null)]
    public void TryReadErrorId_ReadsTheErrorIdProperty(string? body, string? expected) =>
        Assert.Equal(expected, UpstreamResponseDiagnosticsHandler.TryReadErrorId(body));

    [Fact]
    public void ToSnippet_CutsLongBodies_AndMasksEmails()
    {
        var snippet = UpstreamResponseDiagnosticsHandler.ToSnippet(
            "<p>contact ada.lovelace@education.gov.uk</p>" + new string('x', 2000));

        Assert.NotNull(snippet);
        Assert.True(snippet!.Length <= UpstreamResponseDiagnosticsHandler.MaxSnippetLength);
        Assert.DoesNotContain("ada.lovelace@education.gov.uk", snippet);
    }

    [Fact]
    public void ToSnippet_MasksEmailsBeforeTruncating()
    {
        var prefix = new string('x', UpstreamResponseDiagnosticsHandler.MaxSnippetLength - 15);
        var snippet = UpstreamResponseDiagnosticsHandler.ToSnippet(
            $"<p>{prefix} ada.lovelace@education.gov.uk</p>");

        Assert.NotNull(snippet);
        Assert.True(snippet!.Length <= UpstreamResponseDiagnosticsHandler.MaxSnippetLength);
        Assert.DoesNotContain("ada.lovelace", snippet);
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }

    internal sealed class CapturingLogger : ILogger<UpstreamResponseDiagnosticsHandler>
    {
        public List<(LogLevel Level, Dictionary<string, object?> Properties)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
                return;

            var properties = state is IEnumerable<KeyValuePair<string, object?>> pairs
                ? pairs.ToDictionary(p => p.Key, p => p.Value)
                : [];
            Entries.Add((logLevel, properties));
        }
    }
}
