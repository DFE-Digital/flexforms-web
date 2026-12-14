using System.Net;
using GovUK.Dfe.FlexForms.Web.IntegrationTests.Hosting;
using WireMock.Matchers;

namespace GovUK.Dfe.FlexForms.Web.IntegrationTests.Security;

/// <summary>
/// How the Web host turns people away: a non-admin on an admin page, a session from another tenant, and a
/// user the API no longer counts as a member of the tenant. The API decides membership; these tests serve
/// its refusals and check what the person sees and whether they stay signed in.
/// </summary>
public sealed class AccessDenialTests(FlexFormsWebHost host) : IClassFixture<FlexFormsWebHost>, IAsyncLifetime
{
    private const string ServiceEmail = "scan-callback@service.integration.test";
    private const string ServiceApiKey = "integration-test-service-api-key";

    public Task InitializeAsync() => Task.CompletedTask;

    public Task DisposeAsync() => host.UseTenantSettingsAsync();

    [Theory]
    [InlineData("/admin")]
    [InlineData("/admin/organisation-settings")]
    [InlineData("/admin/contributor-management")]
    [InlineData("/admin/role-manager")]
    [InlineData("/admin/user-manager")]
    [InlineData("/admin/applications")]
    public async Task AnApplicantOnAnAdminPage_ShouldGetNotFound(string path)
    {
        using var applicant = await host.SignInAsync(TestUser.Applicant);

        using var response = await applicant.GetAsync(path);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/Error/NotFound", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task ASessionForAnotherTenant_ShouldBeSignedOut()
    {
        var otherTenant = Guid.Parse("bbbbbbbb-0000-4000-8000-000000000001");
        TestUser.Applicant.Stub(host.Api);
        using var client = host.CreateTenantClient();
        using (var signIn = await client.PostAsync(TestSignIn.Path, TestSignIn.Form(TestUser.Applicant, otherTenant)))
        {
            signIn.EnsureSuccessStatusCode();
        }

        using var response = await client.GetAsync("/applications/dashboard");
        using var afterwards = await client.GetAsync("/applications/dashboard");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        AssertRedirectsToForbidden(response);
        Assert.Equal(HttpStatusCode.Redirect, afterwards.StatusCode);
        Assert.StartsWith($"{host.Api.BaseUrl}{IntegrationTestTenant.DfESignInPath}/auth?", afterwards.Headers.Location!.ToString());
    }

    [Fact]
    public async Task AUserRemovedFromTheTenant_ShouldBeToldWhy_AndOfferedSignOut()
    {
        var removed = TestUser.NewApplicant("removed.user@alpha.example");
        RefuseExchange(StubFlexFormsApi.Request("POST", "/v1/tokens/exchange").WithBody(new WildcardMatcher($"*{removed.IdToken}*")));
        using var client = await host.SignInAsync(removed);

        using var response = await client.GetAsync("/applications/dashboard");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        AssertRedirectsToForbidden(response);
        var forbidden = await HtmlPage.FollowAsync(client, response);
        Assert.Equal("You do not have permission", forbidden.Heading?.TextContent.Trim());
        Assert.Contains("You are not authorised to access this service.", forbidden.Text);
        // The page shows the 6-digit reference from the redirect, which is also in the logs as ErrorId.
        Assert.Equal(ReferenceFrom(response), forbidden.Query(".govuk-tag--red")?.TextContent.Trim());
        Assert.Contains(forbidden.QueryAll("a"), a => a.GetAttribute("href") == "/Logout" && a.TextContent.Trim() == "sign out");

        // Still signed in, so the sign-out link can end the identity provider session; each request is refused again.
        using var afterwards = await client.GetAsync("/applications/dashboard");
        Assert.Equal(HttpStatusCode.Redirect, afterwards.StatusCode);
        AssertRedirectsToForbidden(afterwards);
    }

    [Fact]
    public async Task AServiceCallerWhoseEmailIsNotATenantMember_ShouldBeToldWhy()
    {
        // The service token the Web host mints is exchanged like a user's id token; the API refuses an email
        // with no membership in the tenant.
        RefuseExchange(StubFlexFormsApi.Request("POST", "/v1/tokens/exchange"), priority: 20);
        await UseServiceCallerAsync();
        using var client = host.CreateTenantClient();
        var exchangesBefore = host.Api.Received("POST", "/v1/tokens/exchange").Count;

        using var response = await client.SendAsync(ServiceRequest(ServiceApiKey));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        AssertRedirectsToForbidden(response);
        Assert.NotEmpty(host.Api.Received("POST", "/v1/tokens/exchange").Skip(exchangesBefore));
        var forbidden = await HtmlPage.FollowAsync(client, response);
        // The page shows the 6-digit reference from the redirect, which is also in the logs as ErrorId.
        Assert.Equal(ReferenceFrom(response), forbidden.Query(".govuk-tag--red")?.TextContent.Trim());
    }

    [Fact]
    public async Task AServiceCallerWithTheWrongKey_ShouldBeRefusedBeforeAnyExchange()
    {
        await UseServiceCallerAsync();
        using var client = host.CreateTenantClient();
        var exchangesBefore = host.Api.Received("POST", "/v1/tokens/exchange").Count;

        using var response = await client.SendAsync(ServiceRequest("not-the-key"));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        AssertRedirectsToForbidden(response);
        Assert.Empty(host.Api.Received("POST", "/v1/tokens/exchange").Skip(exchangesBefore));
        var forbidden = await HtmlPage.FollowAsync(client, response);
        // Every refusal has a reference the caller can quote; it matches the one in the logs.
        Assert.Equal(ReferenceFrom(response), forbidden.Query(".govuk-tag--red")?.TextContent.Trim());
    }

    /// <summary>The tenant's internal service settings: one service caller, and the key its tokens are signed with.</summary>
    private Task UseServiceCallerAsync() => host.UseTenantSettingsAsync(new Dictionary<string, string?>
    {
        ["InternalServiceAuth:Services:0:Email"] = ServiceEmail,
        ["InternalServiceAuth:Services:0:ApiKey"] = ServiceApiKey,
        ["InternalServiceAuth:SecretKey"] = "integration-test-service-token-signing-key-0123456789",
        ["InternalServiceAuth:Issuer"] = "external-applications-web",
        ["InternalServiceAuth:Audience"] = "external-applications-api",
    });

    private static HttpRequestMessage ServiceRequest(string apiKey)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/applications/dashboard");
        request.Headers.Add("x-service-email", ServiceEmail);
        request.Headers.Add("x-service-api-key", apiKey);
        return request;
    }

