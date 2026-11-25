using System.Net;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using GovUK.Dfe.CoreLibs.Caching.Interfaces;
using GovUK.Dfe.FlexForms.Application.Interfaces;
using GovUK.Dfe.FlexForms.Infrastructure.Caching;
using GovUK.Dfe.FlexForms.Web.IntegrationTests.Hosting.Fakes;
using GovUK.Dfe.FlexForms.Web.Services.Platform;
using GovUK.Dfe.FlexForms.Web.Services.Tenant;
using MassTransit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using StackExchange.Redis;

namespace GovUK.Dfe.FlexForms.Web.IntegrationTests.Hosting;

/// <summary>
/// The Web host boots in-process against the stub API, with Redis, Service Bus, Azure keys and
/// Entra all switched off, and serves the dashboard to signed-in users.
/// </summary>
public class WebHostBootTests(FlexFormsWebHost host) : IClassFixture<FlexFormsWebHost>
{
    [Fact]
    public async Task Health_ShouldAnswer_WithoutResolvingATenant()
    {
        using var client = host.CreateClient();

        using var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Dashboard_ShouldListTheApplicantsApplications_WhenApplicantSignsIn()
    {
        using var client = await host.SignInAsync(TestUser.Applicant);

        var page = await GetPageAsync(client, "/applications/dashboard");

        Assert.Equal("Your applications", page.QuerySelector("h1")?.TextContent.Trim());
        var row = Assert.Single(page.QuerySelectorAll("table tbody tr"));
        Assert.Contains("APP-ALPHA-0001", row.TextContent);
        Assert.Contains(row.QuerySelectorAll("a"), a => a.GetAttribute("href") == "/applications/APP-ALPHA-0001");
        Assert.Contains("In progress", row.TextContent);
        Assert.NotNull(page.QuerySelector("#start-new-application-button"));
        Assert.Null(NavLink(page, "/admin"));
        Assert.Empty(host.Api.UnmatchedRequests);
    }

    [Fact]
    public async Task Dashboard_ShouldShowAdminNavigation_WhenAdminSignsIn()
    {
        using var client = await host.SignInAsync(TestUser.Admin);

        var page = await GetPageAsync(client, "/applications/dashboard");

        Assert.Equal("Your applications", page.QuerySelector("h1")?.TextContent.Trim());
        Assert.NotNull(NavLink(page, "/admin"));
        Assert.NotNull(NavLink(page, "/templates"));
        Assert.Empty(host.Api.UnmatchedRequests);
    }

    [Fact]
    public async Task Dashboard_ShouldRedirectToTheTenantsDfESignIn_WhenNotSignedIn()
    {
        using var client = host.CreateTenantClient();

        using var response = await client.GetAsync("/applications/dashboard");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location!.ToString();
        Assert.StartsWith($"{host.Api.BaseUrl}{IntegrationTestTenant.DfESignInPath}/auth?", location);
        Assert.Contains("client_id=alpha-integration-test", location);
    }

    [Fact]
    public async Task PlatformApi_ShouldBeCalledWithTheIntegrationTestToken()
    {
        using var client = host.CreateTenantClient();
        using var _ = await client.GetAsync("/applications/dashboard");

        var platformCalls = host.Api.Requests
            .Where(e => e.RequestMessage.Path.StartsWith("/v1/host-config", StringComparison.Ordinal)
                        || e.RequestMessage.Path.StartsWith("/v1/tenant-config", StringComparison.Ordinal))
            .ToList();
        Assert.Contains(platformCalls, e => e.RequestMessage.Path == "/v1/host-config");
        Assert.All(platformCalls, e => Assert.Equal(
            $"Bearer {IntegrationTestPlatformAccessTokenProvider.Token}",
            e.RequestMessage.Headers!["Authorization"].Single()));
    }

    [Fact]
    public void OutsideServices_ShouldBeSwitchedOffOrInProcess()
    {
        Assert.Equal("loopback", host.Services.GetRequiredService<IBus>().Address.Scheme);
        Assert.IsType<InMemoryRedisCacheService>(host.Services.GetRequiredService<IAdvancedRedisCacheService>());
        Assert.IsType<InMemorySharedCacheStore>(host.Services.GetRequiredService<ISharedCacheStore>());
        Assert.Same(host.InfectedFiles, host.Services.GetRequiredService<IInfectedFileStore>());
        Assert.Throws<InvalidOperationException>(() => host.Services.GetRequiredService<IConnectionMultiplexer>());
        Assert.DoesNotContain(
            host.Services.GetServices<IHostedService>(),
            s => s is TwoLevelCache or TenantConfigurationInvalidator);
    }

    private static async Task<IDocument> GetPageAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return new HtmlParser().ParseDocument(await response.Content.ReadAsStringAsync());
    }

    private static IElement? NavLink(IDocument page, string href)
        => page.QuerySelectorAll("a.govuk-service-navigation__link").FirstOrDefault(a => a.GetAttribute("href") == href);
}
