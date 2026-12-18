using GovUK.Dfe.CoreLibs.Caching.Services;
using GovUK.Dfe.CoreLibs.Security;
using GovUK.Dfe.CoreLibs.Security.Authorization;
using GovUK.Dfe.CoreLibs.Security.Configurations;
using GovUK.Dfe.CoreLibs.Security.Interfaces;
using GovUK.Dfe.CoreLibs.Security.OpenIdConnect;
using GovUK.Dfe.FlexForms.Application.Options;
using GovUK.Dfe.FlexForms.Web.Authentication;
using GovUK.Dfe.FlexForms.Web.Extensions;
using GovUK.Dfe.FlexForms.Web.Features;
using GovUK.Dfe.FlexForms.Web.Filters;
using GovUK.Dfe.FlexForms.Web.Middleware;
using GovUK.Dfe.FlexForms.Web.Tenancy;
using System.Security.Claims;
using GovUK.Dfe.FlexForms.Web.Security;
using GovUK.Dfe.FlexForms.Web.Services;
using GovUK.Dfe.FlexForms.Web.Services.Tenant;
using GovUk.Frontend.AspNetCore;
using GovUK.Dfe.FlexForms.Api.Client.Extensions;
using GovUK.Dfe.FlexForms.Api.Client.Security;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.AspNetCore.Session;
using Microsoft.FeatureManagement;
using Microsoft.Extensions.DependencyInjection.Extensions;
using System.Diagnostics.CodeAnalysis;
using GovUK.Dfe.CoreLibs.Security.EntraSso;
using GovUK.Dfe.CoreLibs.Security.TokenRefresh.Extensions;
using System.IO.Compression;
using GovUK.Dfe.FlexForms.Infrastructure.Consumers;
using GovUK.Dfe.FlexForms.Web.Messaging;
using GovUK.Dfe.CoreLibs.Messaging.Contracts.Messages.Events;
using GovUK.Dfe.CoreLibs.Messaging.MassTransit.Extensions;
using Microsoft.AspNetCore.Authentication;
using MassTransit;
using GovUK.Dfe.CoreLibs.Messaging.Contracts.Exceptions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.ApplicationInsights.AspNetCore;
using Microsoft.ApplicationInsights.Channel;
using GovUK.Dfe.FlexForms.Web.Telemetry;
using GovUK.Dfe.FlexForms.Web.Configuration;
using GovUK.Dfe.CoreLibs.Http.Extensions;
using NetEscapades.AspNetCore.SecurityHeaders;
using Serilog;
using Serilog.Events;
using TelemetryConfiguration = Microsoft.ApplicationInsights.Extensibility.TelemetryConfiguration;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((context, _, loggerConfiguration) =>
{
    loggerConfiguration
        .MinimumLevel.Information()
        .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
        .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
        .Enrich.FromLogContext()
        // HttpContextAccessor keeps the current context in a static AsyncLocal, so a new instance works
        // here, before AddHttpContextAccessor has run.
        .Enrich.With(new ErrorReferenceLogEnricher(new HttpContextAccessor()))
        .WriteTo.Console(PiiMaskingTextFormatter.Create(context.Configuration, context.HostingEnvironment));
});

// The bootstrap file points at a deployed platform API. The integration test host supplies its own
// stub address instead, so it can never call a real environment.
if (!IntegrationTestEnvironment.IsActive(builder.Environment))
{
    builder.Configuration.AddJsonFile("appsettings.bootstrap.json", optional: true, reloadOnChange: true);
}

var platformBootstrap = builder.Configuration
    .GetSection(PlatformBootstrapOptions.SectionName)
    .Get<PlatformBootstrapOptions>();
var platformBootstrapEnabled = platformBootstrap?.Enabled ?? false;

// Path 3: tenant settings come from TenantConfig (API) via platform bootstrap.
// Legacy configurations/{APPLICATION_NAME}/ folders are not loaded at runtime.
if (!platformBootstrapEnabled)
{
    throw new InvalidOperationException(
        "PlatformBootstrap:Enabled must be true. Import tenant settings into TenantConfig and enable platform bootstrap.");
}

Console.WriteLine("[Configuration] Platform bootstrap enabled - tenant settings load from TenantConfig API.");

// Flatten local host infrastructure secrets in Development/Local (Service Bus, Redis, etc.).
// Prefer LOCAL_HOST_SECRETS_SECTION, then Platform, then Transfers (legacy user-secrets section name).
if (builder.Environment.IsDevelopment() || builder.Environment.IsEnvironment("Local"))
{
    builder.Configuration.AddUserSecrets(typeof(Program).Assembly, optional: true);
    ApplyHostInfrastructureUserSecrets(builder.Configuration);
}

