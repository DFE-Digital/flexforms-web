using GovUK.Dfe.FlexForms.Web.Configuration;
using GovUK.Dfe.FlexForms.Web.Services.Platform;
using Microsoft.Extensions.Hosting;
using NSubstitute;

namespace GovUK.Dfe.FlexForms.Web.UnitTests.Configuration;

public class IntegrationTestEnvironmentTests
{
    [Fact]
    public void IsActive_ReturnsTrue_OnlyForTheIntegrationTestEnvironment()
        => Assert.True(IntegrationTestEnvironment.IsActive(HostEnvironment("IntegrationTest")));

    [Theory]
    [InlineData("Production")]
    [InlineData("Prod")]
    [InlineData("Staging")]
    [InlineData("Test")]
    [InlineData("Development")]
    [InlineData("Local")]
    [InlineData("integrationtest")]
    [InlineData("INTEGRATIONTEST")]
    [InlineData("IntegrationTest ")]
    [InlineData("IntegrationTests")]
    [InlineData("")]
    [InlineData(null)]
    public void IsActive_ReturnsFalse_ForEveryOtherEnvironment(string? environmentName)
    {
        Assert.False(IntegrationTestEnvironment.IsActive(environmentName));
        Assert.False(IntegrationTestEnvironment.IsActive(HostEnvironment(environmentName)));
    }

    [Fact]
    public void IsActive_ReturnsFalse_WhenHostEnvironmentIsNull()
        => Assert.False(IntegrationTestEnvironment.IsActive((IHostEnvironment?)null));

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    [InlineData("Test")]
    [InlineData("Development")]
    [InlineData("Local")]
    public void StubPlatformTokenProvider_RefusesToBeBuilt_OutsideTheIntegrationTestEnvironment(string environmentName)
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => new IntegrationTestPlatformAccessTokenProvider(HostEnvironment(environmentName)));

        Assert.Contains(environmentName, error.Message);
    }

    [Fact]
    public async Task StubPlatformTokenProvider_ReturnsTheFixedToken_InTheIntegrationTestEnvironment()
    {
        var provider = new IntegrationTestPlatformAccessTokenProvider(HostEnvironment(IntegrationTestEnvironment.Name));

        Assert.Equal(IntegrationTestPlatformAccessTokenProvider.Token, await provider.GetAccessTokenAsync());
    }

    internal static IHostEnvironment HostEnvironment(string? environmentName)
    {
        var environment = Substitute.For<IHostEnvironment>();
        environment.EnvironmentName.Returns(environmentName);
        return environment;
    }
}
