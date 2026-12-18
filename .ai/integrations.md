# Integrations (Web)

## flexforms-api

Typed clients from `AddExternalApplicationsApiClients`: applications, templates, users, roles, notifications, tenant admin, tokens, hub auth, feedback, reporting export, application owner, platform ledger (`IPlatformLedgerClient`, `GET /v1/admin/platform/ledger/*`, SuperAdmin only; needs Api.Client 0.0.65+ and Contracts 2.0.10+). The Ledger Platform health tab reads Service Bus, Azure Monitor, App Insights, Prism, ClamAV and Graph only through the API (`messaging`, `messaging/dead-letters`, `services`, `exceptions`, `config-changes`, `tenants/{id}/reporting-export`, `prism`, `scanning`, `expiries`, `sign-ins`, `tenant-errors`); Web holds no Azure credentials or Service Bus admin rights for it. The one exception is the optional Ledger Azure sign-in: the browser, not Web, then reads Application Insights and Azure Monitor directly as the signed-in SuperAdmin (`wwwroot/js/ledger/ledger-azure.js`, `docs/Ledger-Azure-Sign-In.md`), using resource ids from the API's `monitoring-targets`.

All business calls: exchanged JWT + `X-Tenant-ID` + `x-correlationId` (+ optional `X-Template-Id` / `X-Application-Reference`).

Exchange failures: the client returns a synthetic 401 `Exchange-401` for token problems, and a 403 `Exchange-403-NoTenantMembership` when exchange is 404 user-not-found or 403 not-a-member. Web handles that in `Security/TenantMembershipDenial.cs` (see `.ai/security.md`). The generated client throws an **untyped** `ExternalApplicationsException` for unexpected 403/404, so read the body from `Response`, not `Result`.

Startup: app-only Entra token → host-config.

## SignalR

Browser connects to **API** `{api-base}/hubs/notifications`, not Web. Ticket via `FrontHubTicketController` → `IHubAuthClient`. Playwright sets `window.Cypress` and the page skips the hub (WebSocket proxy issues). The flag name is left over from the removed Cypress suite.

Cookie lifecycle in `wwwroot/js/notifications.js` (**Verified**): the API ticket is single use for 60s and the `hubauth` cookie lasts 10 minutes. `ensureHubCookie` treats a failed redeem as failure (30s cooldown). If the first start fails (expired session, ticket redeemed too late) or the connection closes after reconnect gives up, `scheduleHubStartRetry` resets `__flexformsHubStarted` and retries with exponential backoff (30s doubling, capped at 10 minutes), only while the tab is visible; a `visibilitychange` back to visible also restarts it. Renewal of a live connection's cookie runs every 8 minutes only while the tab is visible, on `visibilitychange` when the cookie is stale, and on `onreconnecting` so the retry negotiate has a live cookie. The renewal timer and visibility listener are registered once at module level, so retries never stack them. `FrontHubTicketController` returns the API's 401/403 as-is (information log, no exception) when the user's API session has expired.

`/notifications/unread` 403 means the user's API claims have no `Notifications:{email}:Read` for this tenant. It is an API grant problem, not Web (see flexforms-api `.ai/features/notifications-signalr.md`).

## File validation messages (Markdown)

Tenant functions post `message` to the API's file-validation callback; the API stores it raw and it may be Markdown (**Verified**). Web renders it with `Utilities/MarkdownSafe.RenderIntegrationMessage`: Markdig with raw HTML disabled, then an HtmlSanitizer allow-list of `p`, `br`, `strong`, `em`, `code`, `ul`, `ol`, `li` and https `a`, plus GOV.UK classes. No headings. A single paragraph comes back `isInline` so it follows the status label after " — ".

