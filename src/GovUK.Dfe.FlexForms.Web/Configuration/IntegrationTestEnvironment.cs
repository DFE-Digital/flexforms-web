namespace GovUK.Dfe.FlexForms.Web.Configuration;

/// <summary>
/// The in-process integration test host (<c>WebApplicationFactory</c>). It is never a deployed
/// environment, so test-only stand-ins registered behind this gate cannot reach Production, Staging,
/// Test or a developer machine.
/// </summary>
public static class IntegrationTestEnvironment
{
    public const string Name = "IntegrationTest";

    /// <summary>True only when the host environment name is exactly <see cref="Name"/>.</summary>
    public static bool IsActive(IHostEnvironment? environment)
        => environment is not null && IsActive(environment.EnvironmentName);

    /// <summary>True only when <paramref name="environmentName"/> is exactly <see cref="Name"/>.</summary>
    public static bool IsActive(string? environmentName)
        => string.Equals(environmentName, Name, StringComparison.Ordinal);
}
