using GovUK.Dfe.FlexForms.Web.Telemetry;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Options;

namespace GovUK.Dfe.FlexForms.Web.Filters;

/// <summary>
/// Carries the request's <see cref="ErrorReference"/> across a redirect (post-redirect-get, error
/// pages) in TempData, and consumes a carried reference on the next page that renders, so the error
/// summary there can show it and the reference never outlives that one page. Runs for every MVC and
/// Razor Pages result, including results set by exception filters.
/// </summary>
public sealed class ErrorReferenceTempDataFilter(
    ITempDataDictionaryFactory tempDataFactory,
    IOptions<SessionOptions> sessionOptions) : IAlwaysRunResultFilter
{
    private readonly string _sessionCookieName = sessionOptions.Value.Cookie.Name!;

    public void OnResultExecuting(ResultExecutingContext context)
    {
        var httpContext = context.HttpContext;

        if (IsRedirect(context.Result))
        {
            var reference = ErrorReference.Get(httpContext);
            if (reference is not null)
                tempDataFactory.GetTempData(httpContext)[ErrorReference.TempDataKey] = reference;
            return;
        }

        // TempData is session-backed, and reading the session is a blocking Redis call even for a new
        // session (known pitfall 2). Without a session cookie nothing can have been carried over.
        if (context.Result is PageResult or ViewResult or PartialViewResult
            && httpContext.Request.Cookies.ContainsKey(_sessionCookieName))
        {
            ErrorReference.Resolve(httpContext, tempDataFactory.GetTempData(httpContext));
        }
    }

    public void OnResultExecuted(ResultExecutedContext context)
    {
    }

    private static bool IsRedirect(IActionResult? result) =>
        result is RedirectResult
            or LocalRedirectResult
            or RedirectToPageResult
            or RedirectToActionResult
            or RedirectToRouteResult;
}
