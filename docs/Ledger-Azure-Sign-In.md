# Ledger: Sign in to Azure

The Ledger (`/ledger`, SuperAdmins only) can read Application Insights and Azure Monitor with each SuperAdmin's **own** Azure account instead of the FlexForms API's managed identity. A **Sign in to Azure** button in the page header opens a Microsoft sign-in popup. After that, these parts of the **Platform health** tab are read from the browser as that person:

- Exceptions
- Each service's last hour (Services)
- Messages published and delivered per hour (Service Bus)
- Errors by tenant
- Token exchanges (Sign-in health)
- Scan results and infected uploads (File scanning)

Everything else still comes from the API: databases, migrations, outbox, Redis, health checks, Service Bus queue depths and dead letters, reporting freshness, expiry dates and Test Auth locks.

Azure decides what each person sees. If their account cannot read a resource, that section says so and keeps the API's data for the rest.

The access token stays in that browser tab (`sessionStorage`). It is never sent to FlexForms Web or the API. Closing the tab, or clicking **Sign out of Azure**, forgets it.

Until the app registration below exists and Web is configured, the button is not shown and the Ledger works as before.

## Request for the Entra administrators

Please create one app registration per environment in the directory our SuperAdmins' Azure accounts belong to.

| Setting | Value |
|---|---|
| Name | `FlexForms Ledger Azure sign-in (<environment>)` |
| Supported account types | Accounts in this organisational directory only (single tenant) |
| Platform | **Single-page application** |
| Redirect URI | `https://<ledger host>/ledger-signin.html`, one for every host the Ledger is opened on in that environment (a dedicated hostname such as `dashboard.<env>-flexforms…` keeps this to one) |
| Front-channel logout URL | None |
| Implicit grant (access tokens, ID tokens) | Off. The page uses the authorisation code flow with PKCE |
| Client secrets and certificates | None. This is a public client; nothing secret is stored anywhere |
| API permissions (delegated) | **Log Analytics API** → `Data.Read`; **Azure Service Management** → `user_impersonation` |
| Admin consent | Please grant it for the directory, so SuperAdmins are not asked to consent individually |
| Assignment required (Enterprise application → Properties) | Recommended: **Yes**, with the SuperAdmins' group assigned, so only they can sign in to it |

Conditional Access policies (MFA, compliant device) apply as usual.

The permissions only let the page act **as the signed-in user**. They give nobody more access than their own Azure role assignments already allow (Reader or Monitoring Reader on the Application Insights components and the Service Bus namespace).

Please send back the **Application (client) ID** and the **Directory (tenant) ID**. Neither is a secret.

## Configuring FlexForms Web

Add these settings to the Web app (Terraform environment variables, for example):

```
Ledger__AzureSignIn__ClientId = "<Application (client) ID>"
Ledger__AzureSignIn__TenantId = "<Directory (tenant) ID>"
```

Both must be GUIDs; otherwise the button stays hidden. Which resources the page reads comes from the API's existing `Ledger:Monitoring` settings (`ApplicationInsights`, `ServiceBus:ResourceId`, each service's `RoleName`), so nothing else needs to be repeated in Web.

## What each SuperAdmin needs

- An Azure account in that directory, assigned to the app registration if assignment is required.
- **Reader** or **Monitoring Reader** on each Application Insights component listed in the API's `Ledger:Monitoring:ApplicationInsights`, and on the Service Bus namespace for the hourly message counts.

## Troubleshooting

| What you see | Meaning |
|---|---|
| No **Sign in to Azure** button | `Ledger:AzureSignIn` is not set (or not GUIDs) in this environment |
| Popup shows `AADSTS50011` (redirect URI mismatch) | The host you are on is not one of the registration's redirect URIs |
| Popup shows a consent or `AADSTS65001` error | Admin consent has not been granted for the two permissions |
| "refused your Azure account (HTTP 403)" in a section | Your account has no Reader or Monitoring Reader on that resource |
| "Your Azure sign-in has expired" | The sign-in in this tab has run out (about a day). Click **Sign in to Azure again** |
| A section still shows "No permission · … the API's identity" | You are not signed in to Azure, so that section is still read by the API |