static void ApplyHostInfrastructureUserSecrets(ConfigurationManager config)
{
    var sectionCandidates = new[]
    {
        Environment.GetEnvironmentVariable("LOCAL_HOST_SECRETS_SECTION"),
        "Platform",
        "Transfers"
    }.Where(static s => !string.IsNullOrWhiteSpace(s))
     .Distinct(StringComparer.OrdinalIgnoreCase);

    foreach (var sectionName in sectionCandidates)
    {
        if (TryFlattenUserSecretsSection(config, sectionName!))
        {
            return;
        }
    }

    Console.WriteLine("[Configuration] No Platform/host user-secrets section found for local infrastructure.");
}

static bool TryFlattenUserSecretsSection(ConfigurationManager config, string sectionName)
{
    var appSecretsSection = config.GetSection(sectionName);
    if (!appSecretsSection.Exists() || !appSecretsSection.GetChildren().Any())
    {
        return false;
    }

    foreach (var secret in appSecretsSection.GetChildren())
    {
        config[secret.Key] = secret.Value;

        foreach (var child in secret.GetChildren())
        {
            BindNestedConfiguration(config, secret.Key, child);
        }
    }

    Console.WriteLine($"[Configuration] Host infrastructure user secrets loaded from section: {sectionName}");
    return true;
}

// Helper method to bind nested configuration sections
static void BindNestedConfiguration(ConfigurationManager config, string parentKey, IConfigurationSection section)
{
    var fullKey = $"{parentKey}:{section.Key}";
    if (section.Value != null)
    {
        config[fullKey] = section.Value;
    }
    foreach (var child in section.GetChildren())
    {
        BindNestedConfiguration(config, fullKey, child);
    }
}

// Environment variables always override JSON configuration
builder.Configuration.AddEnvironmentVariables();

ConfigurationManager configuration = builder.Configuration;

builder.Services.AddPlatformTenantConfiguration(configuration, builder.Environment);
await builder.BootstrapPlatformHostConfigurationAsync();

// Reverse proxies (Azure Container Apps, Front Door) forward original scheme/host; without this,
// Request.Scheme/Host reflect the internal hop and OIDC redirect URIs do not match DfE Sign-In registration.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor
        | ForwardedHeaders.XForwardedProto
        | ForwardedHeaders.XForwardedHost;

    var proxies = configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? [];
    var networks = configuration.GetSection("ForwardedHeaders:KnownNetworks").Get<string[]>() ?? [];
    if (proxies.Length == 0 && networks.Length == 0)
    {
        // Ingress (App Gateway / Container Apps) must be the only path to this container.
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
        return;
    }

    foreach (var proxy in proxies)
    {
        if (System.Net.IPAddress.TryParse(proxy, out var ip))
            options.KnownProxies.Add(ip);
    }

    foreach (var network in networks)
    {
        if (System.Net.IPNetwork.TryParse(network, out var ipNetwork))
            options.KnownIPNetworks.Add(ipNetwork);
    }
});

// Same Data Protection rules as the API: Local key ring unless UseAzure (Azure Blob + Key Vault / SAS).
builder.Services.AddSharedDataProtection(configuration, builder.Environment);

builder.Services.AddSingleton<ITelemetryChannel, TenantAwareTelemetryChannel>();
builder.Services.AddApplicationInsightsTelemetry(configuration);
builder.Services.AddScoped<IJavaScriptSnippet, TenantJavaScriptSnippet>();

// Registered after AddApplicationInsightsTelemetry so the SDK's session/user/synthetic initializers run first.
var reportingUserIdGenerator = new ReportingUserIdGenerator(configuration[ReportingUserIdGenerator.ConfigurationKey]);
if (!reportingUserIdGenerator.IsEnabled)
{
    Console.WriteLine(
        $"[Configuration] {ReportingUserIdGenerator.ConfigurationKey} is not set (or shorter than {ReportingUserIdGenerator.MinimumKeyLength} characters); authenticated user ids will not be sent to Application Insights.");
}
builder.Services.AddSingleton(reportingUserIdGenerator);
builder.Services.AddSingleton<Microsoft.ApplicationInsights.Extensibility.ITelemetryInitializer, ReportingTelemetryInitializer>();

builder.Logging.AddFilter<Microsoft.Extensions.Logging.ApplicationInsights.ApplicationInsightsLoggerProvider>(
    (_, _) => false);

// Filter out health check endpoints from Application Insights telemetry
builder.Services.AddApplicationInsightsTelemetryProcessor<HealthCheckTelemetryFilter>();
builder.Services.AddApplicationInsightsTelemetryProcessor<ClientAbortedRequestTelemetryProcessor>();
// Replaces SDK adaptive sampling so failures and anything with an ErrorId are never sampled out. Appended
// after the SDK's metrics and Live Metrics processors (not with AddApplicationInsightsTelemetryProcessor).
ErrorPreservingSamplingTelemetryProcessor.Register(builder.Services, configuration);
// Configure test authentication options
builder.Services.Configure<GovUK.Dfe.FlexForms.Web.Configuration.LedgerAzureSignInOptions>(
    builder.Configuration.GetSection(GovUK.Dfe.FlexForms.Web.Configuration.LedgerAzureSignInOptions.SectionName));
