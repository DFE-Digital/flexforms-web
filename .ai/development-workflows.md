# Development workflows (Web)

## Local

.NET 10 SDK, running API (or deployed API + secrets), Redis for session. Launch profiles with `*.localhost` hostnames mapped in TenantConfig.

`PlatformBootstrap:Enabled=true`. User secrets flattened from `Platform` or legacy `Transfers` section in Development.

To build against an unreleased `GovUK.Dfe.FlexForms.Api.Client`, create `src/GovUK.Dfe.FlexForms.Application/GovUK.Dfe.FlexForms.Application.csproj.user` (gitignored by `*.user`; MSBuild imports it automatically). In it, `<PackageReference Remove="GovUK.Dfe.FlexForms.Api.Client" />` and add a `ProjectReference` to `$(LocalFlexFormsApiSrc)GovUK.Dfe.FlexForms.Api.Client\GovUK.Dfe.FlexForms.Api.Client.csproj` (`LocalFlexFormsApiSrc` comes from `Directory.Build.props`). The Application project is the one that references the package, so a swap only in the Web project leaves both copies in the graph. If the sibling client needs an unpublished CoreLibs package, every project in the graph needs a source for it (a `NuGet.Config` above both repos works); per-project restore properties are not enough. Delete the `.user` file before relying on CI parity.

`Telemetry:ReportingUserIdKey` is optional locally; without it Web prints a `[Configuration]` line and sends no pseudonymous user ids. Deployed environments set `Telemetry__ReportingUserIdKey` from Key Vault (see `docs/application-insights-reporting.md`).

## Tests

The Web project's `BuildDockerImage` target runs `docker compose` after build when `LocalDevelopment` is `true`. If Docker isn't set up (or on CI-like runs), build and test with `-p:SkipDockerCompose=true`, for example `dotnet test src/Tests/GovUK.Dfe.FlexForms.Web.UnitTests -p:SkipDockerCompose=true` (**Verified**).

`dotnet test GovUK.Dfe.FlexForms.Web.sln` — Domain, Application, Infrastructure.UnitTests, Web.UnitTests (includes architecture guards).

### Script tests (Node and jsdom)

`src/Tests/GovUK.Dfe.FlexForms.Web.UnitTests/JavaScript` holds Node tests for the Web's own scripts (**Verified**). `WebScriptTests` runs each `*.test.js` there with `node --test` as part of `dotnet test`: one case per file. They need Node 20.19+, 22.13+ or 24 (CI's runner has it; locally, without Node the cases pass with a note, but in CI, where `CI` is set, a missing Node fails them). Their only dependency is jsdom, pinned in that folder's `package.json` and `package-lock.json`: `WebScriptTests` runs `npm ci` there the first time and whenever the lockfile is newer than the install, so `node_modules` (gitignored, and excluded from the project's items) never needs installing by hand. To run one file directly: `npm ci` then `node --test template-studio.test.js` in that folder.

