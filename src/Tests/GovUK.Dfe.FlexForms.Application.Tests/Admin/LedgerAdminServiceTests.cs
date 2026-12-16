using GovUK.Dfe.CoreLibs.Contracts.ExternalApplications.Models.Response;
using GovUK.Dfe.CoreLibs.Http.Models;
using GovUK.Dfe.FlexForms.Api.Client.Contracts;
using GovUK.Dfe.FlexForms.Application.Admin;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Task = System.Threading.Tasks.Task;

namespace GovUK.Dfe.FlexForms.Application.Tests.Admin;

public class LedgerAdminServiceTests
{
    private readonly IPlatformLedgerClient _client = Substitute.For<IPlatformLedgerClient>();
    private readonly LedgerAdminService _service;

    public LedgerAdminServiceTests()
    {
        _service = new LedgerAdminService(_client, NullLogger<LedgerAdminService>.Instance);
    }

    [Fact]
    public async Task GetOverviewAsync_DefaultsTo7d_AndPassesRefresh()
    {
        var dto = Overview("7d");
        _client.GetLedgerOverviewAsync("7d", true, null, null, Arg.Any<CancellationToken>()).Returns(dto);

        var result = await _service.GetOverviewAsync(null, refresh: true);

        Assert.True(result.IsSuccess);
        Assert.Same(dto, result.Data);
    }