builder.Services.Configure<TestAuthenticationOptions>(
    configuration.GetSection(TestAuthenticationOptions.SectionName));

// Check if test authentication is enabled
var testAuthOptions = configuration.GetSection(TestAuthenticationOptions.SectionName).Get<TestAuthenticationOptions>();
var isTestAuthEnabled = testAuthOptions?.Enabled ?? false;

// Configure Entra SSO options
builder.Services.Configure<EntraSsoOptions>(
    configuration.GetSection(EntraSsoOptions.SectionName));
var entraSsoOptions = configuration.GetSection(EntraSsoOptions.SectionName).Get<EntraSsoOptions>();
var isEntraSsoEnabled = entraSsoOptions?.Enabled ?? false;

// Configure token settings for test authentication
// This is needed when test auth is enabled
if ((isTestAuthEnabled) && testAuthOptions != null)
{
    builder.Services.Configure<GovUK.Dfe.CoreLibs.Security.Configurations.TokenSettings>(options =>
    {
        options.SecretKey = testAuthOptions.JwtSigningKey;
        options.Issuer = testAuthOptions.JwtIssuer;
        options.Audience = testAuthOptions.JwtAudience;
        options.TokenLifetimeMinutes = 60; // 1 hour default
    });
}

builder.Services.AddUserTokenServiceFactory(
    builder.Configuration,
    new Dictionary<string, string>
    {
        { "InternalService", "InternalServiceAuth" },
    });

// Add services to the container.
builder.Services.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(options =>
{
    options.ValueLengthLimit = 4_194_304; // 4MB limit for form values
    options.ValueCountLimit = 1000;
});

builder.Services.AddHttpContextAccessor();
builder.Services.AddCorrelationId();
builder.Services.AddScoped<IFlexFormsRequestScope, FlexFormsRequestScope>();

builder.Services.AddScoped<ExternalApiPageExceptionFilter>();

builder.Services.Configure<Microsoft.AspNetCore.Mvc.MvcOptions>(options =>
{
    options.Filters.AddService<ExternalApiPageExceptionFilter>();
    options.Filters.Add<RequestTimingResultFilter>();
    // Carries the 6-digit error reference across redirects and hands it to the next rendered page.
    options.Filters.Add<ErrorReferenceTempDataFilter>();
});

// Folder and page access rules live in PageAccessConventions; ExpectedPageSecurity.json pins the result.
builder.Services.AddRazorPages(options => PageAccessConventions.Apply(options.Conventions, builder.Environment))
.AddSessionStateTempDataProvider();

// Add controllers for API endpoints
builder.Services.AddControllers(options =>
{
    options.Filters.Add<ExternalApiMvcExceptionFilter>();
    
    // Add confirmation interceptor filter globally
});

builder.Services.AddHttpContextAccessor();

builder.Services.AddKeyedScoped<ICustomRequestChecker, InternalAuthRequestChecker>("internal");
// Add confirmation interceptor filter globally for all MVC actions
builder.Services.Configure<Microsoft.AspNetCore.Mvc.MvcOptions>(options =>
{
    options.Filters.Add<GovUK.Dfe.FlexForms.Web.Filters.ConfirmationInterceptorFilter>();
});

// Add hybrid caching (Memory + Redis) with automatic session support
builder.Services.AddHybridCaching(builder.Configuration);
builder.Services.PostConfigure<GovUK.Dfe.CoreLibs.Caching.Settings.CacheSettings>(settings =>
{
    settings.Redis ??= new GovUK.Dfe.CoreLibs.Caching.Settings.RedisCacheSettings();
    settings.Redis.KeyPrefix = GovUK.Dfe.FlexForms.Domain.Caching.FlexFormsCacheKeys.RedisKeyPrefix;
});

// Configure session with timeout settings to prevent hanging/blocking
builder.Services.AddSession(options =>
{
    // Keep ASP.NET session alive longer than the inactivity logout threshold (30 min)
    // so LastActivity timestamps survive until the idle warning / force logout runs.
    options.IdleTimeout = TimeSpan.FromMinutes(45);
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.IsEssential = true;
    options.IOTimeout = TimeSpan.FromSeconds(5); // Prevent indefinite blocking on session I/O
});

// Session reads must fail on Redis errors: the default adapter reports them as a cache miss, which ASP.NET
// treats as an empty session and writes back over the user's real session at the end of the request.
builder.Services.Replace(ServiceDescriptor.Singleton<ISessionStore>(sp => new DistributedSessionStore(
    sp.GetRequiredService<SessionDistributedCacheAdapter>(),
    sp.GetRequiredService<ILoggerFactory>())));

