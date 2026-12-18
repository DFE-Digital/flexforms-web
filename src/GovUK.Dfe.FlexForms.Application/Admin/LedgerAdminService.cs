using GovUK.Dfe.CoreLibs.Contracts.ExternalApplications.Models.Response;
using GovUK.Dfe.FlexForms.Api.Client.Contracts;
using Microsoft.Extensions.Logging;

namespace GovUK.Dfe.FlexForms.Application.Admin;

/// <summary>
/// One Ledger section: the data, or the HTTP status and message to show in that section's error state.
/// </summary>
public sealed record LedgerSection<T>(T? Data, int StatusCode, string? Error) where T : class
{
    public bool IsSuccess => Data is not null;

    public static LedgerSection<T> Ok(T data) => new(data, 200, null);

    public static LedgerSection<T> Failed(int statusCode, string error) => new(null, statusCode, error);
}

/// <summary>
/// Read-only SuperAdmin Ledger. Each section is loaded on its own so one slow or failing call
/// does not hold up the others. The API caches and shares one cross-tenant snapshot.
/// </summary>
public interface ILedgerAdmin
{
    /// <summary>
    /// Overview for a fixed range (<c>24h</c>, <c>7d</c>, <c>30d</c>) or, when <paramref name="from"/> or
    /// <paramref name="to"/> is given, for that custom range of UTC days. The API validates the dates.
    /// </summary>
    Task<LedgerSection<LedgerOverviewDto>> GetOverviewAsync(
        string? range,
        bool refresh,
        DateOnly? from = null,
        DateOnly? to = null,
        CancellationToken cancellationToken = default);

    Task<LedgerSection<LedgerTenantsDto>> GetTenantsAsync(bool refresh, CancellationToken cancellationToken = default);

    Task<LedgerSection<LedgerTenantDetailDto>> GetTenantAsync(Guid tenantId, bool refresh, CancellationToken cancellationToken = default);

    Task<LedgerSection<LedgerPlatformHealthDto>> GetHealthAsync(bool refresh, CancellationToken cancellationToken = default);

    /// <summary>Service Bus topics, queue depths and hourly throughput (Platform health tab).</summary>
    Task<LedgerSection<LedgerMessagingDto>> GetMessagingAsync(bool refresh, CancellationToken cancellationToken = default);

    /// <summary>Health of every linked service (Platform health tab).</summary>
    Task<LedgerSection<LedgerServicesDto>> GetServicesAsync(bool refresh, CancellationToken cancellationToken = default);

    /// <summary>Exceptions across Application Insights for <c>1h</c>, <c>24h</c> or <c>7d</c>.</summary>
    Task<LedgerSection<LedgerExceptionsDto>> GetExceptionsAsync(string? range, bool refresh, CancellationToken cancellationToken = default);

    /// <summary>Tenant setting changes, newest first, optionally for one tenant and between two UTC days.</summary>
    Task<LedgerSection<LedgerConfigChangesDto>> GetConfigChangesAsync(
        Guid? tenantId,
        DateOnly? from,
        DateOnly? to,
        int? take,
        CancellationToken cancellationToken = default);

    /// <summary>A tenant's reporting (Prism) export settings, for the tenant panel.</summary>
    Task<LedgerSection<LedgerTenantExportDto>> GetTenantExportAsync(Guid tenantId, bool refresh, CancellationToken cancellationToken = default);

    /// <summary>Peeks a monitored subscription's dead-letter queue (read-only, scrubbed by the API).</summary>
    Task<LedgerSection<LedgerDeadLettersDto>> GetDeadLettersAsync(string topic, string subscription, int? take, CancellationToken cancellationToken = default);

    Task<LedgerSection<LedgerPrismDto>> GetPrismAsync(bool refresh, CancellationToken cancellationToken = default);

    Task<LedgerSection<LedgerScanningDto>> GetScanningAsync(bool refresh, CancellationToken cancellationToken = default);

    Task<LedgerSection<LedgerExpiriesDto>> GetExpiriesAsync(bool refresh, CancellationToken cancellationToken = default);

    Task<LedgerSection<LedgerSignInsDto>> GetSignInsAsync(bool refresh, CancellationToken cancellationToken = default);

    /// <summary>The Azure resources the Ledger reads, for the page's reads with the SuperAdmin's own Azure sign-in.</summary>
    Task<LedgerSection<LedgerMonitoringTargetsDto>> GetMonitoringTargetsAsync(CancellationToken cancellationToken = default);

