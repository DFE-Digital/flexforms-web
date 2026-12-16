namespace GovUK.Dfe.FlexForms.Web.Security;

/// <summary>
/// Names for a platform handoff session: a SuperAdmin signed in from the Ledger rather than through this
/// tenant's own sign-in. See <c>.ai/features/auth-and-bootstrap.md</c> (Platform handoff).
/// </summary>
public static class PlatformHandoffDefaults
{
    /// <summary>
    /// Authentication type of the handed-off identity. Api.Client's <c>TokenStateManager</c> picks the token
    /// strategy by this name, so it must match <see cref="PlatformHandoffAuthenticationStrategy.SchemeName"/>.
    /// </summary>
    public const string AuthenticationType = "PlatformHandoff";

    /// <summary>Claim present (value <c>true</c>) only on handed-off sessions.</summary>
    public const string MarkerClaimType = "ff_platform_handoff";

    /// <summary>When the handed-off session ends (Unix seconds, UTC).</summary>
    public const string ExpiresClaimType = "ff_platform_handoff_exp";

    /// <summary>Test Authentication tenants authenticate from the session, so the flag and expiry live there too.</summary>
    public const string SessionFlagKey = "TestAuth:PlatformHandoff";
    public const string SessionExpiresKey = "TestAuth:PlatformHandoffExpires";

    public const string PagePath = "/platform-handoff";

    public static bool IsHandoff(System.Security.Claims.ClaimsPrincipal? user)
        => user?.HasClaim(MarkerClaimType, "true") == true;
}
