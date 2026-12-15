# Feature: Admin and Template Studio

## 1. Purpose

Tenant Admin hub: templates, users, roles, settings, event mappings, new tenant, reporting export, custom status labels.

## 2. Entry points

- `Pages/Admin/*` thin PageModels
- `Application/Admin/*` use cases
- Template Studio: `Pages/Admin/TemplateStudio.cshtml.cs`, `wwwroot/js/template-studio/`
- Event mappings: `EventMappingsAdminService`, `SchemaEventDefinitionProvider`

## 3. Flow

PageModel → Admin service → Api.Client. PRG + TempData. Errors via `AdminApiErrorMapper` / `ExternalApiPageExceptionFilter`.

Template Studio loads/saves template JSON through API version endpoints. Feature flag `TemplateStudio` in FeatureManagement Target **Web**. A search question's **Name in a sentence** writes `complexField.label` and overrides that search field's FormEngine Label. **Confirmation heading** writes `confirmationTitle`; blank keeps "Is this the right {name}?". An upload question's **File check status text** writes `complexField.validationStatusText` (`template-studio.js` `uploadStatusTextSettings`); blank boxes keep the defaults and the object is removed when all are blank. A radios option's **Hint (optional)** writes `options[].tooltip` (`optionForm` in `template-studio.js`); the field is shown for radios only, and a blank hint removes the key.

Text blocks (**Verified**): each page lists **Questions** and **Text blocks** separately; **Add text block** creates `dynamic-text-display` (`newTextBlock()`). `textBlockInspector`: block name, form markdown with **Insert placeholder** (`placeholderInsertChoices(path)` — grouped question ids as `{field.<fieldId>}`, scoped by `answerScope(path)`: a block on an ordinary task page is offered only top-level questions, a block inside a repeatable list or repeated pages is offered top-level questions plus that one list's own, because list questions are stored inside the list; plus **Signed in user** `{user.fullName}` / `{user.email}`; insert via `insertTextAtSelection`), **Show on preview page**, optional preview heading and body (placeholder insert on form text and preview body only, not preview heading). No Rules accordion on text blocks. Save validation must include the type in `TemplateValidationService.SupportedFieldTypes`.

Cache invalidation after admin changes (**Verified**) reaches every replica: settings pages call `ITenantConfigurationInvalidator` (in-memory tenant config, broadcast over Redis); templates and custom status labels use the two-level cache (memory, then Redis), so template saves (Template Manager, Template Studio), both **Clear all** handlers and status-label saves call `ITwoLevelCache.RemoveAsync` (templates via `ITemplateCacheInvalidator`), which deletes the Redis copy and drops the memory copy on every replica. **Clear All Sessions & Caches** clears only the admin's own session plus the selected template's cache entry. See `.ai/known-pitfalls.md` items 23–24.

## 4. Other repos

API templates, users, roles, tenant admin, reporting export proxy to Prism.

## 5. Rules

SuperAdmin-only Tenant Settings categories. Reporting acknowledgement on template save. `retiredFields` when editing live templates (manuals + API policy).

Authenticator app setup codes (**Verified**): `/admin/user-manager/authenticator-code` (`UserManagerAuthenticatorCodeModel` → `TestAuthAuthenticatorCodeAdminService`, `CanManageUsersPolicy`) creates a one-time Test Authentication setup code for an email. It returns 404 and its Edit user link is hidden unless Test Authentication is active. The code is shown once, never stored by Web, and the API decides who may create one (only SuperAdmin for another administrator) and audits it; the API message is shown as-is via `AdminApiErrorMapper`. See `.ai/security.md` and the Tenant Admin manual section 8.8. Sign-in locks (**Verified**): where Test Authentication is active, Edit user (`UserManagerEditModel`) shows a **Sign-in lock** section loaded through `ITestAuthSignInLockAdmin` → `TestAuthSignInLockAdminService` → `IUsersClient.GetTestAuthSignInLockAsync`. It is a separate form from role and form access, with its own handlers: `OnPostSignInLockAsync` (checkbox **Lock this user out of sign-in** → `SetTestAuthSignInLockAsync`) and `OnPostClearTemporaryLockoutAsync` (**Unlock now** → `ClearTestAuthTemporaryLockoutAsync`), each redirecting back to the page with the message in TempData. The checkbox only reflects the administrator lock, never the temporary authenticator lockout, and `SetLockAsync` re-reads the current lock and does nothing when it already matches, so saving cannot turn a temporary lockout into a permanent one. The API decides who may lock whom and audits every change. See `.ai/security.md` and the Tenant Admin manual section 8.9. The Admin hub's Users & Roles card also has an **Authenticator app** button to `/TestAuthenticator` (the admin's own enrolment), shown only when Test Authentication is active; it is not in the main navigation.

