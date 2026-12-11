using GovUK.Dfe.FlexForms.Web.Telemetry;
using Microsoft.AspNetCore.Mvc.RazorPages;
using System.Diagnostics.CodeAnalysis;

namespace GovUK.Dfe.FlexForms.Web.Pages.Error;

/// <summary>
/// Page model for general API errors (e.g., 429 Rate Limit)
/// </summary>
[ExcludeFromCodeCoverage]
public class GeneralModel : PageModel
{
    private readonly IConfiguration _configuration;
    private readonly ILogger<GeneralModel> _logger;

    public string SupportEmail { get; private set; } = string.Empty;
    public string EmailSubject { get; private set; } = string.Empty;
    public string EmailBody { get; private set; } = string.Empty;
    public string? ErrorId { get; private set; }
    public string? ErrorMessage { get; private set; }

    public GeneralModel(IConfiguration configuration, ILogger<GeneralModel> logger)
    {
        _configuration = configuration;
        _logger = logger;
    }

    public void OnGet()
    {
        // Every route here follows a failure, so there is always a reference to quote: the one carried
        // over from the failed request, or a new one (logged) when the page was opened directly.
        var carried = ErrorReference.Resolve(HttpContext, TempData);
        ErrorId = carried ?? ErrorReference.GetOrCreate(HttpContext);
        if (carried is null)
            _logger.LogWarning("General error page shown without a failed request. ErrorId={ErrorId}", ErrorId);

        ErrorMessage = TempData["ErrorMessage"] as string;
        
        // Get support email from configuration
        SupportEmail = _configuration["SupportEmail"] ?? "RegionalServices.RG@education.gov.uk";
        
        // Prepare email subject and body
        var serviceName = _configuration["Layout:ServiceName"] ?? "External Applications";
        EmailSubject = $"Error - {serviceName}";
        EmailBody = $"I encountered an error while using the {serviceName} service.\n\n" +
                   $"Error Reference: {ErrorId}\n" +
                   $"Error Message: {ErrorMessage ?? "N/A"}\n\n" +
                   $"Please provide details about what you were trying to do when the error occurred:";
    }
}