builder.Services.Configure<CookiePolicyOptions>(options =>
{
    options.CheckConsentNeeded = context => true;
    // OIDC correlation/nonce cookies must stay SameSite=None for the IdP form_post callback,
    // so SameSite is set per cookie rather than raised globally here.
    options.MinimumSameSitePolicy = SameSiteMode.None;
    options.Secure = CookieSecurePolicy.Always;
    options.HttpOnly = Microsoft.AspNetCore.CookiePolicy.HttpOnlyPolicy.Always;
});

builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
    options.Providers.Add<GzipCompressionProvider>();
    options.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(
        new[] { "text/html", "text/css", "application/javascript", "text/javascript" });
});

builder.Services.Configure<GzipCompressionProviderOptions>(options =>
{
    options.Level = CompressionLevel.Fastest; // Use faster but less compression
});

builder.Services.Configure<TokenRefreshSettings>(configuration.GetSection("TokenRefresh"));

OpenIdConnectEvents CreateEntraSsoEvents() => new()
{
    OnMessageReceived = context =>
    {
        if (platformBootstrapEnabled)
        {
            TenantAwareEntraSsoConfigurator.ApplyTenantSettings(context.HttpContext, context.Options);
        }

        return Task.CompletedTask;
    },

    OnRedirectToIdentityProvider = async context =>
    {
        if (platformBootstrapEnabled)
        {
            // Must rewrite ProtocolMessage — Options.ClientId alone is too late for the authorize URL.
            await TenantAwareEntraSsoConfigurator.ApplyProtocolMessageAsync(context);
        }
    },

    OnRedirectToIdentityProviderForSignOut = async context =>
    {
        // Handler does not set RequestType; mark logout so tenant overlay keeps end_session.
        context.ProtocolMessage.RequestType = OpenIdConnectRequestType.Logout;

        if (platformBootstrapEnabled)
        {
            await TenantAwareEntraSsoConfigurator.ApplyProtocolMessageAsync(context);
        }

        DfESignInOidcPublicUrls.ApplyPostLogoutRedirectUri(context);
    },

    OnTokenValidated = context =>
    {
        StampTenantIdClaim(context);
        return Task.CompletedTask;
    },

    OnRemoteFailure = async context =>
    {
        var error = context.Failure?.Message ?? "Unknown error";

        if (IsRecoverableOidcRemoteFailure(error, context.Request.Path, "/signout-callback-entra"))
        {
            await CompleteLocalSignOutAsync(context.HttpContext);
            context.Response.Redirect(DfESignInOidcPublicUrls.BuildAbsoluteUrl(context.HttpContext, "/"));
            context.HandleResponse();
            return;
        }
    },

    OnAuthenticationFailed = context => RedirectOnOidcAuthenticationFailed(context),

    OnSignedOutCallbackRedirect = async context =>
    {
        await CompleteLocalSignOutAsync(context.HttpContext);
    }
};

// Register both schemes once, and use a dynamic scheme provider to pick per-request
var authenticationBuilder = builder.Services
    .AddAuthentication()
    .AddCookie()
    .AddCustomOpenIdConnect(configuration, sectionName: "DfESignIn", new OpenIdConnectEvents
    {
        OnMessageReceived = context =>
        {
            // Callback (/signin-oidc) must use the same tenant ClientId/audience as the challenge.
            if (platformBootstrapEnabled)
            {
                TenantAwareOpenIdConnectConfigurator.ApplyTenantSettings(context.HttpContext, context.Options);
            }

            return Task.CompletedTask;
        },

        OnRedirectToIdentityProvider = async context =>
        {
            if (platformBootstrapEnabled)
            {
                // Rewrite ProtocolMessage ClientId/RedirectUri — Options alone is too late and
                // leaves a previous tenant's client_id (e.g. RSDExternalApps) on first hop to LSRP.
                await TenantAwareOpenIdConnectConfigurator.ApplyProtocolMessageAsync(context);
            }
        },

        OnTokenValidated = context =>
        {
            StampTenantIdClaim(context);
            return Task.CompletedTask;
        },

        OnRemoteFailure = async context =>
        {
            var error = context.Failure?.Message ?? "Unknown error";

            if (IsRecoverableOidcRemoteFailure(error, context.Request.Path, "/signout-callback-oidc", "/signin-oidc"))
            {
                await CompleteLocalSignOutAsync(context.HttpContext);
                context.Response.Redirect(DfESignInOidcPublicUrls.BuildAbsoluteUrl(context.HttpContext, "/"));
                context.HandleResponse();
                return;
            }
        },

        OnAuthenticationFailed = context => RedirectOnOidcAuthenticationFailed(context),

        OnRedirectToIdentityProviderForSignOut = async context =>
        {
            context.ProtocolMessage.RequestType = OpenIdConnectRequestType.Logout;

            if (platformBootstrapEnabled)
            {
                await TenantAwareOpenIdConnectConfigurator.ApplyProtocolMessageAsync(context);
            }

            DfESignInOidcPublicUrls.ApplyPostLogoutRedirectUri(context);
        },

        OnSignedOutCallbackRedirect = async context =>
        {
            await CompleteLocalSignOutAsync(context.HttpContext);
        }
    })
    .AddScheme<TestAuthenticationSchemeOptions, TestAuthenticationHandler>(
        TestAuthenticationHandler.SchemeName,
        options => { })
    .AddScheme<InternalServiceAuthenticationSchemeOptions, InternalServiceAuthenticationHandler>(
        InternalServiceAuthenticationHandler.SchemeName,
        options => { });