    [Theory]
    [InlineData("24H", "24h")]
    [InlineData(" 30d ", "30d")]
    public async Task GetOverviewAsync_NormalisesRange(string input, string expected)
    {
        _client.GetLedgerOverviewAsync(expected, false, null, null, Arg.Any<CancellationToken>()).Returns(Overview(expected));

        var result = await _service.GetOverviewAsync(input, refresh: false);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task GetOverviewAsync_RejectsUnknownRange_WithoutCallingTheApi()
    {
        var result = await _service.GetOverviewAsync("1y", refresh: false);

        Assert.False(result.IsSuccess);
        Assert.Equal(400, result.StatusCode);
        Assert.Equal(LedgerMessages.InvalidRange, result.Error);
        await _client.DidNotReceiveWithAnyArgs().GetLedgerOverviewAsync(default, default, default, default, default);
    }

    [Fact]
    public async Task GetOverviewAsync_SendsACustomRangeInsteadOfTheFixedOne()
    {
        var dto = Overview("custom");
        _client.GetLedgerOverviewAsync(null, false, new DateTime(2026, 1, 1), new DateTime(2026, 3, 31), Arg.Any<CancellationToken>())
            .Returns(dto);

        var result = await _service.GetOverviewAsync("7d", refresh: false, new DateOnly(2026, 1, 1), new DateOnly(2026, 3, 31));

        Assert.Same(dto, result.Data);
    }

    [Fact]
    public async Task GetOverviewAsync_ShowsTheApiMessageForABadCustomRange()
    {
        _client.GetLedgerOverviewAsync(null, false, Arg.Any<DateTime?>(), Arg.Any<DateTime?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new ExternalApplicationsException<ExceptionResponse>(
                "Bad request", 400, null, null,
                new ExceptionResponse { Message = "A custom range can be at most 366 days." }, null));

        var result = await _service.GetOverviewAsync(null, refresh: false, new DateOnly(2024, 1, 1), new DateOnly(2026, 1, 1));

        Assert.Equal(400, result.StatusCode);
        Assert.Equal("A custom range can be at most 366 days.", result.Error);
    }

    [Fact]
    public async Task GetTenantsAsync_KeepsTheApiForbiddenStatusAndMessage()
    {
        _client.GetLedgerTenantsAsync(false, Arg.Any<CancellationToken>())
            .ThrowsAsync(new ExternalApplicationsException<ExceptionResponse>(
                "Forbidden", 403, null, null,
                new ExceptionResponse { Message = "Only interactive SuperAdmin users can view the Ledger." }, null));

        var result = await _service.GetTenantsAsync(refresh: false);

        Assert.Equal(403, result.StatusCode);
        Assert.Equal("Only interactive SuperAdmin users can view the Ledger.", result.Error);
    }

    [Fact]
    public async Task GetTenantAsync_ReportsNotFound()
    {
        var id = Guid.NewGuid();
        _client.GetLedgerTenantDetailAsync(id, false, Arg.Any<CancellationToken>())
            .ThrowsAsync(new ExternalApplicationsException("Not found", 404, null, null, null));

        var result = await _service.GetTenantAsync(id, refresh: false);

        Assert.Equal(404, result.StatusCode);
        Assert.Equal(LedgerMessages.TenantFailed + " (HTTP 404)", result.Error);
    }

    [Fact]
    public async Task GetHealthAsync_MapsUnexpectedFailuresTo502WithFallbackCopy()
    {
        _client.GetLedgerPlatformHealthAsync(true, Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("boom"));

        var result = await _service.GetHealthAsync(refresh: true);

        Assert.Equal(502, result.StatusCode);
        Assert.Equal(LedgerMessages.HealthFailed, result.Error);
    }

    [Fact]
    public async Task Cancellation_IsNotTurnedIntoAnError()
    {
        _client.GetLedgerTenantsAsync(false, Arg.Any<CancellationToken>()).ThrowsAsync(new OperationCanceledException());

        await Assert.ThrowsAsync<OperationCanceledException>(() => _service.GetTenantsAsync(refresh: false));
    }

    [Theory]
    [InlineData(null, "24h")]
    [InlineData(" 1H ", "1h")]
    [InlineData("7d", "7d")]
    public async Task GetExceptionsAsync_NormalisesTheRange(string? input, string expected)
    {
        _client.GetLedgerExceptionsAsync(expected, false, Arg.Any<CancellationToken>())
            .Returns(new LedgerExceptionsDto(DateTimeOffset.UtcNow, expected, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, [], 0, [], [], []));

        var result = await _service.GetExceptionsAsync(input, refresh: false);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task GetExceptionsAsync_RejectsUnknownRange_WithoutCallingTheApi()
    {
        var result = await _service.GetExceptionsAsync("30d", refresh: false);

        Assert.Equal(400, result.StatusCode);
        Assert.Equal(LedgerMessages.InvalidExceptionRange, result.Error);
        await _client.DidNotReceiveWithAnyArgs().GetLedgerExceptionsAsync(default, default, default);
    }

    [Fact]
    public async Task GetMessagingAsync_MapsFailuresToItsOwnCopy()
    {
        _client.GetLedgerMessagingAsync(true, Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("boom"));

        var result = await _service.GetMessagingAsync(refresh: true);

        Assert.Equal(502, result.StatusCode);
        Assert.Equal(LedgerMessages.MessagingFailed, result.Error);
    }

    [Fact]
    public async Task GetTenantExportAsync_PassesTheTenantAndRefresh()
    {
        var id = Guid.NewGuid();
        var dto = new LedgerTenantExportDto(id, DateTimeOffset.UtcNow, null!, null, null, null, null, []);
        _client.GetLedgerTenantReportingExportAsync(id, true, Arg.Any<CancellationToken>()).Returns(dto);

        var result = await _service.GetTenantExportAsync(id, refresh: true);

        Assert.Same(dto, result.Data);
    }

    [Fact]
    public async Task GetConfigChangesAsync_SendsDaysAsMidnightDates()
    {
        var tenant = Guid.NewGuid();
        var dto = new LedgerConfigChangesDto(DateTimeOffset.UtcNow, [], false);
        _client.GetLedgerConfigChangesAsync(tenant, new DateTime(2026, 3, 1), new DateTime(2026, 3, 31), 100, Arg.Any<CancellationToken>()).Returns(dto);

        var result = await _service.GetConfigChangesAsync(tenant, new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31), 100);

        Assert.Same(dto, result.Data);
    }

    private static LedgerOverviewDto Overview(string range) =>
        new(range, DateTimeOffset.UtcNow, 1, 2, 1, 1, 1, 3, 1, 2, 0, [], []);
}
