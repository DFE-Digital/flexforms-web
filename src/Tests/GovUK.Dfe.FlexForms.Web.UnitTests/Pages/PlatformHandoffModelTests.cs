using GovUK.Dfe.FlexForms.Application.Admin;
using GovUK.Dfe.FlexForms.Web.Pages;
using GovUK.Dfe.FlexForms.Web.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using NSubstitute;

namespace GovUK.Dfe.FlexForms.Web.UnitTests.Pages;

public class PlatformHandoffModelTests
{
    private readonly IPlatformHandoff _handoff = Substitute.For<IPlatformHandoff>();
    private readonly IPlatformHandoffSignIn _signIn = Substitute.For<IPlatformHandoffSignIn>();

    private PlatformHandoffModel Model(string host = "visits.example")
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Host = new HostString(host);
        return new PlatformHandoffModel(_handoff, _signIn)
        {
            PageContext = new PageContext { HttpContext = httpContext },
            TempData = new TempDataDictionary(httpContext, Substitute.For<ITempDataProvider>())
        };
    }

    [Fact]
    public async Task OnGetAsync_ValidCode_SignsInAndOpensAdmin()
    {
        var session = new PlatformHandoffSession("sa@education.gov.uk", "Sam", "ffh1.x", DateTimeOffset.UtcNow.AddHours(1));
        _handoff.RedeemAsync("code", "visits.example:7020", Arg.Any<CancellationToken>())
            .Returns(LedgerSection<PlatformHandoffSession>.Ok(session));
        var model = Model("visits.example:7020");

        var result = Assert.IsType<LocalRedirectResult>(await model.OnGetAsync("code", false, CancellationToken.None));

        Assert.Equal("/admin", result.Url);
        await _signIn.Received(1).SignInAsync(model.HttpContext, session);
        Assert.Equal("no-referrer", model.Response.Headers["Referrer-Policy"].ToString());
    }

    [Fact]
    public async Task OnGetAsync_RefusedCode_ShowsTheReason_AndDoesNotSignIn()
    {
        _handoff.RedeemAsync("used", "visits.example", Arg.Any<CancellationToken>())
            .Returns(LedgerSection<PlatformHandoffSession>.Failed(400, "This sign-in link is invalid."));
        var model = Model();

        Assert.IsType<PageResult>(await model.OnGetAsync("used", false, CancellationToken.None));

        Assert.Equal("This sign-in link is invalid.", model.ErrorMessage);
        Assert.Equal(400, model.Response.StatusCode);
        await _signIn.DidNotReceiveWithAnyArgs().SignInAsync(default!, default!);
    }

    [Fact]
    public async Task OnGetAsync_NoCode_ShowsSignedOutOrTheLedgerError()
    {
        var signedOut = Model();
        Assert.IsType<PageResult>(await signedOut.OnGetAsync(null, true, CancellationToken.None));
        Assert.True(signedOut.SignedOut);

        var failed = Model();
        failed.TempData[PlatformHandoffModel.ErrorTempDataKey] = "Could not open this tenant.";
        Assert.IsType<PageResult>(await failed.OnGetAsync(null, false, CancellationToken.None));
        Assert.Equal("Could not open this tenant.", failed.ErrorMessage);
        await _handoff.DidNotReceiveWithAnyArgs().RedeemAsync(default, default!, default);
    }
}
