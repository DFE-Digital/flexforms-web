using GovUK.Dfe.CoreLibs.Contracts.ExternalApplications.Models.Response;
using GovUK.Dfe.FlexForms.Application.Admin;
using GovUK.Dfe.FlexForms.Web.Pages.Admin;
using GovUK.Dfe.FlexForms.Web.Pages;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using NSubstitute;

namespace GovUK.Dfe.FlexForms.Web.UnitTests.Pages.Admin;

public class LedgerModelTests
{
    private readonly ILedgerAdmin _ledger = Substitute.For<ILedgerAdmin>();
    private readonly IPlatformHandoff _handoff = Substitute.For<IPlatformHandoff>();

    [Fact]
    public async Task OnGetTenantsAsync_ReturnsTheDtoAsJson()
    {
        var dto = new LedgerTenantsDto(DateTimeOffset.UtcNow, []);
        _ledger.GetTenantsAsync(true, Arg.Any<CancellationToken>()).Returns(LedgerSection<LedgerTenantsDto>.Ok(dto));

        var result = Assert.IsType<JsonResult>(await new LedgerModel(_ledger, _handoff).OnGetTenantsAsync(true, CancellationToken.None));

        Assert.Same(dto, result.Value);
        Assert.Null(result.StatusCode);
    }

    [Fact]
    public async Task OnGetOverviewAsync_ReturnsTheSectionErrorWithItsStatus()
    {
        _ledger.GetOverviewAsync("1y", false, null, null, Arg.Any<CancellationToken>())
            .Returns(LedgerSection<LedgerOverviewDto>.Failed(400, LedgerMessages.InvalidRange));

        var result = Assert.IsType<JsonResult>(await new LedgerModel(_ledger, _handoff).OnGetOverviewAsync("1y", false, null, null, CancellationToken.None));

        Assert.Equal(400, result.StatusCode);
        Assert.Equal(LedgerMessages.InvalidRange, result.Value!.GetType().GetProperty("error")!.GetValue(result.Value));
    }

    [Fact]
    public async Task OnGetOverviewAsync_PassesACustomRange()
    {
        var from = new DateOnly(2026, 1, 1);
        var to = new DateOnly(2026, 2, 1);
        _ledger.GetOverviewAsync(null, true, from, to, Arg.Any<CancellationToken>())
            .Returns(LedgerSection<LedgerOverviewDto>.Failed(400, "nope"));

        var result = Assert.IsType<JsonResult>(await new LedgerModel(_ledger, _handoff).OnGetOverviewAsync(null, true, "2026-01-01", "2026-02-01", CancellationToken.None));

        Assert.Equal(400, result.StatusCode);
        await _ledger.Received(1).GetOverviewAsync(null, true, from, to, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("01/02/2026", null)]
    [InlineData("2026-01-01", "2026-13-01")]
    [InlineData("yesterday", "2026-01-01")]
    public async Task OnGetOverviewAsync_RejectsDatesThatAreNotIsoDays(string? from, string? to)
    {
        var result = Assert.IsType<JsonResult>(await new LedgerModel(_ledger, _handoff).OnGetOverviewAsync(null, false, from, to, CancellationToken.None));

        Assert.Equal(400, result.StatusCode);
        Assert.Equal(LedgerMessages.InvalidDates, result.Value!.GetType().GetProperty("error")!.GetValue(result.Value));
        await _ledger.DidNotReceiveWithAnyArgs().GetOverviewAsync(default, default, default, default, default);
    }

    [Fact]
    public async Task OnGetTenantAsync_PassesTheIdAndRefresh()
    {
        var id = Guid.NewGuid();
        _ledger.GetTenantAsync(id, true, Arg.Any<CancellationToken>())
            .Returns(LedgerSection<LedgerTenantDetailDto>.Failed(404, LedgerMessages.TenantFailed));

        var result = Assert.IsType<JsonResult>(await new LedgerModel(_ledger, _handoff).OnGetTenantAsync(id, true, CancellationToken.None));

        Assert.Equal(404, result.StatusCode);
        await _ledger.Received(1).GetTenantAsync(id, true, Arg.Any<CancellationToken>());
    }

    private LedgerModel ModelOn(string scheme, string host)
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Scheme = scheme;
        httpContext.Request.Host = new HostString(host);
        return new LedgerModel(_ledger, _handoff)
        {
            PageContext = new PageContext { HttpContext = httpContext },
            TempData = new TempDataDictionary(httpContext, Substitute.For<ITempDataProvider>())
        };
    }

    [Fact]
    public async Task OnGetExceptionsAsync_ReturnsTheSectionErrorWithItsStatus()
    {
        _ledger.GetExceptionsAsync("30d", false, Arg.Any<CancellationToken>())
            .Returns(LedgerSection<LedgerExceptionsDto>.Failed(400, LedgerMessages.InvalidExceptionRange));

        var result = Assert.IsType<JsonResult>(await new LedgerModel(_ledger, _handoff).OnGetExceptionsAsync("30d", false, CancellationToken.None));

        Assert.Equal(400, result.StatusCode);
    }

    [Fact]
    public async Task OnGetConfigChangesAsync_PassesTheFilters()
    {
        var tenant = Guid.NewGuid();
        var from = new DateOnly(2026, 1, 1);
        var dto = new LedgerConfigChangesDto(DateTimeOffset.UtcNow, [], false);
        _ledger.GetConfigChangesAsync(tenant, from, null, 50, Arg.Any<CancellationToken>())
            .Returns(LedgerSection<LedgerConfigChangesDto>.Ok(dto));

        var result = Assert.IsType<JsonResult>(await new LedgerModel(_ledger, _handoff).OnGetConfigChangesAsync(tenant, "2026-01-01", null, 50, CancellationToken.None));

        Assert.Same(dto, result.Value);
    }

    [Theory]
    [InlineData("https", "transfers.dev-flexforms.example", "visits.dev-flexforms.example", "https://visits.dev-flexforms.example/platform-handoff?code=a%2Bb")]
    [InlineData("https", "localhost:7020", "visits.localhost", "https://visits.localhost:7020/platform-handoff?code=a%2Bb")]
    [InlineData("https", "localhost:7020", "visits.localhost:7100", "https://visits.localhost:7100/platform-handoff?code=a%2Bb")]
    public async Task OnPostHandoffAsync_SendsTheTabToTheTenantsLandingPage(string scheme, string currentHost, string hostname, string expected)
    {
        var id = Guid.NewGuid();
        _handoff.CreateAsync(id, Arg.Any<CancellationToken>())
            .Returns(LedgerSection<PlatformHandoffTicket>.Ok(new PlatformHandoffTicket("a+b", hostname)));

        var result = Assert.IsType<RedirectResult>(await ModelOn(scheme, currentHost).OnPostHandoffAsync(id, CancellationToken.None));

        Assert.Equal(expected, result.Url);
    }

    [Fact]
    public async Task OnPostHandoffAsync_Failure_ShowsTheErrorOnThisHost()
    {
        var id = Guid.NewGuid();
        _handoff.CreateAsync(id, Arg.Any<CancellationToken>())
            .Returns(LedgerSection<PlatformHandoffTicket>.Failed(403, "Only SuperAdmins."));
        var model = ModelOn("https", "transfers.example");

        var result = Assert.IsType<LocalRedirectResult>(await model.OnPostHandoffAsync(id, CancellationToken.None));

        Assert.Equal("/platform-handoff", result.Url);
        Assert.Equal("Only SuperAdmins.", model.TempData[PlatformHandoffModel.ErrorTempDataKey]);
    }
}
