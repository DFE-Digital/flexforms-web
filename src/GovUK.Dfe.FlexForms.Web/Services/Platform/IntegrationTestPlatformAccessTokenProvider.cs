using GovUK.Dfe.FlexForms.Web.Configuration;

namespace GovUK.Dfe.FlexForms.Web.Services.Platform;

/// <summary>
/// Platform API token for the in-process integration test host, where the platform API is a local
/// stub and there is no Entra credential. Registered only when <see cref="IntegrationTestEnvironment"/>
/// is active, and refuses to be built in any other environment.
/// </summary>
public sealed class IntegrationTestPlatformAccessTokenProvider : IPlatformAccessTokenProvider
{
    public const string Token = "integration-test-platform-token";

    public IntegrationTestPlatformAccessTokenProvider(IHostEnvironment environment)
    {
        if (!IntegrationTestEnvironment.IsActive(environment))
        {
            throw new InvalidOperationException(
                $"{nameof(IntegrationTestPlatformAccessTokenProvider)} is only available in the " +
                $"{IntegrationTestEnvironment.Name} environment, not '{environment.EnvironmentName}'.");
        }
    }

    public Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(Token);
}
