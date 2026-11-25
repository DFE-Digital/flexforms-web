using GovUK.Dfe.FlexForms.Api.Client.Security;

namespace GovUK.Dfe.FlexForms.Web.IntegrationTests.Hosting.Fakes;

/// <summary>The Web app's own service token for the API, which would otherwise come from Entra.</summary>
public sealed class StubTokenAcquisitionService : ITokenAcquisitionService
{
    public const string Token = "integration-test-service-token";

    public Task<string> GetTokenAsync() => Task.FromResult(Token);
}