// Platform bootstrap keeps host EntraSso.Enabled=false, but RGVisits enables Entra per tenant.
// Always register the Entra scheme under bootstrap so challenges can switch at runtime.
if (platformBootstrapEnabled)
{
    authenticationBuilder.AddPlatformBootstrapEntraSso(configuration, CreateEntraSsoEvents());
}
else
{
    authenticationBuilder.AddEntraSso(
        configuration,
        sectionName: EntraSsoDefaults.ConfigurationSection,
        CreateEntraSsoEvents());
}

// Use DynamicAuthenticationSchemeProvider to route per request
// Checks for Internal Service Auth (forwarder pattern)
// Then Test Auth, then OIDC
builder.Services.AddSingleton<IAuthenticationSchemeProvider, DynamicAuthenticationSchemeProvider>();

// OIDC SignOutScheme must be the app cookie — the handler does not clear the cookie itself
// on the sign-out callback. Also ensure SignedOutCallbackPath is never left null by config bind.
builder.Services.PostConfigure<Microsoft.AspNetCore.Authentication.OpenIdConnect.OpenIdConnectOptions>(
    OpenIdConnectDefaults.AuthenticationScheme,
    options =>
    {
        // Remote IdP forbid must forward to the cookie scheme — never back to OIDC.
        options.SignInScheme = CookieAuthenticationDefaults.AuthenticationScheme;
        options.SignOutScheme = CookieAuthenticationDefaults.AuthenticationScheme;
        if (!options.SignedOutCallbackPath.HasValue)
        {
            options.SignedOutCallbackPath = "/signout-callback-oidc";
        }

        // Under platform bootstrap the DfESignIn section contains placeholder values.
        // The OIDC handler calls ConfigurationManager.GetConfigurationAsync *before*
        // OnRedirectToIdentityProvider, which fails with IDX20803 against the placeholder.
        // Replace with a StaticConfigurationManager returning a stub; the tenant-aware
        // events (TenantAwareOpenIdConnectConfigurator) replace it per-request.
        if (platformBootstrapEnabled)
        {
            options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(
                new OpenIdConnectConfiguration());
        }
    });

builder.Services.PostConfigure<Microsoft.AspNetCore.Authentication.OpenIdConnect.OpenIdConnectOptions>(
    EntraSsoDefaults.AuthenticationScheme,
    options =>
    {
        options.SignInScheme = CookieAuthenticationDefaults.AuthenticationScheme;
        options.SignOutScheme = CookieAuthenticationDefaults.AuthenticationScheme;
        if (!options.SignedOutCallbackPath.HasValue)
        {
            options.SignedOutCallbackPath = "/signout-callback-entra";
        }
    });

builder.Services.PostConfigure<CookieAuthenticationOptions>(CookieAuthenticationDefaults.AuthenticationScheme, options =>
{
    options.AccessDeniedPath = "/Error/Forbidden";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Lax;
});

builder.Services.AddSingleton<IAuthorizationMiddlewareResultHandler, AdminAreaAuthorizationResultHandler>();

builder.Services
    .AddApplicationAuthorization(
        configuration,
        policyCustomizations: null,
        apiAuthenticationScheme: null,
        configureResourcePolicies: opts =>
        {
            opts.Actions.AddRange(["Read", "Write"]);
            opts.ClaimType = "permission";
        });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(AdminAccessHelper.CanAccessAdminAreaPolicy, policy =>
        policy.RequireAssertion(ctx => AdminAccessHelper.CanAccessAdminArea(ctx.User)));
    options.AddPolicy(AdminAccessHelper.CanManageTemplatesPolicy, policy =>
        policy.RequireAssertion(ctx => AdminAccessHelper.CanManageTemplates(ctx.User)));
    options.AddPolicy(AdminAccessHelper.CanManageUsersPolicy, policy =>
        policy.RequireAssertion(ctx => AdminAccessHelper.CanManageUsers(ctx.User)));
    options.AddPolicy(AdminAccessHelper.CanManageTenantSettingsPolicy, policy =>
        policy.RequireAssertion(ctx => AdminAccessHelper.CanManageTenantSettings(ctx.User)));
    options.AddPolicy(AdminAccessHelper.CanManagePlatformTenantsPolicy, policy =>
        policy.RequireAssertion(ctx => AdminAccessHelper.CanManagePlatformTenants(ctx.User)));
    options.AddPolicy(AdminAccessHelper.CanManageEventMappingsPolicy, policy =>
        policy.RequireAssertion(ctx => AdminAccessHelper.CanManageEventMappings(ctx.User)));
    options.AddPolicy(AdminAccessHelper.CanReadAnyApplicationPolicy, policy =>
        policy.RequireAssertion(ctx => AdminAccessHelper.CanReadAnyApplication(ctx.User)));
});

