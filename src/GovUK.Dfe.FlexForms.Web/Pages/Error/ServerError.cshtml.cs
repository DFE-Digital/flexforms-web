using GovUK.Dfe.FlexForms.Web.Telemetry;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using System.Diagnostics.CodeAnalysis;

namespace GovUK.Dfe.FlexForms.Web.Pages.Error;

/// <summary>
/// Page model for 500 Internal Server Error page. Reached by redirect (exception filters, status code
/// pages) or by <c>UseExceptionHandler</c> re-executing the failed request, which keeps the failed
/// request's method: a failed POST arrives here as a POST, without a valid antiforgery token.
/// </summary>
[ExcludeFromCodeCoverage]
[IgnoreAntiforgeryToken]
public class ServerErrorModel : PageModel
{
    private readonly IConfiguration _configuration;
    private readonly ILogger<ServerErrorModel> _logger;

    public string SupportEmail { get; private set; } = string.Empty;
    public string EmailSubject { get; private set; } = string.Empty;
    public string EmailBody { get; private set; } = string.Empty;
    public string? ErrorId { get; private set; }

    public ServerErrorModel(IConfiguration configuration, ILogger<ServerErrorModel> logger)
    {
        _configuration = configuration;
        _logger = logger;
    }

    public void OnGet() => Prepare();

    public void OnPost() => Prepare();

    private void Prepare()
    {
        // Re-executed by UseExceptionHandler: same request, so the reference the failure already got
        // (from the logged exception) is still on HttpContext. Otherwise it came with the redirect.
        var exceptionFeature = HttpContext.Features.Get<IExceptionHandlerPathFeature>();
        var carried = ErrorReference.Resolve(HttpContext, TempData);
        ErrorId = carried
                  ?? ErrorReference.GetOrCreate(HttpContext, ErrorReference.FromException(exceptionFeature?.Error));

        SupportEmail = _configuration["SupportEmail"] ?? "RegionalServices.RG@education.gov.uk";

        var serviceName = _configuration["Layout:ServiceName"] ?? "External Applications";
        EmailSubject = $"Server Error - {serviceName}";
        EmailBody = $"I encountered a server error while using the {serviceName} service.\n\n" +
                   $"Error Reference: {ErrorId}\n\n" +
                   $"Please provide details about what you were trying to do when the error occurred:";

        _logger.LogError(
            "Server error page shown. ErrorId={ErrorId} Path={Path} FailedPath={FailedPath} ExceptionType={ExceptionType} Source={Source}",
            ErrorId,
            HttpContext.Request.Path.Value,
            exceptionFeature?.Path,
            exceptionFeature?.Error.GetType().Name,
            exceptionFeature is not null ? "UnhandledException" : carried is not null ? "Redirect" : "NoFailedRequest");
    }
}