Template access for template managers and user managers (**Verified**): users with `Template:*:Manage` or `User:*:Manage` get the full tenant catalogue from the API (`GetAccessibleTemplatesQueryHandler` includes `CanManageUsers` so User Managers can assign forms on Add/Edit user), but may only work in templates they have been given. `AdminAccessHelper.HasTemplateAccess` is true for Admin/SuperAdmin; for a template manager or user manager it needs a `Template:{id}:Read`/`Write` claim or `Template:Any:Read`/`Write` (Manage alone does not count). Everyone else is not filtered: the API already returned only their templates, and Caseworkers (`Application:Any:Read`) have no Template grants at all.

User Manager for non-admin delegates (**Verified**): `GET /v1/Roles` is Admin/SuperAdmin only. `UserManagerAddAdminService` and `UserManagerEditAdminService` catch 403 from `rolesClient.ListAsync` without recording an error and fall back to `UserManagerAssignableRoles` (and Edit keeps the target user's current role selectable during both `LoadAsync` and `LoadForUpdateAsync` so custom-role users can be saved).

Two checks, on purpose: `HasTemplateAccess` gates template **management** (Admin table, Template Studio, custom statuses). `CanOpenTemplate` gates **entering** a template's applications (Choose a form, `TemplateSelectionMiddleware`) and also passes anyone with `CanReadAnyApplication`, so a Caseworker who is also a template manager keeps their application access. Templates without access are shown disabled with `AdminAccessHelper.NoTemplateAccessText`, and the server ignores them if posted, in:

- Admin hub "Tenant templates" table — Open/Preview and Make live/not live are disabled; the handlers reject them too
- `/templates` (Choose a form) — `Pages/Templates/Index.cshtml(.cs)`, using `CanOpenTemplate`
- Template Studio "Choose a template to edit" — also skipped when opening the session template or the first template
- Custom status labels (`CustomStatusLabelOverrides`) — a query/session template without access is treated as no selection
- `TemplateSelectionMiddleware` — auto-select and `?templateId=` only consider templates that pass `CanOpenTemplate`

This is a UI rule. The API is the authority for what each call allows.

Template Studio for non-admins (**Verified**): `GET /v1/Roles` is Admin/SuperAdmin only, so `TemplateStudioModel` skips it and sends `canChooseContributorRole: false`; the JS shows a note instead of the contributor-role picker and keeps the saved `contributorRoleId`, even if invitations are turned off and on again. The application count needs `CanReadAnyApplication`, so it is skipped and sent as unknown (`null`), which Template Studio treats as "in use".

Contributor role labels (**Verified**): “User (can edit this {singular})” / “{role} (view-only on this {singular})” and the invite-page “View/Change this {singular}” checkboxes use the template’s `displayCopy.terminology.singular`, else Organisation `ApplicationTerminology:Singular`, else `application`. Studio gets the organisation fallback as `organisationTerminologySingular` in `StudioDataJson`; the invite page sets `ITemplateCopyContext` from the loaded template so `ITemplateDisplayCopy.Singular` resolves correctly.

Template Studio front end (**Verified**): GOV.UK components that `template-studio.js` draws (accordions, radios, checkboxes, error summaries, banners) are started by `enhance()`, which waits for its own GOV.UK Frontend import if that hasn't finished yet (see `.ai/known-pitfalls.md` #22).

Template Studio preview (**Verified**): the preview keeps its template and answers in session only, so they can be lost to overlapping requests (see `.ai/known-pitfalls.md` #21).

Ledger (**Verified**, 2026-12-15): `/ledger` (`Pages/Admin/Ledger.cshtml(.cs)`, `[Authorize(CanManagePlatformTenantsPolicy)]`, SuperAdmin only) is a read-only, cross-tenant monitoring dashboard: health strip (API version, config source, each EA database's reachability, latency and pending outbox), KPI tiles and a created/submitted chart for 24h/7d/30d, "Needs attention" (every tenant's failed or warning checks), tenant cards with a 14-day line, and a tenant detail panel. It is a standalone dark page (`Layout = null`, `wwwroot/css/ledger.css`), not a GOV.UK page. The page renders empty sections; `wwwroot/js/ledger/ledger.js` loads each from its own JSON handler (`?handler=Health|Overview|Tenants|Tenant`) so each shows its own loading, error and retry state. **Refresh** reloads every section with `refresh=true`. Range pills are 24h, 7d, 30d and **Custom**: Custom opens a from/to date panel (quick ranges: 90 days, 6 months, 12 months, this year); the script checks the dates the same way the API does (both set, from ≤ to, to not in the future, at most 366 days) before sending `from`/`to` instead of `range`. The chosen range and tenant are kept in the address hash (`#from=…&to=…&tenant=…`, or `#range=30d`), so a link reopens the same view. The page is the same whichever tenant host serves it: there is no link to the current tenant's Admin; instead the tenant detail panel links to **that** tenant's `/admin` on its first hostname (this page's scheme, and port when the hostname has none), in a new tab, where the SuperAdmin may need to sign in. The script builds every node with `textContent` (no `innerHTML`) and has no inline handlers, so it fits the CSP. Handlers call `ILedgerAdmin` → `LedgerAdminService` → `IPlatformLedgerClient` (`AdminApiErrorMapper` copy; 400/403/404 are kept and anything else is 502). The API owns the data, caching and SuperAdmin check: see API `.ai/features/platform-ledger.md`. To serve it on its own hostname (for example `dashboard.<env>-flexforms...`), add that hostname to the TenantHostnames of the tenant SuperAdmins sign in to; no code change is needed. The Admin hub shows a **Ledger** button to SuperAdmins.

## 6. Edge cases

Wrong FeatureManagement Target. EventMappings ≠ Prism contract.

New tenant (**Verified**): `/admin/new-tenant` (`NewTenantModel` → `NewTenantAdminService`, SuperAdmin only) no longer clones. `BuildDraft` prefills only the minimum rows from the current tenant: ConnectionStrings, Authorization (fresh secret, issuer and audience), AzureAd, Authentication, DfESignIn (always, copied; Web derives token refresh from it), the scheme's provider, and TokenRefresh when the current tenant has it. Where `TestAuthenticationEnvironmentGate.IsAllowed` (Development, Local, Test; `NewTenantModel` passes it in) the scheme defaults to **TestAuthentication**, as the old clone did: Test Authentication rows on Api and Web with `Enabled: true` and a generated signing key, issuer and audience, plus Email and EmailTemplates with an empty `TestAuthPasswordEmail` slot added when the current tenant has none. Elsewhere (Production) Test Authentication is left out and the current tenant's real scheme is kept (`ChooseScheme`; a Test-auth source falls back to DfESignIn). A required Service name field is prefilled from the current tenant's `Layout:ServiceName` (Web row before Shared, else the tenant name); on create `WithServiceName` writes it into the Layout row Web reads (the copied Layout row's other keys are kept), adding a Web Layout row if none is left. The API requires `Layout:ServiceName`. Missing rows become empty placeholders. After those, `CopiedCategories` (FeatureManagement, FileStorage, NotificationService, NotificationBanner, MassTransit, FrontendSettings, FormEngine, ExternalApplicationsApiClient, EntraSso, DfESignIn, Email, CacheSettings, ApplicationTerminology, ApplicationTemplates, ApplicationReference) are copied as-is when the current tenant has them, flagged `IsOptional`, and shown under "Copied from the current tenant". Copied template mappings are usually rejected by the API's ownership check, and the page hint says so. The API also rejects any template mapping when the new tenant uses a different EA database from the current tenant. Each row is an editable JSON textarea; blank means "leave out", and `__REDACTED__` keeps the current tenant's value (the API restores it). The API's `NewTenantSettingsRequirements` is the authority and rejects anything else, so keep `BuildDraft` in step with it. API validation messages are shown as-is via `AdminApiErrorMapper`. Deploy Web and API together: the `payloadJson` shape changed on the same `POST .../clone` endpoint.

## 7. Tests

Application Admin tests, Web.UnitTests PageModels, Playwright admin journeys. Ledger: `LedgerAdminServiceTests`, `LedgerModelTests`, `JavaScript/ledger.test.js`.

## 8. Limits

Studio is a visual editor over the same JSON as the designer manual — keep the model canonical; don’t invent a second schema.
