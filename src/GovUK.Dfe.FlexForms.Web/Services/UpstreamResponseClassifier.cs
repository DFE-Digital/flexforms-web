using GovUK.Dfe.FlexForms.Api.Client.Contracts;

namespace GovUK.Dfe.FlexForms.Web.Services;

/// <summary>
/// Tells an answer from the FlexForms API (JSON, normally an <c>ExceptionResponse</c>) apart from one
/// written by something in front of it: the Application Gateway / Front Door firewall, a proxy or the
/// container platform. Those answer with HTML or plain text, so the generated client cannot read the
/// body and throws an untyped <see cref="ExternalApplicationsException"/> with an empty <c>Response</c>.
/// A firewall 403 must never be shown as "you do not have permission".
/// </summary>
public static class UpstreamResponseClassifier
{
    public static bool IsJsonContentType(string? contentType) =>
        !string.IsNullOrWhiteSpace(contentType)
        && (contentType.Contains("/json", StringComparison.OrdinalIgnoreCase)
            || contentType.Contains("+json", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// True when the failed call's response had a body that was not JSON, so the API did not write it.
    /// A response with no Content-Type is not classed as non-API: synthetic client responses have none.
    /// </summary>
    public static bool IsNonApiResponse(ExternalApplicationsException exception)
    {
        if (exception is ExternalApplicationsException<GovUK.Dfe.CoreLibs.Http.Models.ExceptionResponse> { Result: not null })
            return false;

        var contentType = GetHeader(exception.Headers, "Content-Type");
        return !string.IsNullOrWhiteSpace(contentType) && !IsJsonContentType(contentType);
    }

    public static string? GetHeader(
        IReadOnlyDictionary<string, IEnumerable<string>>? headers,
        string name)
    {
        if (headers is null)
            return null;

        foreach (var (key, values) in headers)
        {
            if (string.Equals(key, name, StringComparison.OrdinalIgnoreCase))
                return values is null ? null : string.Join(", ", values);
        }

        return null;
    }
}
