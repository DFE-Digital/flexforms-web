using GovUK.Dfe.CoreLibs.Http.Logging;
using GovUK.Dfe.CoreLibs.Http.Models;
using GovUK.Dfe.CoreLibs.Http.Utils;
using GovUK.Dfe.FlexForms.Api.Client.Contracts;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.WebUtilities;

namespace GovUK.Dfe.FlexForms.Web.Telemetry;

/// <summary>
/// The 6-digit error reference shown to a user whenever something goes wrong, and written as the
/// <c>ErrorId</c> property on every log line and on the request telemetry of that request.
/// One request has at most one reference. When the failure came from the API, the reference is the
/// API's own <see cref="ExceptionResponse.ErrorId"/> (also 6 digits), so one number finds the Web and
/// the API records. Across a redirect the reference travels in TempData and is consumed by the next
/// page that renders, so it can never reappear on a later, unrelated error.
/// </summary>
public static class ErrorReference
{
    /// <summary>Log and telemetry property name. Same key the API's CoreLibs exception handler uses.</summary>
    public const string PropertyName = LogContextKeys.ErrorId;

    /// <summary>TempData key that carries the reference across a redirect.</summary>
    public const string TempDataKey = "ErrorReference";

    /// <summary>Query string key used where TempData cannot be written (status code pages).</summary>
    public const string QueryKey = "errorReference";

    internal const string ItemKey = "FlexForms.ErrorReference";

    /// <summary>True for exactly six ASCII digits.</summary>
    public static bool IsValid(string? value) =>
        value is { Length: 6 } && value.All(char.IsAsciiDigit);

    /// <summary>The reference already assigned to this request, if any.</summary>
    public static string? Get(HttpContext context)
    {
        lock (context.Items)
        {
            return context.Items.TryGetValue(ItemKey, out var value) ? value as string : null;
        }
    }

    /// <summary>
    /// Returns this request's reference, assigning one if there is none yet: <paramref name="preferred"/>
    /// when it is a valid 6-digit id (for example the API's ErrorId), otherwise a new random one.
    /// </summary>
    public static string GetOrCreate(HttpContext context, string? preferred = null)
    {
        lock (context.Items)
        {
            if (context.Items.TryGetValue(ItemKey, out var existing) && existing is string current)
                return current;

            var reference = IsValid(preferred) ? preferred! : ErrorIdGenerator.GenerateDefault();
            context.Items[ItemKey] = reference;
            return reference;
        }
    }

    /// <summary>
    /// The reference for the page being rendered: this request's own, else one carried over from the
    /// request before (TempData, consumed here), else a valid <c>errorReference</c> query value.
    /// Whatever is found becomes this request's reference, so this page's logs carry it too.
    /// </summary>
    public static string? Resolve(HttpContext context, ITempDataDictionary? tempData)
    {
        var current = Get(context);
        if (current is not null)
        {
            tempData?.Remove(TempDataKey);
            return current;
        }

        if (context.Request.Query.TryGetValue(QueryKey, out var fromQuery) && IsValid(fromQuery.ToString()))
        {
            tempData?.Remove(TempDataKey);
            return GetOrCreate(context, fromQuery.ToString());
        }

        if (tempData is not null && tempData.ContainsKey(TempDataKey))
        {
            var carried = tempData[TempDataKey] as string;
            tempData.Remove(TempDataKey);
            if (IsValid(carried))
                return GetOrCreate(context, carried);
        }

        return null;
    }

    /// <summary>
    /// Redirects to an <c>/Error/*</c> page from middleware, where no MVC result filter runs to carry the
    /// reference in TempData: the reference goes in the query string instead, and one log line records it.
    /// </summary>
    public static string RedirectToErrorPage(
        HttpContext context,
        string errorPagePath,
        ILogger logger,
        string reason,
        string? preferred = null)
    {
        var reference = GetOrCreate(context, preferred);
        logger.LogWarning(
            "Redirecting to error page {ErrorPage}. ErrorId={ErrorId} Reason={Reason} Path={Path}",
            errorPagePath,
            reference,
            reason,
            context.Request.Path.Value);
        context.Response.Redirect(QueryHelpers.AddQueryString(errorPagePath, QueryKey, reference));
        return reference;
    }

    /// <summary>
    /// The API's ErrorId carried by <paramref name="exception"/> or one of its inner exceptions, when it
    /// is a valid 6-digit reference.
    /// </summary>
    public static string? FromException(Exception? exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is ExternalApplicationsException<ExceptionResponse> { Result.ErrorId: var errorId }
                && IsValid(errorId))
            {
                return errorId;
            }
        }

        return null;
    }
}