- Server-rendered: upload Status column (`Views/Shared/Fields/_UploadComplexField.cshtml`) and the preview submit check (`Views/Shared/FormEngine/_ApplicationPreview.cshtml`).
- Live (SignalR): `notifications.js` shows the text first, then POSTs it to `FileValidationMessageController` (`/file-validation/message/render`, `[Authorize]` + antiforgery) and swaps in the returned HTML. This covers the Status cell and the file-validation banner. The banner splits the API text into the fixed lead and the detail by matching `metadata.message` at the end of `notification.message`.
- Not rendered: the `/Notifications` list page still shows plain text.

HtmlSanitizer removes disallowed elements **with their text**. That's why `code` is allowed here; adding Markdown features means adding their tags to `SanitizerIntegrationMessage`, or the text disappears.

## Scan results

`Infrastructure/Consumers/ScanResultConsumer.cs` listens to `file-scanner-results`. Handles infected UX (blacklist, strip from session JSON, notify). API consumer deletes storage rows. **Keep both.** Local instance-id filter applies.

## Autocomplete

`IAutocompleteService` + accessible-autocomplete. External establishment APIs (including Academies-style filters `IncludeOnlyAcademies`). Debounce/cancel in-flight requests — historical bug: min-3-chars fired a request per keystroke.

Enter key behaviour lives in `_AutocompleteComplexField.cshtml`: while suggestions are open, Enter is intercepted so it never submits the form. With no arrow-highlighted option it selects the first suggestion. See [`known-pitfalls.md`](known-pitfalls.md) #17.

## GOV.UK Frontend

`GovUk.Frontend.AspNetCore` 4.x — rebrand always on (`Program.cs` comment).

## MassTransit

Configured in bootstrap. Web is a **consumer** of scan results, not the scan publisher.

## Application Insights (usage reporting)

