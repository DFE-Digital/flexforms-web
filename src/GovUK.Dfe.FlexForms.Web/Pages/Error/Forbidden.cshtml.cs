using GovUK.Dfe.FlexForms.Web.Constants;
using GovUK.Dfe.FlexForms.Web.Security;
using GovUK.Dfe.FlexForms.Web.Telemetry;
using Microsoft.AspNetCore.Mvc.RazorPages;
using System.Diagnostics.CodeAnalysis;

namespace GovUK.Dfe.FlexForms.Web.Pages.Error;

/// <summary>
/// Page model for 403 Forbidden error page
/// </summary>
[ExcludeFromCodeCoverage]
public class ForbiddenModel : PageModel
{
    private readonly IConfiguration _configuration;
    private readonly ILogger<ForbiddenModel> _logger;

    public string SupportEmail { get; private set; } = string.Empty;
    public string EmailSubject { get; private set; } = string.Empty;
    public string EmailBody { get; private set; } = string.Empty;
    public string? ErrorId { get; private set; }
    public string? DenialReason { get; private set; }

    /// <summary>
    /// True when the user signed in to a tenant they are not a member of. The dashboard link is
    /// hidden; the page offers a sign-out link so they can end the IdP session and try another account.
    /// </summary>
    public bool IsTenantMembershipDenial { get; private set; }

    public ForbiddenModel(IConfiguration configuration, ILogger<ForbiddenModel> logger)
    {
        _configuration = configuration;
        _logger = logger;
    }

    public void OnGet()
    {
        // "ApiErrorId" now only carries the tenant-membership marker; the reference shown is always 6 digits.
        var denialMarker = TempData["ApiErrorId"] as string;
        DenialReason = TempData["AccessDeniedReason"] as string
            ?? ApplicationAccessMessages.NoAccess;
        IsTenantMembershipDenial = string.Equals(denialMarker, TenantMembershipDenial.ErrorId, StringComparison.Ordinal);

        var carried = ErrorReference.Resolve(HttpContext, TempData);
        ErrorId = carried ?? ErrorReference.GetOrCreate(HttpContext);
        if (carried is null)
        {
            _logger.LogWarning(
                "Access denied page shown. ErrorId={ErrorId} TenantMembershipDenial={TenantMembershipDenial}",
                ErrorId,
                IsTenantMembershipDenial);
        }

        SupportEmail = _configuration["SupportEmail"] ?? "RegionalServices.RG@education.gov.uk";

        var serviceName = _configuration["Layout:ServiceName"] ?? "External Applications";
        EmailSubject = $"Access Denied - {serviceName}";
        EmailBody = $"I was denied access to a page in the {serviceName} service.\n\n" +
                   $"Error Reference: {ErrorId}\n\n" +
                   $"Please provide details about what you were trying to access:";
    }
}
