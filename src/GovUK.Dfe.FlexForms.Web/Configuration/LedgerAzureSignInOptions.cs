namespace GovUK.Dfe.FlexForms.Web.Configuration;

/// <summary>
/// Optional "Sign in to Azure" on the Ledger (<c>Ledger:AzureSignIn</c>). When both ids are set, the page signs the
/// SuperAdmin in to Microsoft Entra in the browser and reads Application Insights and Azure Monitor with their own
/// account. Both values are public identifiers (they appear in the page), never secrets: the app registration is a
/// single-page application with no client secret.
/// </summary>
public sealed class LedgerAzureSignInOptions
{
    public const string SectionName = "Ledger:AzureSignIn";

    /// <summary>Application (client) id of the SPA app registration.</summary>
    public string? ClientId { get; set; }

    /// <summary>Directory (tenant) id of the Entra tenant the SuperAdmins' Azure accounts are in.</summary>
    public string? TenantId { get; set; }

    public bool Enabled =>
        Guid.TryParse(ClientId, out var client) && client != Guid.Empty
        && Guid.TryParse(TenantId, out var tenant) && tenant != Guid.Empty;
}
