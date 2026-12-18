# Dependencies (Web)

- **flexforms-api** — TenantConfig, all writes, Api.Client NuGet (`0.0.65` in Application csproj; 0.0.64 added the SuperAdmin Ledger client `IPlatformLedgerClient`, 0.0.65 its maintenance and monitoring-targets endpoints; versions drift — check the file). From 0.0.58 the client is net10.0 only and brings CoreLibs Contracts 2.x. Application also pins Contracts **2.0.6** (`InviteScopedApplicationKeys` from 2.0.4; lockout fields on `VerifyTestAuthPasswordResponse` and the sign-in lock DTOs from 2.0.6).
- **DfE.CoreLibs** (net10.0 NuGet, aligned with API) — Contracts **2.0.10** (Ledger DTOs; 2.0.10 adds the maintenance views and `LedgerMonitoringTargetsDto`, and must be published, with Api.Client 0.0.65, before these pins restore in CI), Security **2.0.2**, Caching/Http/Testing **2.0.0**, Messaging.Contracts / MassTransit **1.0.0**. Every other CoreLibs pin here is on nuget.org. Direct `Microsoft.Extensions.*` / `TestHost` pins are **10.0.15** so they do not downgrade CoreLibs.
- **rsd-file-scanner-function / rsd-clamav-api** — indirect via bus.
- **flexforms-prism** — no package reference; reporting UI talks to API.

Local `Directory.Build.props` may point `LocalFlexFormsApiSrc` at sibling API. User targets file is gitignored.

Terraform: `terraform-azurerm-container-apps-hosting` (module version may differ from API). CI (`.github/workflows/`): `dotnet-ci.yml`, `deploy.yml` (calls `release.yml` and `playwright.yml`), `cut-release.yml`, `backport.yml`, `gitversion.yml`, terraform workflow. `release.yml` also posts release notes to Teams through `.github/scripts/Send-ReleaseNotification.ps1` (see `development-workflows.md`).

Release Flow matches API (`docs/release-process.md`): main→dev, release branch→test, tagged image→prod. Deploy jobs run in the target GitHub environment (`development`, `test` or `production`); jobs without one, such as the release job, only see repository secrets. Coupled go-lives can set `required_api_release` on the Web production deploy so Release waits until that API tag is Latest.

Vendored front-end libraries live under `wwwroot/lib/<name>/<version>/` (no npm build step): `microsoft-signalr`, `accessible-autocomplete`, and `msal-browser/5.32.0` (`msal-browser.min.js` and `msal-redirect-bridge.min.js` from `@azure/msal-browser` 5.32.0, MIT, copied unchanged with its LICENSE; npm integrity `sha512-y1d1a7pm…efkhw==`). MSAL is loaded only on `/ledger` when `Ledger:AzureSignIn` is set. To upgrade, copy both files from the new package's `lib/` and `lib/redirect-bridge/` into a new version folder and change the two script paths (`Pages/Admin/Ledger.cshtml`, `wwwroot/ledger-signin.html`).

Playwright is in the solution. There is no Cypress suite; it was removed.