    Task<LedgerSection<LedgerTenantErrorsDto>> GetTenantErrorsAsync(string? range, bool refresh, CancellationToken cancellationToken = default);

    /// <summary>What each service runs and which client and contracts Web was built with, flagging drift against the API.</summary>
    Task<LedgerSection<LedgerVersionsView>> GetVersionsAsync(bool refresh, CancellationToken cancellationToken = default);
}

public sealed class LedgerAdminService(
    IPlatformLedgerClient ledgerClient,
    ILogger<LedgerAdminService> logger) : ILedgerAdmin
{
    public static readonly IReadOnlyList<string> Ranges = ["24h", "7d", "30d"];

    public Task<LedgerSection<LedgerOverviewDto>> GetOverviewAsync(
        string? range,
        bool refresh,
        DateOnly? from = null,
        DateOnly? to = null,
        CancellationToken cancellationToken = default)
    {
        if (from is not null || to is not null)
        {
            return LoadAsync(
                () => ledgerClient.GetLedgerOverviewAsync(null, refresh, ToDate(from), ToDate(to), cancellationToken),
                LedgerMessages.OverviewFailed,
                "custom overview");
        }

        var normalised = string.IsNullOrWhiteSpace(range) ? "7d" : range.Trim().ToLowerInvariant();
        if (!Ranges.Contains(normalised))
            return Task.FromResult(LedgerSection<LedgerOverviewDto>.Failed(400, LedgerMessages.InvalidRange));

        return LoadAsync(
            () => ledgerClient.GetLedgerOverviewAsync(normalised, refresh, cancellationToken: cancellationToken),
            LedgerMessages.OverviewFailed,
            "overview");
    }

    public Task<LedgerSection<LedgerTenantsDto>> GetTenantsAsync(bool refresh, CancellationToken cancellationToken = default) =>
        LoadAsync(() => ledgerClient.GetLedgerTenantsAsync(refresh, cancellationToken), LedgerMessages.TenantsFailed, "tenants");

    public Task<LedgerSection<LedgerTenantDetailDto>> GetTenantAsync(Guid tenantId, bool refresh, CancellationToken cancellationToken = default) =>
        LoadAsync(() => ledgerClient.GetLedgerTenantDetailAsync(tenantId, refresh, cancellationToken), LedgerMessages.TenantFailed, "tenant detail");

    public Task<LedgerSection<LedgerPlatformHealthDto>> GetHealthAsync(bool refresh, CancellationToken cancellationToken = default) =>
        LoadAsync(() => ledgerClient.GetLedgerPlatformHealthAsync(refresh, cancellationToken), LedgerMessages.HealthFailed, "health");

    public static readonly IReadOnlyList<string> ExceptionRanges = ["1h", "24h", "7d"];

    public Task<LedgerSection<LedgerMessagingDto>> GetMessagingAsync(bool refresh, CancellationToken cancellationToken = default) =>
        LoadAsync(() => ledgerClient.GetLedgerMessagingAsync(refresh, cancellationToken), LedgerMessages.MessagingFailed, "messaging");

    public Task<LedgerSection<LedgerServicesDto>> GetServicesAsync(bool refresh, CancellationToken cancellationToken = default) =>
        LoadAsync(() => ledgerClient.GetLedgerServicesAsync(refresh, cancellationToken), LedgerMessages.ServicesFailed, "services");

    public Task<LedgerSection<LedgerExceptionsDto>> GetExceptionsAsync(string? range, bool refresh, CancellationToken cancellationToken = default)
    {
        var normalised = string.IsNullOrWhiteSpace(range) ? "24h" : range.Trim().ToLowerInvariant();
        if (!ExceptionRanges.Contains(normalised))
            return Task.FromResult(LedgerSection<LedgerExceptionsDto>.Failed(400, LedgerMessages.InvalidExceptionRange));

        return LoadAsync(() => ledgerClient.GetLedgerExceptionsAsync(normalised, refresh, cancellationToken), LedgerMessages.ExceptionsFailed, "exceptions");
    }

    public Task<LedgerSection<LedgerConfigChangesDto>> GetConfigChangesAsync(
        Guid? tenantId,
        DateOnly? from,
        DateOnly? to,
        int? take,
        CancellationToken cancellationToken = default) =>
        LoadAsync(() => ledgerClient.GetLedgerConfigChangesAsync(tenantId, ToDate(from), ToDate(to), take, cancellationToken),
            LedgerMessages.ConfigChangesFailed, "config changes");

    public Task<LedgerSection<LedgerTenantExportDto>> GetTenantExportAsync(Guid tenantId, bool refresh, CancellationToken cancellationToken = default) =>
        LoadAsync(() => ledgerClient.GetLedgerTenantReportingExportAsync(tenantId, refresh, cancellationToken), LedgerMessages.ExportFailed, "reporting export");

    public Task<LedgerSection<LedgerDeadLettersDto>> GetDeadLettersAsync(
        string topic, string subscription, int? take, CancellationToken cancellationToken = default) =>
        string.IsNullOrWhiteSpace(topic) || string.IsNullOrWhiteSpace(subscription)
            ? Task.FromResult(LedgerSection<LedgerDeadLettersDto>.Failed(400, LedgerMessages.DeadLettersFailed))
            : LoadAsync(() => ledgerClient.GetLedgerDeadLettersAsync(topic.Trim(), subscription.Trim(), take, cancellationToken),
                LedgerMessages.DeadLettersFailed, "dead letters");

    public Task<LedgerSection<LedgerPrismDto>> GetPrismAsync(bool refresh, CancellationToken cancellationToken = default) =>
        LoadAsync(() => ledgerClient.GetLedgerPrismAsync(refresh, cancellationToken), LedgerMessages.PrismFailed, "reporting");

    public Task<LedgerSection<LedgerScanningDto>> GetScanningAsync(bool refresh, CancellationToken cancellationToken = default) =>
        LoadAsync(() => ledgerClient.GetLedgerScanningAsync(refresh, cancellationToken), LedgerMessages.ScanningFailed, "scanning");

    public Task<LedgerSection<LedgerExpiriesDto>> GetExpiriesAsync(bool refresh, CancellationToken cancellationToken = default) =>
        LoadAsync(() => ledgerClient.GetLedgerExpiriesAsync(refresh, cancellationToken), LedgerMessages.ExpiriesFailed, "expiries");

    public Task<LedgerSection<LedgerSignInsDto>> GetSignInsAsync(bool refresh, CancellationToken cancellationToken = default) =>
        LoadAsync(() => ledgerClient.GetLedgerSignInsAsync(refresh, cancellationToken), LedgerMessages.SignInsFailed, "sign-ins");

    public Task<LedgerSection<LedgerMonitoringTargetsDto>> GetMonitoringTargetsAsync(CancellationToken cancellationToken = default) =>
        LoadAsync(() => ledgerClient.GetLedgerMonitoringTargetsAsync(cancellationToken), LedgerMessages.TargetsFailed, "monitoring targets");

    public Task<LedgerSection<LedgerTenantErrorsDto>> GetTenantErrorsAsync(string? range, bool refresh, CancellationToken cancellationToken = default)
    {
        var normalised = string.IsNullOrWhiteSpace(range) ? "24h" : range.Trim().ToLowerInvariant();
        if (!ExceptionRanges.Contains(normalised))
            return Task.FromResult(LedgerSection<LedgerTenantErrorsDto>.Failed(400, LedgerMessages.InvalidExceptionRange));

        return LoadAsync(() => ledgerClient.GetLedgerTenantErrorsAsync(normalised, refresh, cancellationToken),
            LedgerMessages.TenantErrorsFailed, "tenant errors");
    }

    public async Task<LedgerSection<LedgerVersionsView>> GetVersionsAsync(bool refresh, CancellationToken cancellationToken = default)
    {
        var health = GetHealthAsync(refresh, cancellationToken);
        var services = GetServicesAsync(refresh, cancellationToken);
        await Task.WhenAll(health, services);
        var h = await health;
        if (h.Data is null) return LedgerSection<LedgerVersionsView>.Failed(h.StatusCode, LedgerMessages.VersionsFailed);
        return LedgerSection<LedgerVersionsView>.Ok(LedgerVersions.Build(h.Data, (await services).Data));
    }

    private async Task<LedgerSection<T>> LoadAsync<T>(Func<Task<T>> call, string fallback, string section) where T : class
    {
        try
        {
            var data = await call();
            return data is null
                ? LedgerSection<T>.Failed(502, fallback)
                : LedgerSection<T>.Ok(data);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to load the Ledger {Section}", section);
            return LedgerSection<T>.Failed(StatusOf(ex), AdminApiErrorMapper.Format(ex, fallback));
        }
    }

    private static DateTime? ToDate(DateOnly? day) => day?.ToDateTime(TimeOnly.MinValue);

    private static int StatusOf(Exception ex) =>
        ex is ExternalApplicationsException { StatusCode: 400 or 403 or 404 } apiEx ? apiEx.StatusCode : 502;
}