builder.Services.AddScoped<ICustomClaimProvider, PermissionsClaimProvider>();

builder.Services.AddTokenRefreshWithOidc(configuration, "DfESignIn", "TokenRefresh");

// Add HttpClient for API calls
builder.Services.AddHttpClient();
builder.Services.AddTransient<CorrelationIdForwardingHandler>();
builder.Services.AddTransient<RequestTimingHandler>();
builder.Services.AddTransient<UpstreamResponseDiagnosticsHandler>();
builder.Services.ConfigureHttpClientDefaults(http =>
{
    http.AddHttpMessageHandler<RequestTimingHandler>();
    http.AddHttpMessageHandler<CorrelationIdForwardingHandler>();
    // Logs status, headers and a non-JSON body snippet for every failed call (gateway/firewall pages).
    http.AddHttpMessageHandler<UpstreamResponseDiagnosticsHandler>();
});

builder.Services.AddTenantAwarePlatformServices(configuration);

builder.Services.AddExternalApplicationsApiClients(configuration);

// Register authentication strategies and composite selector (per-request)
builder.Services.AddScoped<OidcAuthenticationStrategy>();
builder.Services.AddScoped<TestAuthenticationStrategy>();
builder.Services.AddScoped<InternalAuthenticationStrategy>();
builder.Services.AddScoped<EntraSsoAuthenticationStrategy>();
builder.Services.AddScoped<PlatformHandoffAuthenticationStrategy>();
builder.Services.AddScoped<IPlatformHandoffSignIn, PlatformHandoffSignInService>();
builder.Services.AddScoped<IAuthenticationSchemeStrategy, CompositeAuthenticationSchemeStrategy>();

// Register activity-based token refresh services
builder.Services.AddScoped<IUserActivityTracker, UserActivityTracker>();

// Rebrand is always on in GovUk.Frontend.AspNetCore 4.x (Rebrand option removed)
builder.Services.AddGovUkFrontend(options =>
{
    options.GetCspNonceForRequest = context => context.GetNonce();
});
builder.Services.AddSingleton<IActionContextAccessor, ActionContextAccessor>();
builder.Services.AddScoped<IHtmlHelper, HtmlHelper>();
builder.Services.AddWebLayerServices();

// Persist cookie tickets server-side so AuthenticationProperties (tokens) don't bloat the browser cookie
builder.Services.AddSingleton<ITicketStore, DistributedCacheTicketStore>();
builder.Services.AddSingleton<IPostConfigureOptions<CookieAuthenticationOptions>, ConfigureCookieTicketStore>();

builder.Services.AddUserTokenService(configuration);

// Always register Test Auth services so tenants can enable TestAuthentication in
// Tenant Settings without restarting the platform. Access is gated per-request.
builder.Services.AddScoped<ITestAuthenticationService, TestAuthenticationService>();

// Configure Internal Service Auth settings
builder.Services.Configure<InternalServiceAuthOptions>(
    builder.Configuration.GetSection("InternalServiceAuth"));

// Internal service authentication is gated per environment (off by default in Production).
builder.Services.AddScoped<IInternalServiceAuthenticationService, InternalServiceAuthenticationService>();

builder.Services.AddServiceCaching(configuration);

// Application terminology configuration (customisable per service, e.g. "application" vs "reform plan")
builder.Services.Configure<ApplicationTerminologyOptions>(configuration.GetSection("ApplicationTerminology"));

// Site-wide notification banner (feature flag driven from appsettings)
builder.Services.Configure<NotificationBannerOptions>(configuration.GetSection("NotificationBanner"));

// Dashboard configuration (page size for application list pagination)
builder.Services.Configure<DashboardOptions>(configuration.GetSection("Dashboard"));
builder.Services.Configure<ApplicationPreviewOptions>(configuration.GetSection("ApplicationPreview"));
builder.Services.Configure<ContributorsOptions>(configuration.GetSection("Contributors"));
builder.Services.Configure<TaskListOptions>(configuration.GetSection("TaskList"));

builder.Services.AddTenantAwareOptionsAccessors(configuration);

