using GovUK.Dfe.CoreLibs.Contracts.ExternalApplications.Models.Response;
using GovUK.Dfe.FlexForms.Application.Admin;
using GovUK.Dfe.FlexForms.Web.Pages.Admin;
using Microsoft.AspNetCore.Mvc;
using NSubstitute;

namespace GovUK.Dfe.FlexForms.Web.UnitTests.Pages.Admin;

public class LedgerModelTests
{
    private readonly ILedgerAdmin _ledger = Substitute.For<ILedgerAdmin>();

    [Fact]
    public async Task OnGetTenantsAsync_ReturnsTheDtoAsJson()
    {
        var dto = new LedgerTenantsDto(DateTimeOffset.UtcNow, []);
        _ledger.GetTenantsAsync(true, Arg.Any<CancellationToken>()).Returns(LedgerSection<LedgerTenantsDto>.Ok(dto));

        var result = Assert.IsType<JsonResult>(await new LedgerModel(_ledger).OnGetTenantsAsync(true, CancellationToken.None));

        Assert.Same(dto, result.Value);
        Assert.Null(result.StatusCode);
    }

    [Fact]
    public async Task OnGetOverviewAsync_ReturnsTheSectionErrorWithItsStatus()
    {
        _ledger.GetOverviewAsync("1y", false, null, null, Arg.Any<CancellationToken>())
            .Returns(LedgerSection<LedgerOverviewDto>.Failed(400, LedgerMessages.InvalidRange));

        var result = Assert.IsType<JsonResult>(await new LedgerModel(_ledger).OnGetOverviewAsync("1y", false, null, null, CancellationToken.None));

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

        var result = Assert.IsType<JsonResult>(await new LedgerModel(_ledger).OnGetOverviewAsync(null, true, from, to, CancellationToken.None));

        Assert.Equal(400, result.StatusCode);
        await _ledger.Received(1).GetOverviewAsync(null, true, from, to, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task OnGetTenantAsync_PassesTheIdAndRefresh()
    {
        var id = Guid.NewGuid();
        _ledger.GetTenantAsync(id, true, Arg.Any<CancellationToken>())
            .Returns(LedgerSection<LedgerTenantDetailDto>.Failed(404, LedgerMessages.TenantFailed));

        var result = Assert.IsType<JsonResult>(await new LedgerModel(_ledger).OnGetTenantAsync(id, true, CancellationToken.None));

        Assert.Equal(404, result.StatusCode);
        await _ledger.Received(1).GetTenantAsync(id, true, Arg.Any<CancellationToken>());
    }
}
