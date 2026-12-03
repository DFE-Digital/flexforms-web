using GovUK.Dfe.FlexForms.Web.Configuration;
using GovUK.Dfe.FlexForms.Web.Extensions;
using GovUK.Dfe.FlexForms.Web.Services.Platform;
using GovUK.Dfe.FlexForms.Web.UnitTests.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GovUK.Dfe.FlexForms.Web.UnitTests.Extensions;

public class PlatformBootstrapExtensionsTests
{
    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    [InlineData("Test")]
    [InlineData("Development")]
    [InlineData("Local")]
    public void AddPlatformTenantConfiguration_RegistersTheEntraTokenProvider_OutsideTheIntegrationTestEnvironment(string environmentName)
    {
        var services = Register(environmentName);

        var descriptor = Assert.Single(services, d => d.ServiceType == typeof(IPlatformAccessTokenProvider));
        Assert.Equal(typeof(PlatformAccessTokenProvider), descriptor.ImplementationType);
    }

    [Fact]
    public void AddPlatformTenantConfiguration_RegistersTheStubTokenProvider_InTheIntegrationTestEnvironment()
    {
        var services = Register(IntegrationTestEnvironment.Name);

        var descriptor = Assert.Single(services, d => d.ServiceType == typeof(IPlatformAccessTokenProvider));
        Assert.Equal(typeof(IntegrationTestPlatformAccessTokenProvider), descriptor.ImplementationType);
    }

    [Fact]
    public void AddPlatformTenantConfiguration_RegistersNoTokenProvider_WhenBootstrapIsDisabled()
    {
        var services = Register(IntegrationTestEnvironment.Name, enabled: false);

        Assert.DoesNotContain(services, d => d.ServiceType == typeof(IPlatformAccessTokenProvider));
    }

    private static ServiceCollection Register(string environmentName, bool enabled = true)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["PlatformBootstrap:Enabled"] = enabled.ToString(),
                ["PlatformBootstrap:ApiBaseUrl"] = "https://platform.example",
            })
            .Build();
        var services = new ServiceCollection();
        services.AddPlatformTenantConfiguration(
            configuration,
            IntegrationTestEnvironmentTests.HostEnvironment(environmentName));
        return services;
    }
}