// Feature flags come from the tenant's FeatureManagement setting, then appsettings. Registered before
// AddFeatureManagement so it replaces the default appsettings-only provider.
builder.Services.AddSingleton<IFeatureDefinitionProvider, TenantFeatureDefinitionProvider>();
builder.Services.AddFeatureManagement();

builder.Services.AddDfEMassTransit(
    configuration,
    configureConsumers: x =>
    {
        x.AddConsumer<ScanResultConsumer>();
    },
    configureBus: (context, cfg) =>
    {
        // Wire all CoreLibs Messaging.Contracts events to TopicNames (assembly-scanned).
        GovUK.Dfe.FlexForms.Infrastructure.Messaging.MessagingEventBusConfigurator
            .ConfigureDiscoveredMessageTopics(cfg);

        cfg.UseJsonSerializer();
    },
    configureAzureServiceBus: (context, cfg) =>
    {
        cfg.UseJsonSerializer();

        // Path 3: one shared subscription for the platform Web artefact (all tenants).
        // Prefix is environment-configurable; suffix identifies the topic purpose.
        var subscriptionPrefix = configuration["MassTransit:SubscriptionPrefix"] ?? "extweb";
        cfg.SubscriptionEndpoint<ScanResultEvent>($"{subscriptionPrefix}-scan-result", e =>
        {
            e.UseMessageRetry(r =>
            {
                // For MessageNotForThisInstanceException (instance filtering in Local env)
                // Retry immediately and frequently so other consumers pick it up fast
                r.Handle<MessageNotForThisInstanceException>();
                r.Immediate(10); // Try 10 times (supports up to 10 concurrent local developers)

                // For all OTHER exceptions (real errors)
                // Retry with delay for transient issues
                r.Ignore<MessageNotForThisInstanceException>(); // Don't apply interval retry to this
                r.Interval(3, TimeSpan.FromSeconds(5)); // 3 retries, 5 seconds apart for real errors
            });

            e.UseConsumeFilter(typeof(ScanResultTenantContextFilter<>), context);
            e.ConfigureConsumeTopology = false;
            e.ConfigureConsumer<ScanResultConsumer>(context);
        });
    });

// Add global exception handler to log crashes before app dies
AppDomain.CurrentDomain.UnhandledException += (sender, args) =>
{
    var exception = args.ExceptionObject as Exception;
    var loggerFactory = builder.Services.BuildServiceProvider().GetRequiredService<ILoggerFactory>();
    var logger = loggerFactory.CreateLogger("UnhandledException");
    logger.LogCritical(exception, 
        "UNHANDLED EXCEPTION - App is crashing! IsTerminating: {IsTerminating}, Exception Type: {ExceptionType}, Memory: {MemoryMB} MB",
        args.IsTerminating, 
        exception?.GetType().FullName ?? "Unknown",
        GC.GetTotalMemory(false) / 1024 / 1024);
};

var app = builder.Build();

var telemetryConfig = app.Services.GetService<TelemetryConfiguration>();
if (telemetryConfig is not null)
{
    Log.Logger = new LoggerConfiguration()
        .MinimumLevel.Information()
        .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
        .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
        .Enrich.FromLogContext()
        .Enrich.With(new ErrorReferenceLogEnricher(new HttpContextAccessor()))
        .WriteTo.Console(PiiMaskingTextFormatter.Create(app.Configuration, app.Environment))
        .WriteTo.ApplicationInsights(telemetryConfig, new ExceptionTrackingTelemetryConverter())
        .CreateLogger();
}

// Capture Request.Host before forwarding rewrites it from X-Forwarded-Host.
app.Use((context, next) =>
{
    context.Items[TenantIdResolver.OriginalRequestHostItemKey] = context.Request.Host.Host;
    return next();
});
app.UseForwardedHeaders();
app.UseCorrelationId();
app.UsePlatformTenantConfiguration();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error/ServerError");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}
else
{
    // In development, still show custom error page but with more details in logs
    app.UseExceptionHandler("/Error/ServerError");
}

app.UseFlexFormsSecurityHeaders(configuration, app.Environment);

// Health probes (App Gateway / ACA) often use HTTP; do not redirect them to HTTPS.
app.UseWhen(
    static context =>
    {
        var path = context.Request.Path;
        return !(path.Equals("/health", StringComparison.OrdinalIgnoreCase)
                 || path.Equals("/healthz", StringComparison.OrdinalIgnoreCase)
                 || path.Equals("/liveness", StringComparison.OrdinalIgnoreCase)
                 || path.Equals("/readiness", StringComparison.OrdinalIgnoreCase));
    },
    static branch => branch.UseHttpsRedirection());
app.UseResponseCompression();

app.UseStaticFiles();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        const int days = 30;
        ctx.Context.Response.Headers["Cache-Control"] = $"public, max-age={days * 24 * 60 * 60}";
    }
});

