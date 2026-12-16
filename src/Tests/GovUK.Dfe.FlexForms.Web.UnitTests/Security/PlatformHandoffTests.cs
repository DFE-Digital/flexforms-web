using System.Security.Claims;
using GovUK.Dfe.CoreLibs.Security.Configurations;
using GovUK.Dfe.CoreLibs.Security.EntraSso;
using GovUK.Dfe.FlexForms.Api.Client.Security;
using GovUK.Dfe.FlexForms.Application.Admin;
using GovUK.Dfe.FlexForms.Web.Middleware;
using GovUK.Dfe.FlexForms.Web.Security;
using GovUK.Dfe.FlexForms.Web.Services;
using GovUK.Dfe.FlexForms.Web.Tenancy;
using GovUK.Dfe.FlexForms.Web.UnitTests.Telemetry;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Session;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace GovUK.Dfe.FlexForms.Web.UnitTests.Security;

public sealed class PlatformHandoffTests
{
    private static readonly Guid Tenant = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private const string Email = "sa@education.gov.uk";

    private readonly FakeSession _session = new("session-1");
    private readonly IAuthenticationService _auth = Substitute.For<IAuthenticationService>();
    private readonly ICacheManager _cache = Substitute.For<ICacheManager>();

    private DefaultHttpContext Context(ClaimsPrincipal? user = null, AuthenticationProperties? cookieProperties = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton(_auth);
        var context = new DefaultHttpContext { RequestServices = services.BuildServiceProvider() };
        context.Features.Set<ISessionFeature>(new SessionFeature { Session = _session });
        if (user is not null)
            context.User = user;
        _auth.AuthenticateAsync(context, Arg.Any<string?>())
            .Returns(cookieProperties is null
                ? AuthenticateResult.NoResult()
                : AuthenticateResult.Success(new AuthenticationTicket(user ?? new ClaimsPrincipal(), cookieProperties, "Cookies")));
        return context;
    }

    private PlatformHandoffSignInService SignIn(bool testAuthTenant = false)
    {
        var testOptions = Options.Create(new TestAuthenticationOptions { Enabled = testAuthTenant });
        return new PlatformHandoffSignInService(
            new TenantRequestContext { TenantId = Tenant },
            _cache,
            testOptions,
            Options.Create(new EntraSsoOptions()),
            NullLogger<PlatformHandoffSignInService>.Instance);
    }

    private static PlatformHandoffSession Session() =>
        new(Email, "Sam Admin", "ffh1.sealed", new DateTimeOffset(2026, 12, 15, 17, 0, 0, TimeSpan.Zero));

    [Fact]
    public async Task SignIn_ReplacesTheSession_WithAMarkedCookieBoundToThisTenant()
    {
        _session.SetString("Session:StartTime", "old");
        var context = Context();

        await SignIn().SignInAsync(context, Session());

        await _auth.Received(1).SignOutAsync(context, CookieAuthenticationDefaults.AuthenticationScheme, Arg.Any<AuthenticationProperties?>());
        Assert.Null(_session.GetString("Session:StartTime"));
        await _cache.Received(1).ClearLogoutFlagAsync(Email);
        await _cache.Received(1).ClearAllTokenCachesAsync(Email);
        await _auth.Received(1).SignInAsync(
            context,
            CookieAuthenticationDefaults.AuthenticationScheme,
            Arg.Is<ClaimsPrincipal>(p =>
                p.Identity!.AuthenticationType == PlatformHandoffDefaults.AuthenticationType
                && PlatformHandoffDefaults.IsHandoff(p)
                && p.FindFirstValue(ClaimTypes.Email) == Email
                && p.FindFirstValue(TenantSessionBindingMiddleware.TenantIdClaimType) == Tenant.ToString()
                && p.FindFirstValue(PlatformHandoffDefaults.ExpiresClaimType) == Session().ExpiresAtUtc.ToUnixTimeSeconds().ToString()),
            Arg.Is<AuthenticationProperties?>(props =>
                props!.GetTokenValue("id_token") == "ffh1.sealed"
                && props.ExpiresUtc == Session().ExpiresAtUtc
                && !props.IsPersistent));
        Assert.Null(_session.GetString("TestAuth:Token"));
    }

    [Fact]
    public async Task Strategy_ReadsTheAssertionAndItsExpiry_AndNeverRefreshes()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.Email, Email),
                new Claim(PlatformHandoffDefaults.MarkerClaimType, "true"),
                new Claim(PlatformHandoffDefaults.ExpiresClaimType, "1900000000")
            ],
            PlatformHandoffDefaults.AuthenticationType));
        var properties = new AuthenticationProperties();
        properties.StoreTokens([new AuthenticationToken { Name = "id_token", Value = "ffh1.sealed" }]);
        var context = Context(user, properties);
        var strategy = new PlatformHandoffAuthenticationStrategy();

        var token = await strategy.GetExternalIdpTokenAsync(context);

        Assert.Equal("ffh1.sealed", token.Value);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1900000000).UtcDateTime, token.ExpiryTime);
        Assert.False(await strategy.CanRefreshTokenAsync(context));
        Assert.False(await strategy.RefreshExternalIdpTokenAsync(context));
        Assert.Equal(Email, strategy.GetUserId(context));
        Assert.Equal(PlatformHandoffDefaults.AuthenticationType, strategy.SchemeName);
    }

    [Fact]
    public async Task Strategy_OnATestAuthTenant_ReadsTheAssertionFromTheSession()
    {
        _session.SetString("TestAuth:Token", "ffh1.from-session");
        _session.SetString(PlatformHandoffDefaults.SessionFlagKey, "true");

        var token = await new PlatformHandoffAuthenticationStrategy().GetExternalIdpTokenAsync(Context());

        Assert.Equal("ffh1.from-session", token.Value);
    }

    [Fact]
    public void Strategy_MissingExpiry_CountsAsExpired()
        => Assert.True(PlatformHandoffAuthenticationStrategy.ExpiresAt(new ClaimsPrincipal()) < DateTime.UtcNow);
}
