using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using GovUK.Dfe.FlexForms.Web.Telemetry;

namespace GovUK.Dfe.FlexForms.Web.Services;

/// <summary>
/// Writes one structured log line for every outbound HTTP call that fails, before the generated
/// client turns it into an exception and loses the detail. The line carries the status, duration,
/// path (ids collapsed, no query string), the response's Content-Type, Server, X-Azure-Ref and
/// x-ms-request-id headers, the API's ErrorId when the body is JSON, and a short text snippet when
/// the body is not JSON: that is a gateway, firewall or proxy page, never the API.
/// A failure the user will see (non-API body, 401, 403, 5xx, transport error) gets the request's
/// <see cref="ErrorReference"/>; when the API sent an ErrorId, that becomes the reference.
/// Registered for every IHttpClientFactory client in <c>Program.cs</c>.
/// </summary>
public sealed partial class UpstreamResponseDiagnosticsHandler(
    IHttpContextAccessor httpContextAccessor,
    ILogger<UpstreamResponseDiagnosticsHandler> logger) : DelegatingHandler
{
    /// <summary>Bodies larger than this are not read, so a large download is never buffered.</summary>
    internal const long MaxBodyBytesToRead = 64 * 1024;

    internal const int MaxSnippetLength = 500;

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        HttpResponseMessage response;
        try
        {
            response = await base.SendAsync(request, cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            // Connection, DNS or TLS failure. Timeouts and caller cancellations surface as
            // OperationCanceledException and are logged (or ignored) by whoever made the call.
            var context = httpContextAccessor.HttpContext;
            var reference = context is null ? null : ErrorReference.GetOrCreate(context);
            logger.LogError(
                "Outbound HTTP call failed without a response. {HttpMethod} {Host}{Path} DurationMs={DurationMs} ErrorType={ErrorType} ErrorId={ErrorId}",
                request.Method.Method,
                request.RequestUri?.Host,
                RequestTimingHandler.StepPath(request.RequestUri),
                (long)stopwatch.Elapsed.TotalMilliseconds,
                exception.GetType().Name,
                reference);
            throw;
        }

        if (!response.IsSuccessStatusCode)
        {
            try
            {
                await LogFailureAsync(request, response, stopwatch.Elapsed, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // Diagnostics must never change the outcome of the call.
                logger.LogDebug(exception, "Could not record diagnostics for a failed outbound HTTP call");
            }
        }

        return response;
    }

    private async Task LogFailureAsync(
        HttpRequestMessage request,
        HttpResponseMessage response,
        TimeSpan elapsed,
        CancellationToken cancellationToken)
    {
        var statusCode = (int)response.StatusCode;
        var contentType = response.Content.Headers.ContentType?.ToString();
        var isJson = UpstreamResponseClassifier.IsJsonContentType(contentType);
        var hasBody = response.Content.Headers.ContentLength is > 0
                      || (response.Content.Headers.ContentLength is null && contentType is not null);
        var isNonApi = hasBody && !isJson && contentType is not null;

        var body = await TryReadBodyAsync(response, allowUnknownLength: isNonApi || isJson, cancellationToken);
        var apiErrorId = isJson ? TryReadErrorId(body) : null;
        var snippet = isNonApi ? ToSnippet(body) : null;

        var context = httpContextAccessor.HttpContext;
        var userFacing = isNonApi || statusCode is 401 or 403 || statusCode >= 500;
        // If a JSON error body could not be read (for example larger than MaxBodyBytesToRead),
        // defer assigning a fallback reference so downstream exception filters can still adopt
        // the API's own ErrorId after the generated client parses the body.
        var skippedJsonBody = isJson && hasBody && body is null;
        var reference = context is null
            ? null
            : userFacing && !skippedJsonBody
                ? ErrorReference.GetOrCreate(context, apiErrorId)
                : ErrorReference.Get(context);

        var level = isNonApi || statusCode >= 500
            ? LogLevel.Error
            : statusCode == 403 ? LogLevel.Warning : LogLevel.Information;

        logger.Log(
            level,
            "Outbound HTTP call failed. {HttpMethod} {Host}{Path} StatusCode={StatusCode} DurationMs={DurationMs} ResponseOrigin={ResponseOrigin} ContentType={ContentType} Server={Server} AzureRef={AzureRef} UpstreamRequestId={UpstreamRequestId} ApiErrorId={ApiErrorId} ErrorId={ErrorId} BodySnippet={BodySnippet}",
            request.Method.Method,
            request.RequestUri?.Host,
            RequestTimingHandler.StepPath(request.RequestUri),
            statusCode,
            (long)elapsed.TotalMilliseconds,
            isNonApi ? "NonApi" : isJson ? "Api" : "NoBody",
            contentType,
            GetHeader(response, "Server"),
            GetHeader(response, "X-Azure-Ref"),
            GetHeader(response, "x-ms-request-id"),
            apiErrorId,
            reference,
            snippet);
    }

    /// <summary>
    /// Buffers the body (so the generated client can still read it) and returns it. A body known to be
    /// larger than <see cref="MaxBodyBytesToRead"/> is never read. Unknown-length (chunked) error
    /// responses are buffered up to <see cref="MaxBodyBytesToRead"/> so both gateway pages and chunked
    /// JSON API errors (carrying <c>errorId</c>) are inspected before any fallback reference is minted.
    /// </summary>
    private static async Task<string?> TryReadBodyAsync(
        HttpResponseMessage response,
        bool allowUnknownLength,
        CancellationToken cancellationToken)
    {
        var length = response.Content.Headers.ContentLength;
        if (length is 0 or > MaxBodyBytesToRead || (length is null && !allowUnknownLength))
            return null;

        if (length is not null)
        {
            try
            {
                await response.Content.LoadIntoBufferAsync(MaxBodyBytesToRead, cancellationToken);
            }
            catch (HttpRequestException)
            {
                return null; // Larger than the limit.
            }

            return await response.Content.ReadAsStringAsync(cancellationToken);
        }

        // Unknown-length (chunked) body: read up to MaxBodyBytesToRead + 1 bytes without losing
        // any bytes if the response turns out to exceed the cap.
        var originalContent = response.Content;
        var stream = await originalContent.ReadAsStreamAsync(cancellationToken);
        var limit = (int)MaxBodyBytesToRead;
        var buffer = new byte[limit + 1];
        var totalRead = 0;
        while (totalRead < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(totalRead, buffer.Length - totalRead), cancellationToken);
            if (read == 0)
                break;
            totalRead += read;
        }

        if (totalRead <= limit)
        {
            var replayable = new ByteArrayContent(buffer, 0, totalRead);
            CopyContentHeaders(originalContent, replayable, copyContentLength: false);
            response.Content = replayable;
            await stream.DisposeAsync();
            return await replayable.ReadAsStringAsync(cancellationToken);
        }

        // Larger than MaxBodyBytesToRead: stitch the already-read prefix back in front of the
        // remaining stream so the generated client still receives the complete, uncorrupted body.
        var restored = new StreamContent(new PrefixStream(buffer, totalRead, stream));
        CopyContentHeaders(originalContent, restored, copyContentLength: false);
        response.Content = restored;
        return null;
    }

    private static void CopyContentHeaders(HttpContent source, HttpContent destination, bool copyContentLength)
    {
        foreach (var header in source.Headers)
        {
            if (!copyContentLength && string.Equals(header.Key, "Content-Length", StringComparison.OrdinalIgnoreCase))
                continue;
            destination.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }
    }

    private sealed class PrefixStream(byte[] prefix, int prefixLength, Stream remainder) : Stream
    {
        private int _prefixOffset;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count) =>
            Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            if (_prefixOffset < prefixLength)
            {
                var toCopy = Math.Min(buffer.Length, prefixLength - _prefixOffset);
                prefix.AsSpan(_prefixOffset, toCopy).CopyTo(buffer);
                _prefixOffset += toCopy;
                return toCopy;
            }

            return remainder.Read(buffer);
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_prefixOffset < prefixLength)
            {
                var toCopy = Math.Min(buffer.Length, prefixLength - _prefixOffset);
                prefix.AsSpan(_prefixOffset, toCopy).CopyTo(buffer.Span);
                _prefixOffset += toCopy;
                return ValueTask.FromResult(toCopy);
            }

            return remainder.ReadAsync(buffer, cancellationToken);
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                remainder.Dispose();
            base.Dispose(disposing);
        }

        public override async ValueTask DisposeAsync()
        {
            await remainder.DisposeAsync();
            await base.DisposeAsync();
        }
    }

    internal static string? TryReadErrorId(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return null;

        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                return null;

            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (string.Equals(property.Name, "errorId", StringComparison.OrdinalIgnoreCase)
                    && property.Value.ValueKind == JsonValueKind.String)
                {
                    return property.Value.GetString();
                }
            }
        }
        catch (JsonException)
        {
        }

        return null;
    }

    /// <summary>Tags removed, whitespace collapsed, emails masked, cut to <see cref="MaxSnippetLength"/>.</summary>
    internal static string? ToSnippet(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return null;

        var text = Tags().Replace(body, " ");
        text = Whitespace().Replace(text, " ").Trim();
        text = PiiMasking.MaskEmailsInText(text);
        if (text.Length > MaxSnippetLength)
            text = text[..MaxSnippetLength];

        return text;
    }

    private static string? GetHeader(HttpResponseMessage response, string name)
    {
        if (response.Headers.TryGetValues(name, out var values)
            || response.Content.Headers.TryGetValues(name, out values))
        {
            return string.Join(", ", values);
        }

        return null;
    }

    [GeneratedRegex(@"<(script|style)\b[^>]*>.*?</\1>|<[^>]+>", RegexOptions.IgnoreCase | RegexOptions.Singleline, matchTimeoutMilliseconds: 200)]
    private static partial Regex Tags();

    [GeneratedRegex(@"\s+", RegexOptions.None, matchTimeoutMilliseconds: 200)]
    private static partial Regex Whitespace();
}
