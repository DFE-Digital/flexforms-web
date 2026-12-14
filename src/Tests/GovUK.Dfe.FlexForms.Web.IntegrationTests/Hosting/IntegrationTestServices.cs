using GovUK.Dfe.CoreLibs.Caching.Interfaces;
using GovUK.Dfe.FlexForms.Api.Client.Security;
using GovUK.Dfe.FlexForms.Application.Interfaces;
using GovUK.Dfe.FlexForms.Infrastructure.Caching;
using GovUK.Dfe.FlexForms.Infrastructure.Consumers;
using GovUK.Dfe.FlexForms.Web.Services.Tenant;
using GovUK.Dfe.FlexForms.Web.IntegrationTests.Hosting.Fakes;
using MassTransit;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using StackExchange.Redis;

namespace GovUK.Dfe.FlexForms.Web.IntegrationTests.Hosting;

/// <summary>
/// Replaces the Web host's outside services for the integration test host. Everything else, including
/// the CoreLibs session and cache adapters, runs as it does when deployed.
/// </summary>
public static class IntegrationTestServices
{
    public static void Replace(IServiceCollection services, InMemoryInfectedFileStore infectedFiles)
    {
        // Redis: the CoreLibs adapters (session, IDistributedCache, API token cache) run on an in-memory
        // store, and anything still asking for a connection fails loudly instead of dialling localhost.
        services.RemoveAll<IConnectionMultiplexer>();
        services.AddSingleton<IConnectionMultiplexer>(_ =>
            throw new InvalidOperationException("Redis is switched off in the integration test host."));
        services.RemoveAll<IAdvancedRedisCacheService>();
        services.RemoveAll<ICacheService<IRedisCacheType>>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<InMemoryRedisCacheService>();
        services.AddSingleton<IAdvancedRedisCacheService>(sp => sp.GetRequiredService<InMemoryRedisCacheService>());
        services.AddSingleton<ICacheService<IRedisCacheType>>(sp => sp.GetRequiredService<InMemoryRedisCacheService>());

        services.RemoveAll<ISharedCacheStore>();
        services.AddSingleton<ISharedCacheStore, InMemorySharedCacheStore>();
        services.RemoveAll<IInfectedFileStore>();
        services.AddSingleton<IInfectedFileStore>(infectedFiles);

        // The Redis invalidation backplanes: one Web replica, so nothing to hear from.
        RemoveHostedService<TwoLevelCache>(services);
        RemoveHostedService<TenantConfigurationInvalidator>(services);

        // Service Bus: the in-memory MassTransit test harness, with the Web host's consumer.
        // WaitUntilStarted prevents MassTransitHostedService.StopAsync from racing with startup
        // (ReceiveEndpoint.Stop NRE) when a fast test class disposes its host.
        services.AddMassTransitTestHarness(x => x.AddConsumer<ScanResultConsumer>());
        services.Configure<MassTransitHostOptions>(options => options.WaitUntilStarted = true);

        // The Web host's own Entra token for the API.
        services.RemoveAll<ITokenAcquisitionService>();
        services.AddScoped<ITokenAcquisitionService, StubTokenAcquisitionService>();

        services.AddSingleton<IStartupFilter, TestSignIn.StartupFilter>();
    }

    // AddHostedService(sp => sp.GetRequiredService<T>()) keeps the lambda, whose return type names T.
    private static void RemoveHostedService<T>(IServiceCollection services)
    {
        var descriptor = services.Single(d => d.ServiceType == typeof(IHostedService)
                                              && d.ImplementationFactory?.Method.ReturnType == typeof(T));
        services.Remove(descriptor);
    }
}
