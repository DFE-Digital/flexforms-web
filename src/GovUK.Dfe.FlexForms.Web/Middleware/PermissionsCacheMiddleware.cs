using Microsoft.Extensions.Logging.Abstractions;
using GovUK.Dfe.FlexForms.Application.Diagnostics;
using GovUK.Dfe.FlexForms.Web.Constants;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using GovUK.Dfe.FlexForms.Web.Security;
using GovUK.Dfe.FlexForms.Web.Telemetry;
using GovUK.Dfe.FlexForms.Web.Tenancy;
using GovUK.Dfe.FlexForms.Api.Client.Contracts;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Caching.Memory;
using System.Security.Claims;
using Task = System.Threading.Tasks.Task;

namespace GovUK.Dfe.FlexForms.Web.Middleware;

public class PermissionsCacheMiddleware(
    RequestDelegate next,
    IMemoryCache cache,
    IUsersClient usersClient,
    ReportingUserIdGenerator reportingUserIdGenerator)
{
    public const string PermissionsCacheKeyPrefix = "UserPermissions_";

    public async Task InvokeAsync(HttpContext context)
    {
        if (AuthenticationPathExclusions.ShouldSkip(context.Request.Path))
        {
            await next(context);
            return;
        }

        var logger = context.RequestServices.GetService<ILogger<PermissionsCacheMiddleware>>();
        var user = context.User;

        if (user.Identity?.IsAuthenticated == true)
        {
            var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);

            if (!string.IsNullOrEmpty(userId))
            {
                try
                {
                    using var timing = RequestTimings.Measure("permissions refresh");
                    var tenantId = context.RequestServices.GetService<ITenantRequestContext>()?.TenantId;
                    await UserPermissionsCache.RefreshAsync(
                        cache,
                        usersClient,
                        user,
                        logger,
                        context.RequestAborted,
                        forceRefresh: true,
                        tenantId: tenantId);
                    UserPermissionsCache.RemovePermissionClaims(user);

                    var transformation = context.RequestServices.GetRequiredService<IClaimsTransformation>();
                    context.User = await transformation.TransformAsync(user);
                }
                catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
                {
                    logger?.LogDebug("Permissions cache refresh canceled for aborted request {Path}", context.Request.Path);
                    return;
                }
                catch (ExternalApplicationsException ex) when (TenantMembershipDenial.IsMatch(ex))
                {
                    DenyNoTenantMembership(context, logger);
                    return;
                }
                catch (ExternalApplicationsException ex) when (ex.StatusCode == 401)
                {
                    // Real auth failure on a tenant-scoped page. /Error/* is excluded so a prior
                    // 404/400 redirect cannot reach here via a tenant-less Exchange-401.
                    ErrorReference.RedirectToErrorPage(
                        context,
                        "/Error/Forbidden",
                        (ILogger?)logger ?? NullLogger.Instance,
                        "Permissions refresh returned 401",
                        ErrorReference.FromException(ex));
                    return;
                }
                catch (ExternalApplicationsException ex) when (ex.StatusCode == 403 && IsAuthenticationFailure(ex))
                {
                    context.Response.Redirect("/Logout?reason=token_expired");
                    return;
                }
                catch (ExternalApplicationsException ex) when (ex.StatusCode == 403)
                {
                    logger?.LogWarning(
                        ex,
                        "Permission denied fetching permissions for {UserId}",
                        reportingUserIdGenerator.ForLogging(context));
                }
                catch (HttpRequestException ex) when (IsHttpStatus(ex, System.Net.HttpStatusCode.Forbidden))
                {
                    context.Response.Redirect("/Logout?reason=token_expired");
                    return;
                }
                catch (HttpRequestException ex) when (IsHttpStatus(ex, System.Net.HttpStatusCode.Unauthorized))
                {
                    ErrorReference.RedirectToErrorPage(
                        context, "/Error/Forbidden", (ILogger?)logger ?? NullLogger.Instance, "Permissions refresh returned 401");
                    return;
                }
            }
        }

        await next(context);
    }

    /// <summary>
    /// Signed in with a valid identity, but not a member of this tenant. Show the reason on the
    /// Forbidden page and leave the cookie in place so the user can open <c>/Logout</c> and end
    /// the IdP session (signing out the cookie here made that link redirect away unused).
    /// </summary>
    private static void DenyNoTenantMembership(HttpContext context, ILogger? logger)
    {
        logger?.LogWarning(
            "Signed-in user has no membership in tenant {TenantId}; showing access denied",
            context.RequestServices.GetService<ITenantRequestContext>()?.TenantId);

        var tempDataFactory = context.RequestServices.GetService<ITempDataDictionaryFactory>();
        if (tempDataFactory is not null)
        {
            var tempData = tempDataFactory.GetTempData(context);
            tempData["AccessDeniedReason"] = ApplicationAccessMessages.NotAuthorisedForTenant;
            tempData["ApiErrorId"] = TenantMembershipDenial.ErrorId;
            tempData.Save();
        }

        ErrorReference.RedirectToErrorPage(
            context, "/Error/Forbidden", (ILogger?)logger ?? NullLogger.Instance, "No membership in this tenant");
    }

    /// <summary>
    /// NSwag builds <see cref="ExternalApplicationsException.Message"/> as message + status + body,
    /// so substring checks on Message false-positive on unrelated JSON (e.g. a GUID containing "401").
    /// Prefer the typed status on <see cref="HttpRequestException"/> when present.
    /// </summary>
    private static bool IsHttpStatus(HttpRequestException ex, System.Net.HttpStatusCode status) =>
        ex.StatusCode == status;

    private static bool IsAuthenticationFailure(ExternalApplicationsException ex)
    {
        // Use the leading line only — the generated Message appends "Status:" and the response body.
        var message = ex.Message;
        var endOfFirstLine = message.IndexOf('\n');
        if (endOfFirstLine >= 0)
            message = message[..endOfFirstLine];

        return message.Contains("token", StringComparison.OrdinalIgnoreCase)
            || message.Contains("expired", StringComparison.OrdinalIgnoreCase)
            || message.Contains("unauthorized", StringComparison.OrdinalIgnoreCase)
            || message.Contains("Not authenticated", StringComparison.OrdinalIgnoreCase)
            || message.Contains("No user identifier", StringComparison.OrdinalIgnoreCase);
    }
}
