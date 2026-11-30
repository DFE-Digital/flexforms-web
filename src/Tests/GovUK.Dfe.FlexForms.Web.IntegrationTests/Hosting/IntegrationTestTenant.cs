using System.Text.Json;
using GovUK.Dfe.CoreLibs.Contracts.ExternalApplications.Enums;
using GovUK.Dfe.CoreLibs.Contracts.ExternalApplications.Models.Response;

namespace GovUK.Dfe.FlexForms.Web.IntegrationTests.Hosting;

/// <summary>The single tenant the integration test host serves, and the platform configuration behind it.</summary>
public static class IntegrationTestTenant
{
    public static readonly Guid Id = Guid.Parse("aaaaaaaa-0000-4000-8000-000000000001");
    public const string Name = "Alpha";
    public const string Hostname = "alpha.integration.test";
    public static readonly Uri Address = new($"https://{Hostname}/");
    public static readonly Guid TemplateId = Guid.Parse("aaaaaaaa-0000-4000-8000-000000000101");
    public static readonly Guid TemplateVersionId = Guid.Parse("aaaaaaaa-0000-4000-8000-000000000102");
    public const string TemplateName = "Integration test form";

    /// <summary>Where the stub API serves DfE Sign-in's discovery document (the tenant's DfE Sign-in authority).</summary>
    public const string DfESignInPath = "/dfe-signin";

    /// <summary>
    /// Host settings the platform API returns at start-up. They take the place of
    /// <c>appsettings.bootstrap.json</c>, which the integration test host does not load. Azure
    /// data-protection keys are off; every other address is the stub API or a reserved <c>.test</c>
    /// name that never resolves. The Service Bus connection string only lets registration run: the
    /// MassTransit test harness replaces the transport.
    /// </summary>
    public static Dictionary<string, string?> HostConfiguration(string apiBaseUrl) => new()
    {
        ["ExternalApplicationsApiClient:BaseUrl"] = $"{apiBaseUrl}/",
        ["ExternalApplicationsApiClient:RequestTokenExchange"] = "true",
        ["ExternalApplicationsApiClient:AutoRegisterUsers"] = "false",
        ["DataProtection:UseAzure"] = "false",
        ["DfESignIn:Authority"] = "https://signin.integration.test",
        ["DfESignIn:ClientId"] = "integration-test",
        ["DfESignIn:ClientSecret"] = "integration-test",
        ["DfESignIn:RedirectUri"] = $"{Address}signin-oidc",
        ["DfESignIn:Scopes:0"] = "openid",
        ["DfESignIn:ResponseType"] = "code",
        ["DfESignIn:RequireHttpsMetadata"] = "false",
        ["EntraSso:Enabled"] = "false",
        ["EntraSso:Instance"] = "https://entra.integration.test/",
        ["EntraSso:TenantId"] = "00000000-0000-0000-0000-000000000000",
        ["EntraSso:ClientId"] = "integration-test",
        ["EntraSso:CallbackPath"] = "/signin-entra",
        ["EntraSso:SignedOutCallbackPath"] = "/signout-callback-entra",
        ["MassTransit:Transport"] = "AzureServiceBus",
        ["MassTransit:AzureServiceBus:ConnectionString"] =
            "Endpoint=sb://servicebus.integration.test/;SharedAccessKeyName=integration-test;SharedAccessKey=aW50ZWdyYXRpb24tdGVzdA==",
        ["Authorization:Policies:0:Name"] = "OpenIdConnectPolicy",
        ["Authorization:Policies:0:Operator"] = "AND",
    };

    /// <summary>Tenant settings the platform API returns for <see cref="Id"/>.</summary>
    public static Dictionary<string, string?> TenantConfiguration(string apiBaseUrl) => new()
    {
        ["DfESignIn:Authority"] = $"{apiBaseUrl}{DfESignInPath}",
        ["DfESignIn:ClientId"] = "alpha-integration-test",
        ["DfESignIn:ClientSecret"] = "integration-test",
        ["DfESignIn:RedirectUri"] = $"{Address}signin-oidc",
        ["DfESignIn:Scopes:0"] = "openid",
        ["DfESignIn:Scopes:1"] = "email",
        ["DfESignIn:Scopes:2"] = "profile",
        ["ExternalApplicationsApiClient:BaseUrl"] = $"{apiBaseUrl}/",
        ["ExternalApplicationsApiClient:Scope"] = "api://integration-test/.default",
        ["ExternalApplicationsApiClient:RequestTokenExchange"] = "true",
        ["ExternalApplicationsApiClient:AutoRegisterUsers"] = "false",
        ["TokenRefresh:TokenEndpoint"] = "https://signin.integration.test/token",
        ["TokenRefresh:IntrospectionEndpoint"] = "https://signin.integration.test/token/introspection",
        ["TokenRefresh:ClientId"] = "integration-test",
        ["TokenRefresh:ClientSecret"] = "integration-test",
    };