**Verified.** SDK 2.23 (`AddApplicationInsightsTelemetry`), `TenantAwareTelemetryChannel` for per-tenant resources, processors `HealthCheckTelemetryFilter` (drops probes) and `ClientAbortedRequestTelemetryProcessor`, and Serilog → `ExceptionTrackingTelemetryConverter` for traces/exceptions. Sampling: `Telemetry/ErrorPreservingSamplingTelemetryProcessor` replaces the SDK's adaptive sampling (skipped when `ApplicationInsights:EnableAdaptiveSampling` is false). `Register` appends it to the end of the SDK-built chain, after `AutocollectedMetricsExtractor` and `QuickPulseTelemetryProcessor` and just before transmission, where the SDK's own sampler sits, so standard metrics and Live Metrics still count all traffic (known-pitfalls #36). Failed requests, failed dependencies and any item with an `ErrorId` bypass the sampler; `Event` and `Exception` are excluded from it; the rest is sampled as before (5 items/s per replica).

`Telemetry/ReportingTelemetryInitializer.cs` (registered in `Program.cs` after `AddApplicationInsightsTelemetry`, so the SDK's `ai_session`/`ai_user`/synthetic initializers run first) adds:

- `User.AuthenticatedUserId` + `ReportingUserId`: tenant-scoped HMAC-SHA256 of `NameIdentifier` (`ReportingUserIdGenerator`, key `Telemetry:ReportingUserIdKey`). No key, tenant or `NameIdentifier` → no id, never the raw value.
- `SessionId` (and `Session.Id` when the browser `ai_session` did not set it): hash of the ASP.NET session's internal id + `UserActivityTracker` `Session:StartTime`. Bound only when a session cookie exists: early by `ReportingSessionBindingMiddleware` (after auth, before token/activity/permissions middleware; skipped on the first request after sign-in, before the start time is recorded) and again late by `RequestTelemetryEnrichmentMiddleware`, so the request row always has the final value.
- `TenantId` (bound by `TenantConfigurationMiddleware`), `UserType` (existing roles / `service_type=internal`), `ServiceName`, and on requests `IsAuthenticated`, `IsHealthCheck`, `IsStaticResource`, `IsSyntheticTraffic` (true only when known).

`RequestTelemetryEnrichmentMiddleware` puts the same reporting id (not the raw `NameIdentifier`) in the log-scope `UserId`, so traces and exceptions match `user_AuthenticatedId`; `UserEmail` stays masked. Log messages about the signed-in user use `ReportingUserIdGenerator.ForLogging` for `{UserId}`.

The initializer never overwrites existing values and reads only `HttpContext.User`, request path/headers and `ReportingTelemetryItems` (`HttpContext.Items`). Reporting guide and KQL: [`../docs/application-insights-reporting.md`](../docs/application-insights-reporting.md).

## Error references and failed outbound calls

**Verified** (2026-12). One 6-digit reference per failed request, shown to the user and written as `ErrorId` everywhere, so a support ticket's number finds the whole trail. Code: `Telemetry/ErrorReference.cs`.

- **Same number as the API.** When the failure came from the API, the reference *is* the API's CoreLibs `ExceptionResponse.ErrorId` (6 digits by default in CoreLibs `ErrorIdGenerator`), so one search finds Web and API rows. Otherwise Web generates one with the same generator. The API's id is also logged as `ApiErrorId`.
- **Assigned by** (first wins, kept in `HttpContext.Items`): `Services/UpstreamResponseDiagnosticsHandler` (failed call the user will see: non-JSON body, 401, 403, 5xx, transport failure; defers fallback minting if a JSON error body exceeds 64 KB so downstream filters can still adopt `ExceptionResponse.ErrorId`), `ExternalApiPageExceptionFilter` / `ExternalApiMvcExceptionFilter`, `Telemetry/ErrorReferenceLogEnricher` (any exception logged at Warning or above, so the ~270 catch-and-log blocks need no change; never for client aborts), the error pages, and `ErrorReference.RedirectToErrorPage` (middleware and status code pages).
- **Written as `ErrorId`** on every later Serilog event of the request (enricher; a message property `ErrorId` wins), and on request/dependency telemetry by `ReportingTelemetryInitializer` (with `AzureRef` = Front Door `X-Azure-Ref`).
- **Shown** by the error pages, and inline by `TagHelpers/ErrorSummaryReferenceTagHelper`, which appends "quote error reference NNNNNN" to both `<div class="govuk-error-summary">` and `<govuk-error-summary>` (running with `Order = int.MaxValue` after `GovUk.Frontend.AspNetCore`) rendered on a request that has a reference. Ordinary validation errors have no reference, so nothing is added.
- **Across redirects**: `Filters/ErrorReferenceTempDataFilter` writes TempData `ErrorReference` on any redirect result and consumes it on the next rendered page (only with a session cookie: TempData is session-backed). Middleware redirects use `?errorReference=` instead. A carried reference never outlives the next page.

`UpstreamResponseDiagnosticsHandler` (all `IHttpClientFactory` clients, `ConfigureHttpClientDefaults`) logs one line per failed call: status, duration, host + path (ids collapsed, no query), `ResponseOrigin` (`Api` = JSON, `NonApi` = HTML/text from a gateway, firewall or proxy, `NoBody`), `ContentType`, `Server`, `AzureRef`, `UpstreamRequestId`, `ApiErrorId`, and for non-JSON bodies a 500-character text `BodySnippet` (tags stripped, emails masked before truncation). It buffers non-JSON and JSON error bodies (including unknown-length/chunked responses) up to 64 KB so the generated client can still read them. It never changes the response.

Console logs are JSON outside Development (`PiiMaskingTextFormatter.Create`, `Logging:Console:Format` = `json`/`text`), so container console logs carry `ErrorId`, `CorrelationId`, `TenantId`, `ApplicationReference` and `@tr` (trace id = `operation_Id`). Runbook and KQL: [`../docs/application-insights-reporting.md`](../docs/application-insights-reporting.md) (Tracing an error reference). No flexforms-api change is needed for the reference itself.

