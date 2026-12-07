using System.Text.Json;
using Microsoft.Playwright;

namespace GovUK.Dfe.FlexForms.PlaywrightTests.Api;

public static class TenantAdmin
{
    private const string WebTarget = "Web";
    private const string ApplicationTerminologyCategory = "ApplicationTerminology";

    private static Task UpsertSafeSettingAsync(
        IAPIRequestContext request,
        string tenantId,
        string category,
        string settingsJson) =>
        ApiBase.ApiRequestAsync<object>(
            request,
            $"/v1/admin/tenants/{tenantId}/safe-settings",
            method: "PUT",
            data: new
            {
                Category = category,
                Target = WebTarget,
                SettingsJson = ApiBase.EncodeJson(settingsJson),
                IsSecret = false,
            });

    public static Task RefreshTenantSettingsAsync(IAPIRequestContext request) =>
        ApiBase.ApiRequestAsync<object>(
            request,
            $"/v1/admin/tenants/refresh",
            method: "POST");

    public static Task RestoreApplicationTerminologyAsync(
        IAPIRequestContext request,
        string tenantId,
        string singular,
        string plural) =>
        UpsertSafeSettingAsync(
            request,
            tenantId,
            ApplicationTerminologyCategory,
            JsonSerializer.Serialize(new { Singular = singular, Plural = plural }));
}