    /// <summary>Stubs what the Web host calls before any page: host config, tenant resolution and config, DfE Sign-in discovery.</summary>
    public static void StubPlatform(StubFlexFormsApi api)
    {
        var authority = $"{api.BaseUrl}{DfESignInPath}";
        api.Get($"{DfESignInPath}/.well-known/openid-configuration", new Dictionary<string, object>
        {
            ["issuer"] = authority,
            ["authorization_endpoint"] = $"{authority}/auth",
            ["token_endpoint"] = $"{authority}/token",
            ["end_session_endpoint"] = $"{authority}/session/end",
            ["jwks_uri"] = $"{authority}/certs",
            ["response_types_supported"] = new[] { "code" },
            ["subject_types_supported"] = new[] { "public" },
            ["id_token_signing_alg_values_supported"] = new[] { "RS256" },
        });
        api.Get($"{DfESignInPath}/certs", new { keys = Array.Empty<object>() });
        api.Get("/v1/host-config", new { target = "Web", loadedAtUtc = DateTime.UtcNow, configuration = HostConfiguration(api.BaseUrl) });
        api.Get("/v1/tenant-config/resolve", new { tenantId = Id, tenantName = Name, hostname = Hostname });
        StubTenantConfiguration(api, new Dictionary<string, string?>());
    }

    /// <summary>The id of the tenant configuration stub, so a later call replaces it.</summary>
    private static readonly Guid TenantConfigurationStubId = Guid.Parse("aaaaaaaa-0000-4000-8000-0000000000c1");

    /// <summary>
    /// Serves the tenant's configuration with <paramref name="settings"/> on top, as the platform API does
    /// once an admin has saved organisation settings (for example <c>NotificationBanner:Enabled</c>).
    /// The Web host keeps serving what it cached until that cache is invalidated.
    /// </summary>
    public static void StubTenantConfiguration(StubFlexFormsApi api, IReadOnlyDictionary<string, string?> settings)
    {
        var configuration = TenantConfiguration(api.BaseUrl);
        foreach (var (key, value) in settings)
        {
            configuration[key] = value;
        }

        api.Respond(
            StubFlexFormsApi.Request("GET", $"/v1/tenant-config/tenants/{Id:D}"),
            new
            {
                tenantId = Id,
                tenantName = Name,
                target = "Web",
                loadedAtUtc = DateTime.UtcNow,
                configuration,
            },
            id: TenantConfigurationStubId);
    }

    /// <summary>The smallest usable template: one section, one task, one page with one question.</summary>
    public static string TemplateJson(Guid? templateId = null) => JsonSerializer.Serialize(new
    {
        templateId = (templateId ?? TemplateId).ToString(),
        templateName = TemplateName,
        description = "Used by the Web integration tests.",
        taskGroups = new[]
        {
            new
            {
                groupId = "about",
                groupName = "About you",
                groupOrder = 1,
                groupStatus = "NotStarted",
                tasks = new[]
                {
                    new
                    {
                        taskId = "your-details",
                        taskName = "Your details",
                        taskOrder = 1,
                        taskStatus = "NotStarted",
                        pages = new[]
                        {
                            new
                            {
                                pageId = "your-name",
                                title = "Your name",
                                description = "",
                                slug = "your-name",
                                pageOrder = 1,
                                fields = new[]
                                {
                                    new { fieldId = "fullName", type = "text", order = 1, required = true, label = new { value = "Your name" } },
                                },
                            },
                        },
                    },
                },
            },
        },
    });

    /// <summary>The tenant's one live template, which every user in these tests can open.</summary>
    public static void StubTemplates(StubFlexFormsApi api)
    {
        api.Get("/v1/templates", new[]
        {
            new TemplateDto
            {
                TemplateId = TemplateId,
                Name = TemplateName,
                CreatedOn = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                LatestVersionNumber = "1.0.0",
                IsLive = true,
            },
        });
        api.Get($"/v1/templates/{TemplateId}/custom-statuses", Array.Empty<CustomApplicationStatusDto>());
        api.Get($"/v1/templates/{TemplateId}/schema", new TemplateSchemaDto
        {
            TemplateId = TemplateId,
            TemplateVersionId = TemplateVersionId,
            VersionNumber = "1.0.0",
            JsonSchema = TemplateJson(),
        });
    }

    /// <summary>
    /// An application as <c>GET v1/applications/reference/{reference}</c> returns it: with its template
    /// schema and lead applicant, which the task list, preview and submitted pages read.
    /// </summary>
    public static ApplicationDto OpenedApplication(
        Guid id, string reference, ApplicationStatus status, TestUser leadApplicant, Guid? templateId = null) => new()
        {
            ApplicationId = id,
            ApplicationReference = reference,
            TemplateVersionId = TemplateVersionId,
            TemplateName = TemplateName,
            Status = status,
            DateCreated = new DateTime(2026, 11, 2, 9, 30, 0, DateTimeKind.Utc),
            CreatedBy = new UserDto
            {
                UserId = leadApplicant.UserId,
                Email = leadApplicant.Email,
                Name = $"{leadApplicant.FirstName} {leadApplicant.LastName}",
            },
            TemplateSchema = new TemplateSchemaDto
            {
                TemplateId = templateId ?? TemplateId,
                TemplateVersionId = TemplateVersionId,
                VersionNumber = "1.0.0",
                JsonSchema = TemplateJson(templateId),
            },
        };

    /// <summary>An application on the tenant's template, for a user's dashboard.</summary>
    public static ApplicationDto Application(Guid id, string reference, ApplicationStatus status) => new()
    {
        ApplicationId = id,
        ApplicationReference = reference,
        TemplateVersionId = TemplateVersionId,
        TemplateName = TemplateName,
        Status = status,
        DateCreated = new DateTime(2026, 11, 2, 9, 30, 0, DateTimeKind.Utc),
    };
}
