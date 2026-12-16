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
    public const string MessagingFailed = "Could not load Service Bus.";
    public const string ServicesFailed = "Could not load the services.";
    public const string ExceptionsFailed = "Could not load exceptions.";
    public const string ConfigChangesFailed = "Could not load setting changes.";
    public const string ExportFailed = "Could not load this tenant's reporting export settings.";
    public const string InvalidExceptionRange = "Range must be 1h, 24h or 7d.";
}

/// <summary>Messages for opening another tenant from the Ledger (platform handoff).</summary>
public static class PlatformHandoffMessages
{
    public const string CreateFailed = "Could not open this tenant. Try again from the Ledger.";
    public const string BadHostname = "This tenant's hostname cannot be opened from the Ledger.";
    public const string RedeemFailed = "Could not sign you in to this tenant. Open it again from the Ledger.";
    public const string MissingCode = "This page needs a sign-in link from the Ledger.";
}

/// <summary>Messages for opening another tenant from the Ledger (platform handoff).</summary>
public static class PlatformHandoffMessages
{
    public const string CreateFailed = "Could not open this tenant. Try again from the Ledger.";
    public const string BadHostname = "This tenant's hostname cannot be opened from the Ledger.";
    public const string RedeemFailed = "Could not sign you in to this tenant. Open it again from the Ledger.";
    public const string MissingCode = "This page needs a sign-in link from the Ledger.";
}
