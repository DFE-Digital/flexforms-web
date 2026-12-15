using System.Globalization;
using GovUK.Dfe.FlexForms.Api.Client.Contracts;
using Microsoft.Extensions.Logging;

namespace GovUK.Dfe.FlexForms.Application.Admin;

/// <summary>A single-use handoff code and the hostname it must be redeemed on.</summary>
public sealed record PlatformHandoffTicket(string Code, string Hostname);

/// <summary>The SuperAdmin's handed-off session for the current tenant.</summary>
/// <param name="Assertion">Subject token for token exchange. Only the API can read it; never log or show it.</param>
public sealed record PlatformHandoffSession(string Email, string Name, string Assertion, DateTimeOffset ExpiresAtUtc);

/// <summary>
/// Platform handoff: a SuperAdmin on the Ledger opens another tenant's site already signed in, whatever sign-in
/// method that tenant uses. The API issues and redeems the code, checks the user is a platform SuperAdmin and
/// audits both steps; see Web <c>.ai/features/auth-and-bootstrap.md</c> (Platform handoff).
/// </summary>
public interface IPlatformHandoff
{
    /// <summary>Asks the API for a code that opens <paramref name="tenantId"/>. SuperAdmin only (the API checks).</summary>
    Task<LedgerSection<PlatformHandoffTicket>> CreateAsync(Guid tenantId, CancellationToken cancellationToken = default);

    /// <summary>Redeems a code in the current tenant. <paramref name="host"/> is the request's host.</summary>
    Task<LedgerSection<PlatformHandoffSession>> RedeemAsync(string? code, string host, CancellationToken cancellationToken = default);
}

public sealed class PlatformHandoffService(
    IPlatformLedgerClient ledgerClient,
    ITokensClient tokensClient,
    ILogger<PlatformHandoffService> logger) : IPlatformHandoff
{
    public async Task<LedgerSection<PlatformHandoffTicket>> CreateAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await ledgerClient.CreateLedgerTenantHandoffAsync(tenantId, cancellationToken);
            if (response is null
                || !response.TryGetValue("code", out var code) || string.IsNullOrWhiteSpace(code)
                || !response.TryGetValue("hostname", out var hostname))
            {
                return LedgerSection<PlatformHandoffTicket>.Failed(502, PlatformHandoffMessages.CreateFailed);
            }

            if (!IsSafeHostname(hostname))
            {
                logger.LogWarning("Refusing platform handoff to tenant {TenantId}: unusable hostname", tenantId);
                return LedgerSection<PlatformHandoffTicket>.Failed(400, PlatformHandoffMessages.BadHostname);
            }

            return LedgerSection<PlatformHandoffTicket>.Ok(new PlatformHandoffTicket(code, hostname.Trim()));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to create a platform handoff to tenant {TenantId}", tenantId);
            return LedgerSection<PlatformHandoffTicket>.Failed(StatusOf(ex), AdminApiErrorMapper.Format(ex, PlatformHandoffMessages.CreateFailed));
        }
    }

    public async Task<LedgerSection<PlatformHandoffSession>> RedeemAsync(string? code, string host, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(code))
            return LedgerSection<PlatformHandoffSession>.Failed(400, PlatformHandoffMessages.MissingCode);

        try
        {
            var response = await tokensClient.RedeemPlatformHandoffAsync(
                new Dictionary<string, string> { ["code"] = code.Trim(), ["hostname"] = host },
                cancellationToken);

            if (response is null
                || !response.TryGetValue("email", out var email) || string.IsNullOrWhiteSpace(email)
                || !response.TryGetValue("assertion", out var assertion) || string.IsNullOrWhiteSpace(assertion)
                || !response.TryGetValue("expiresAtUtc", out var expires)
                || !DateTimeOffset.TryParse(expires, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var expiresAt))
            {
                return LedgerSection<PlatformHandoffSession>.Failed(502, PlatformHandoffMessages.RedeemFailed);
            }

            response.TryGetValue("name", out var name);
            return LedgerSection<PlatformHandoffSession>.Ok(new PlatformHandoffSession(
                email.Trim(),
                string.IsNullOrWhiteSpace(name) ? email.Trim() : name.Trim(),
                assertion,
                expiresAt));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Never log the code: it is a credential until it expires.
            logger.LogWarning(ex, "Platform handoff redemption failed on {Host}", host);
            return LedgerSection<PlatformHandoffSession>.Failed(StatusOf(ex), AdminApiErrorMapper.Format(ex, PlatformHandoffMessages.RedeemFailed));
        }
    }

    /// <summary>A bare DNS name or IP, optionally with a port: nothing that could change where the browser goes.</summary>
    public static bool IsSafeHostname(string? hostname)
    {
        if (string.IsNullOrWhiteSpace(hostname))
            return false;

        var value = hostname.Trim();
        if (value.IndexOfAny(['/', '\\', '@', '?', '#', ' ', '\t']) >= 0)
            return false;

        return Uri.TryCreate($"https://{value}/", UriKind.Absolute, out var uri)
            && uri.HostNameType is UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6
            && string.IsNullOrEmpty(uri.UserInfo)
            && uri.AbsolutePath == "/";
    }

    private static int StatusOf(Exception ex) =>
        ex is ExternalApplicationsException { StatusCode: 400 or 403 or 404 } apiEx ? apiEx.StatusCode : 502;
}
