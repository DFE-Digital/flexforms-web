namespace GovUK.Dfe.FlexForms.Application.Admin;

/// <summary>
/// Fallback copy for the Ledger sections when the API gives no message.
/// </summary>
public static class LedgerMessages
{
    public const string OverviewFailed = "Could not load the platform overview.";
    public const string TenantsFailed = "Could not load the tenant list.";
    public const string TenantFailed = "Could not load this tenant.";
    public const string HealthFailed = "Could not load platform health.";
    public const string InvalidRange = "Range must be 24h, 7d or 30d.";
}
