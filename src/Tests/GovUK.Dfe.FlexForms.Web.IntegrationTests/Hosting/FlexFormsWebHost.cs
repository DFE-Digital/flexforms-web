using GovUK.Dfe.FlexForms.Web.Configuration;
using GovUK.Dfe.FlexForms.Web.IntegrationTests.Hosting.Fakes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using GovUK.Dfe.FlexForms.Web.Services.Tenant;
using Microsoft.Extensions.DependencyInjection;

namespace GovUK.Dfe.FlexForms.Web.IntegrationTests.Hosting;

/// <summary>
/// The real Web host, booted in the <see cref="IntegrationTestEnvironment"/> against
/// <see cref="StubFlexFormsApi"/>. Use it as a class fixture.
/// </summary>
public class FlexFormsWebHost : WebApplicationFactory<Program>
{
    public FlexFormsWebHost()
    {
        IntegrationTestTenant.StubPlatform(Api);
        IntegrationTestTenant.StubTemplates(Api);
    }

    public StubFlexFormsApi Api { get; } = new();

    public InMemoryInfectedFileStore InfectedFiles { get; } = new();

    private readonly HashSet<string> _stubbedUsers = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A browser-like client for the tenant's hostname: keeps cookies, does not follow redirects.</summary>
    public HttpClient CreateTenantClient() => CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = IntegrationTestTenant.Address,
        AllowAutoRedirect = false,
        HandleCookies = true,
    });

    /// <summary>A tenant client already signed in as <paramref name="user"/>.</summary>
    public async Task<HttpClient> SignInAsync(TestUser user)
    {
        lock (_stubbedUsers)
        {
            if (_stubbedUsers.Add(user.Email))
            {
                user.Stub(Api);
            }
        }

        var client = CreateTenantClient();
        using var response = await client.PostAsync(TestSignIn.Path, TestSignIn.Form(user, IntegrationTestTenant.Id));
        response.EnsureSuccessStatusCode();
        return client;
    }

    /// <summary>
    /// Serves the tenant's configuration with <paramref name="settings"/> on top and drops the copy the
    /// Web host cached, as saving organisation settings does. Pass none to go back to the defaults.
    /// </summary>
    public async Task UseTenantSettingsAsync(IReadOnlyDictionary<string, string?>? settings = null)
    {
        IntegrationTestTenant.StubTenantConfiguration(Api, settings ?? new Dictionary<string, string?>());
        await Services.GetRequiredService<ITenantConfigurationInvalidator>().InvalidateAsync(IntegrationTestTenant.Id);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(IntegrationTestEnvironment.Name);
        builder.UseSetting("PlatformBootstrap:Enabled", "true");
        builder.UseSetting("PlatformBootstrap:ApiBaseUrl", Api.BaseUrl);
        builder.UseSetting("PlatformBootstrap:Scope", "api://integration-test/.default");
        builder.ConfigureTestServices(services => IntegrationTestServices.Replace(services, InfectedFiles));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            Api.Dispose();
        }
    }
}