- `support/page.js` loads a page into jsdom and runs scripts from `wwwroot/js` in it, with a `fetch` stub that records requests and any script error collected. The scripts are loaded unchanged; none of them has a Node export.
- `support/studio-page.js` is Template Studio: a copy of the editor markup from `Pages/Admin/TemplateStudio.cshtml` (a test fails if an id it uses leaves the page), the real `template-document.js` and `template-studio.js`, and a stand-in for GOV.UK Tabs (a tab click shows its panel unless the script's capture-phase guard stops it). `openTab` waits for the panel to be drawn, because the script redraws a panel from a `MutationObserver`. History is committed 500 ms after an edit, so wait for Undo to be enabled, as a browser test would; Ctrl+Z commits first.
- `fixtures/` holds JSON shared with C# tests in the same project. `rule-builder-show-trust-name.json` is what the rule builder saves: `template-studio.test.js` checks the editor writes exactly that, and `TemplateStudioPreviewModelTests` runs the preview on it, so a change to either side shows up as a failing test.
- `conditionalLogic.test.js` and `notifications.test.js` use the field and layout markup the Web renders. jsdom arrays come from the page's realm, so copy them (`[...value]`) before `assert.deepEqual`.
- These replace the Playwright Template Studio tests that only checked the editor; Playwright keeps the ones that save through the API or open the preview.

### Web integration tests (in-process host)

Console logs (**Verified**, `Telemetry/PiiMaskingTextFormatter.Create`): plain text in Development, one JSON object per line everywhere else (including the integration test host). Set `Logging__Console__Format=text` (or `json`) to override.

`src/Tests/GovUK.Dfe.FlexForms.Web.IntegrationTests` boots the real Web host with `WebApplicationFactory<Program>` (**Verified**). It runs in the normal `dotnet test` step; it needs no Docker, Redis, Service Bus or network.

- `Hosting/FlexFormsWebHost` is the class fixture. It sets the environment to `IntegrationTest` (`Configuration/IntegrationTestEnvironment`) and points `PlatformBootstrap:ApiBaseUrl` at `StubFlexFormsApi`, a WireMock server.
- In `IntegrationTest`, Program skips `appsettings.bootstrap.json` (it points at a deployed platform API) and `AddPlatformTenantConfiguration` registers `IntegrationTestPlatformAccessTokenProvider` instead of the Entra one. The stub provider throws if built in any other environment. Both are pinned by `Web.UnitTests` (`IntegrationTestEnvironmentTests`, `PlatformBootstrapExtensionsTests`), including Production and Staging.
- Host settings come back from the stub's `v1/host-config` (`IntegrationTestTenant.HostConfiguration`), tenant settings from `v1/tenant-config` (one tenant, `alpha.integration.test`, one live template). Use `CreateTenantClient()` so requests carry that hostname.
- `IntegrationTestServices` swaps the outside services: an in-memory `IAdvancedRedisCacheService` under the CoreLibs session, distributed-cache and token-cache adapters; in-memory `ISharedCacheStore` and `IInfectedFileStore`; the two Redis backplane hosted services removed; `IConnectionMultiplexer` throws; MassTransit test harness (loopback) instead of Service Bus; a fixed `ITokenAcquisitionService` token; Azure data-protection keys off (`DataProtection:UseAzure=false` from host config).
- Sign-in: `SignInAsync(TestUser)` posts to `/integration-test/sign-in`, a test-only endpoint that signs in with the app's own cookie scheme, with the claims, tenant stamp and id token DfE Sign-in would give. It does not use Test Authentication (its gate does not allow `IntegrationTest`) or `InternalServiceAuth`. After that, every request goes through the real cookie, session, token exchange and permissions middleware.
- `TestUser` stubs the token exchange (matched on the user's id token) and the user's own calls (matched on their API token): `v1/me/permissions`, `v1/me/applications`. `TestUser.Applicant` has the User role, `TestUser.Admin` the Admin role.
- `StubFlexFormsApi.UnmatchedRequests` lists calls no stub matched; tests assert it is empty after a page renders, so a page that starts calling a new endpoint fails loudly. The server logs (Serilog console) show the unmatched URL.
- `HtmlPage` parses a served page (AngleSharp) and posts its forms as a browser would, antiforgery token included. Pick the form with `FormWith(fieldName)` or `FormWithButton(text)`: the cookie banner's forms come first on every page. Pass `button:` when the button carries its own handler (`asp-page-handler` on a button becomes `formaction`).
- Tenant settings (banner, dashboard, check your answers, submitted page, feature flags, `InternalServiceAuth`) reach the Web as tenant configuration. `UseTenantSettingsAsync(settings)` serves them and drops the host's cached copy, as a save does; call it with none in `DisposeAsync` to go back to the defaults. `IntegrationTestTenant.StubTenantConfiguration` changes what the stub serves without dropping the cache, for a test that checks the page under test drops it.
- The host caches tenant configuration and each form's status labels. A test that changes what the stub serves must invalidate, or be testing that the page does.
- `StubFlexFormsApi.Received(method, path)` returns the requests the host sent, to check what a save posted. `Respond(..., id:)` gives a stub an id so a later call replaces it, and `Remove(id)` takes it away. Stubs answer per host, and each test class has its own host.
- Stub the status codes and bodies the generated API client expects, or it throws: `201` for a create (custom status), `200` with a body for set-live and delete. Any other status, or an empty body, throws in the client and the page shows an error.
- `TestApplications.StubOpened` serves `v1/applications/reference/{reference}` with a template schema and lead applicant (task list, preview, submitted page); `StubRefused` gives the API's 403. `TestUser.NewApplicant`, `NewAdmin` and `NewTemplateManager` make users with their own dashboards. A host stubs each email's calls once, so give each new user its own email.
- Form engine journeys: `FormJourney` opens a task or one of its pages and answers it as a person would. `ChooseAndContinueAsync(labels)` ticks radios or checkboxes by their labels and `FillAndContinueAsync(fieldId, text)` types into a field (and fails if the page does not show it); both press Save and continue and follow the redirect. `AllFeaturesTemplate.StubApplication` serves an application on the all-features fixture (below) to one user. `ConditionalNavigationJourneyTests` covers where Save and continue goes; Playwright keeps one of those journeys (`ReturnToSummaryQuestionListsFollowUpAsync`) as the browser check.
- Answers live in the API, not the session: every form page load copies the application's `LatestResponse` into the session, and clears the session's answers when there is none (`ApplicationStateService.EnsureApplicationIdAsync`, **Verified**). So `AllFeaturesTemplate` answers `v1/applications/reference/{reference}` with the last body the host posted to `v1/applications/{id}/responses`. With a stub that always returns the same application, every answer is lost by the next request, yet journeys still reach the right pages, because each Save and continue picks the next page from the answer it posts; only pages that read earlier answers (follow-up fields, the summary) show it.
- Page tests live in `Pages/`, `Pages/Admin/` and `Pages/FormEngine/`, denial tests in `Security/`. They replace the Playwright journeys that only checked a page against the API's answer; Playwright keeps the journeys that need a browser (JavaScript, such as `data-confirm` dialogs) or the deployed API.

Playwright: NUnit project, journeys against the template set by `TEMPLATE_ID` (`Tests/` and `Tests/Admin/`). Every test runs in CI; there is no `SERVICE` filter.

`src/Tests/GovUK.Dfe.FlexForms.Application.Tests/Fixtures/all-features-template.json` is a checked-in copy of the `TEMPLATE_ID` template ("Playwright all features": every field type, conditional navigation, collections and derived declarations), so in-process journey tests (`Web.IntegrationTests`, `Pages/FormEngine/`) can use the same form without calling an environment. The Playwright and Web integration test projects link the same file rather than keeping copies. Playwright's `AllFeaturesTemplateFixtureTests` compares it with the live template (`JsonNode.DeepEquals`: formatting and property order don't matter, array order and explicit nulls do). When they differ, the test saves the live template as `all-features-template.json` in its artefacts folder (`playwright-results` in CI) and reports the first differing path. To refresh: replace the fixture with that file unchanged, check it holds nothing that should not be public (the repository and its workflow artefacts are public), and run the in-process journey tests. Development and Test each run this check against their own `PL_TEMPLATE_ID`, so both must hold the same template.

Playwright sets `window.Cypress = true` (the name is left over from the removed Cypress suite; `notifications.js` checks it) with `Context.AddInitScriptAsync` (`PlaywrightTestBase`), so every tab in the test gets it, including the Template Studio preview tab. A page-level init script does not reach tabs the page opens. Without the flag, a tab runs the SignalR and unread-count fetches, which can overwrite session state (see `.ai/known-pitfalls.md` #21).

Playwright parallel runs (**Verified** in test code; timings **Unverified** until a pipeline run):

- Fixtures run in parallel (`[assembly: Parallelizable(ParallelScope.Fixtures)]`, 4 workers; CI passes the same `NUnit.NumberOfTestWorkers`). Tests inside a fixture still run in order.
- `[NonParallelizable]` is for fixtures that change tenant-wide state: organisation settings, status labels, live templates, users and roles. They run on their own, after or before the parallel ones.
- Application creates go through `ApplicationCreationGate`. The API's reference generator (newest today + 1, unique index) is not safe for concurrent creates; two at once fail with a duplicate reference. This is the most likely cause of the "DB race condition" that got the first attempt at parallel runs reverted in #64 (**Unverified**).
- The API rate-limits most commands and returns 429 (limits are the `[RateLimit]` attributes on the API commands). Tests don't retry on 429, so hitting a limit shows up as a failure. UI journeys that save a lot run as an admin account unless the role is what's being tested.
- Don't share a browser context or session cookie between tests: overlapping requests on one session overwrite each other's session data (`.ai/known-pitfalls.md` #21).
- Put shared settings back (status labels, tenant settings) through the admin pages, not the API. Only a save through Web clears the two-level cache (Redis copy plus every replica's memory copy); a change made straight through the API stays hidden behind the cached value until it expires, and other fixtures see the test's values.
- `PW_ARTIFACTS` (`always` | `on-retry` | `off`) controls video recording. CI uses `on-retry`. Locally a Playwright trace is recorded with the video; in CI it never is (**Verified** in `PlaywrightTestBase.ContextOptions`), because a trace keeps every request header and a DOM snapshot of every page.
- Workflow artifacts in this repository are public. `playwright.yml` uploads the TRX file as the report artifact and, on failure, `test-results/` (videos and screenshots); retention is 5 days.

When adding PageModels, add Application use-case tests — not only PageModel tests.

Coverage: Sonar's `sonar.coverage.exclusions` (in `dotnet-ci.yml`) includes `**/*.cshtml.cs`, so no PageModel counts towards Sonar coverage, with or without `[ExcludeFromCodeCoverage]`; the attribute only changes the coverlet report. Take the attribute off a class in the commit that brings it to 80% line coverage, and don't add it to a class that is tested. Controllers are excluded one by one there (`NotificationsController` is not), so a new controller counts unless it is added to the list; take one off the list in the commit that brings it to 80%. `wwwroot/**` is excluded too, so the script tests don't count towards Sonar coverage. `.github/**` is excluded because the scripts there are CI tooling with no unit tests.

## Template JSON

Authoring manuals in `docs/`. Template Studio is gated by FeatureManagement Target Web.

Large JSON posts historically hit ASP.NET form value limits (400). If that returns, raise form/Kestrel limits rather than truncating templates.

## Release

Trunk-based: [`docs/release-process.md`](../docs/release-process.md). `deploy.yml` promotes tagged images to production (no rebuild).

Optional production gate (**Verified** in `.github/workflows/deploy.yml`): workflow_dispatch input `required_api_release` (a flexforms-api production tag such as `v2.3.0`). After the production environment approval, the Release job polls `DFE-Digital/flexforms-api` (same org, sibling of this repo) until GitHub **Latest** is that tag or newer, then deploys Web. Blank input skips the wait (hotfixes, rollbacks, UI-only). The wait is ignored outside production. It times out after ~40 minutes.

Release notes to Teams (**Verified** in `.github/workflows/release.yml` and `.github/scripts/Send-ReleaseNotification.ps1`): after `release.yml` creates a GitHub release, or re-marks an existing production release as **Latest**, it posts the release notes as an Adaptive Card to the `TEAMS_RELEASE_WEBHOOK_URL` repository secret, which `deploy.yml` passes to the reusable workflow. An environment secret won't work, because the release job has no `environment`. Events: `cut` (rc.1), `update` (rc.N), `production` and `redeploy`. Nothing is posted when the rc already exists for the commit, or when the secret is unset. The step has `continue-on-error` and `timeout-minutes: 2`, so Teams can neither fail nor hold the deploy run; a held run would keep `deploy.yml`'s concurrency group and queue the next push to the release branch. Notes are capped at 25 items and 20 KB of serialized UTF-8 JSON, because Teams rejects messages over about 28 KB.
