using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using GovUK.Dfe.CoreLibs.Contracts.ExternalApplications.Enums;
using GovUK.Dfe.CoreLibs.Contracts.ExternalApplications.Models.Response;
using Microsoft.IdentityModel.Tokens;
using WireMock.Matchers;

namespace GovUK.Dfe.FlexForms.Web.IntegrationTests.Hosting;

/// <summary>
/// A person signed in to the integration test host. Their DfE Sign-in id token is exchanged at the stub
/// API for <see cref="ApiToken"/>, and stubs for their own API calls match on that token.
/// </summary>
public sealed record TestUser(
    string Email,
    string FirstName,
    string LastName,
    IReadOnlyList<string> Roles,
    IReadOnlyList<UserPermissionDto> Permissions)
{
    /// <summary>Applications the user's dashboard lists.</summary>
    public IReadOnlyList<ApplicationDto> Applications { get; init; } = [];

    private static readonly SymmetricSecurityKey SigningKey =
        new(Encoding.UTF8.GetBytes("integration-test-token-signing-key-0123456789abcdef"));

    // Declared before the users below: static fields initialise in order.
    public static readonly Guid ApplicantApplicationId = Guid.Parse("aaaaaaaa-0000-4000-8000-000000000201");

    /// <summary>An applicant: the User role, with their own user record and the tenant's template.</summary>
    public static TestUser Applicant { get; } = new(
        "applicant@alpha.example",
        "Ada",
        "Applicant",
        ["User"],
        [
            Permission(ResourceType.User, "applicant@alpha.example", AccessType.Read),
            Permission(ResourceType.Template, IntegrationTestTenant.TemplateId.ToString(), AccessType.Read),
            Permission(ResourceType.Template, IntegrationTestTenant.TemplateId.ToString(), AccessType.Write),
        ])
    {
        Applications = [IntegrationTestTenant.Application(ApplicantApplicationId, "APP-ALPHA-0001", ApplicationStatus.InProgress)],
    };

    /// <summary>A tenant admin.</summary>
    public static TestUser Admin { get; } = new(
        "admin@alpha.example",
        "Alex",
        "Admin",
        ["Admin"],
        [
            Permission(ResourceType.User, "admin@alpha.example", AccessType.Read),
            Permission(ResourceType.Template, IntegrationTestTenant.TemplateId.ToString(), AccessType.Read),
            Permission(ResourceType.Template, IntegrationTestTenant.TemplateId.ToString(), AccessType.Write),
        ]);

    /// <summary>The DfE Sign-in id token the user signs in with.</summary>
    public string IdToken { get; } = Jwt("https://signin.integration.test", "alpha-integration-test", Email, FirstName, LastName);

    /// <summary>The API's internal token for this user, returned by the token exchange.</summary>
    public string ApiToken { get; } = Jwt("https://api.integration.test", "flexforms-api", Email, FirstName, LastName);

    public UserAuthorizationDto Authorization => new() { Roles = Roles, Permissions = Permissions, InviteScopedApplicationKeys = [] };

    /// <summary>Stubs the token exchange for this user and the calls every signed-in request makes.</summary>
    public void Stub(StubFlexFormsApi api)
    {
        api.Respond(
            StubFlexFormsApi.Request("POST", "/v1/tokens/exchange")
                .WithBody(new WildcardMatcher($"*{IdToken}*")),
            new ExchangeTokenDto { AccessToken = ApiToken, TokenType = "Bearer", ExpiresIn = 3600 });
        api.Respond(StubFlexFormsApi.Request("GET", "/v1/me/permissions", this), Authorization);
        api.Respond(
            StubFlexFormsApi.Request("GET", "/v1/me/applications", this),
            new PagedResultOfApplicationDto
            {
                Items = Applications.ToList(),
                TotalCount = Applications.Count,
                PageNumber = 1,
                PageSize = 50,
                TotalPages = Applications.Count == 0 ? 0 : 1,
            });
    }

    private static UserPermissionDto Permission(ResourceType type, string key, AccessType access)
        => new() { ResourceType = type, ResourceKey = key, AccessType = access };

    private static string Jwt(string issuer, string audience, string email, string firstName, string lastName)
    {
        var token = new JwtSecurityToken(
            issuer,
            audience,
            [
                new Claim("sub", email),
                new Claim("email", email),
                new Claim("given_name", firstName),
                new Claim("family_name", lastName),
            ],
            notBefore: DateTime.UtcNow.AddMinutes(-1),
            expires: DateTime.UtcNow.AddHours(8),
            signingCredentials: new SigningCredentials(SigningKey, SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