    [Fact]
    public async Task TestAuthentication_ShouldStayOff_OutsideTheEnvironmentsAllowedIt_EvenWhenTheTenantTurnsItOn()
    {
        await host.UseTenantSettingsAsync(new Dictionary<string, string?>
        {
            ["Authentication:Scheme"] = "TestAuthentication",
            ["TestAuthentication:Enabled"] = "true",
        });
        using var client = host.CreateTenantClient();

        using var dashboard = await client.GetAsync("/applications/dashboard");
        using var testLogin = await client.GetAsync("/TestLogin");

        Assert.Equal(HttpStatusCode.Redirect, dashboard.StatusCode);
        Assert.StartsWith($"{host.Api.BaseUrl}{IntegrationTestTenant.DfESignInPath}/auth?", dashboard.Headers.Location!.ToString());
        Assert.NotEqual(HttpStatusCode.OK, testLogin.StatusCode);
    }

    private void RefuseExchange(WireMock.RequestBuilders.IRequestBuilder request, int priority = 1)
        => host.Api.Respond(
            request,
            new { statusCode = 403, message = $"User is not a member of tenant '{IntegrationTestTenant.Name}'.", exceptionType = "Forbidden" },
            status: 403,
            priority: priority);

    /// <summary>Middleware redirects to error pages carry the request's 6-digit error reference.</summary>
    private static void AssertRedirectsToForbidden(HttpResponseMessage response) =>
        Assert.Matches(@"^/Error/Forbidden\?errorReference=\d{6}$", response.Headers.Location?.OriginalString);

    private static string ReferenceFrom(HttpResponseMessage response) =>
        response.Headers.Location!.OriginalString.Split("errorReference=")[1];
}