app.UseRouting();
app.UseCookiePolicy();

app.UseRequestTiming();
app.UseSession();
app.UseRequestTimingSession();

app.UseStatusCodePages(ctx =>
{
    if (AuthenticationPathExclusions.ShouldSkip(ctx.HttpContext.Request.Path))
    {
        return Task.CompletedTask;
    }

    var c = ctx.HttpContext.Response.StatusCode;
    var statusPagesLogger = ctx.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>()
        .CreateLogger("GovUK.Dfe.FlexForms.Web.StatusCodePages");
    // 401/403/5xx get an error reference (in the query string: no MVC filter runs here). 404 does not.
    if (c is 401 or 403) ErrorReference.RedirectToErrorPage(ctx.HttpContext, "/Error/Forbidden", statusPagesLogger, $"Bare {c} response");
    else if (c == 404) ctx.HttpContext.Response.Redirect("/Error/NotFound");
    else if (c >= 500 && c < 600) ErrorReference.RedirectToErrorPage(ctx.HttpContext, "/Error/ServerError", statusPagesLogger, $"Bare {c} response");
    return Task.CompletedTask;
});

app.UseAuthentication();
app.UseMiddleware<TenantSessionBindingMiddleware>();
app.UseReportingSessionBinding();
app.UseTokenManagementMiddleware();
app.UseActivityBasedTokenRefresh(); // Session management: idle timeout 30min, absolute timeout 8hr, token refresh at 30min remaining
app.UsePermissionsCache();
app.UseAuthorization();
app.UseTemplateSelection();
app.UseRequestTelemetryEnrichment();

app.MapRazorPages();
app.MapControllers();

// Liveness probe: no tenant resolution, no auth. Used by App Gateway / Container Apps probes.
// ShortCircuit answers straight from UseRouting, so probes never reach session (Redis), auth or tenant middleware;
// otherwise a Redis outage fails the probe and Container Apps restarts the container.
app.MapGet("/health", () => Results.Text("Healthy", "text/plain"))
    .AllowAnonymous()
    .ShortCircuit();
app.MapGet("/healthz", () => Results.Text("Healthy", "text/plain"))
    .AllowAnonymous()
    .ShortCircuit();
app.MapGet("/liveness", () => Results.Text("Healthy", "text/plain"))
    .AllowAnonymous()
    .ShortCircuit();

// Landing goes through template selection gate (middleware) then dashboard.
app.MapGet("/", context =>
{
    context.Response.Redirect("/applications/dashboard");
    return Task.CompletedTask;
});

app.UseGovUkFrontend();

// TokenManagementMiddleware now handles all logout logic internally
// No additional token expiry handlers needed

await app.RunAsync();


[ExcludeFromCodeCoverage]
public partial class Program
{
    /// <summary>
    /// Clears the local auth cookie and session after IdP sign-out (or recoverable failure).
    /// </summary>
    internal static async Task CompleteLocalSignOutAsync(HttpContext httpContext)
    {
        await httpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        httpContext.Session.Clear();
    }

    /// <summary>
    /// Logs the IdP failure on the server and sends the browser to the generic error page.
    /// Exception text must not appear on the query string (logs, history, Referer).
    /// </summary>
    internal static void StampTenantIdClaim(TokenValidatedContext context)
    {
        var tenantId = context.HttpContext.RequestServices.GetService<ITenantRequestContext>()?.TenantId;
        if (tenantId is Guid id
            && context.Principal?.Identity is ClaimsIdentity identity
            && !identity.HasClaim(c => c.Type == TenantSessionBindingMiddleware.TenantIdClaimType))
        {
            identity.AddClaim(new Claim(TenantSessionBindingMiddleware.TenantIdClaimType, id.ToString()));
        }
    }

    internal static Task RedirectOnOidcAuthenticationFailed(AuthenticationFailedContext context)
    {
        var logger = context.HttpContext.RequestServices
            .GetService<ILoggerFactory>()
            ?.CreateLogger("OidcAuthentication");
        logger?.LogError(context.Exception, "OIDC authentication failed.");
        context.HandleResponse();
        ErrorReference.RedirectToErrorPage(
            context.HttpContext,
            "/Error/ServerError",
            logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance,
            "OIDC authentication failed");
        return Task.CompletedTask;
    }

    /// <summary>
    /// Treats common post-logout OIDC failures (missing correlation/state) as successful sign-out.
    /// </summary>
    internal static bool IsRecoverableOidcRemoteFailure(
        string error,
        PathString requestPath,
        params string[] recoverablePaths)
    {
        if (error.Contains("message.State", StringComparison.OrdinalIgnoreCase)
            || error.Contains("Correlation failed", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return recoverablePaths.Any(path => requestPath.StartsWithSegments(path));
    }
}