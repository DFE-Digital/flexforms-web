using GovUK.Dfe.CoreLibs.Contracts.ExternalApplications.Models.Response;
using GovUK.Dfe.FlexForms.Api.Client.Contracts;
using GovUK.Dfe.FlexForms.Application.Admin;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Task = System.Threading.Tasks.Task;

namespace GovUK.Dfe.FlexForms.Application.Tests.Admin;

public class LedgerMaintenanceServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);
    private readonly IPlatformLedgerClient _client = Substitute.For<IPlatformLedgerClient>();
    private readonly LedgerAdminService _service;

    public LedgerMaintenanceServiceTests()
    {
        _service = new LedgerAdminService(_client, NullLogger<LedgerAdminService>.Instance);
    }

    [Fact]
    public async Task Dead_letters_need_a_topic_and_subscription_and_are_trimmed()
    {
        var missing = await _service.GetDeadLettersAsync(" ", "sub", null);
        Assert.Equal(400, missing.StatusCode);
        await _client.DidNotReceiveWithAnyArgs().GetLedgerDeadLettersAsync(default, default, default, default);

        var dto = new LedgerDeadLettersDto(Now, "t", "s", new LedgerSourceStateDto("Service Bus", "Ok", null), 1, []);
        _client.GetLedgerDeadLettersAsync("t", "s", 10, Arg.Any<CancellationToken>()).Returns(dto);
        var result = await _service.GetDeadLettersAsync(" t ", " s ", 10);
        Assert.Same(dto, result.Data);
    }

    [Fact]
    public async Task Tenant_errors_validate_and_normalise_the_range()
    {
        Assert.Equal(400, (await _service.GetTenantErrorsAsync("30d", false)).StatusCode);

        var dto = new LedgerTenantErrorsDto(Now, "7d", [], [], [], 0);
        _client.GetLedgerTenantErrorsAsync("7d", true, Arg.Any<CancellationToken>()).Returns(dto);
        Assert.Same(dto, (await _service.GetTenantErrorsAsync(" 7D ", true)).Data);
    }

    [Fact]
    public async Task A_failed_maintenance_read_returns_its_own_message()
    {
        _client.GetLedgerExpiriesAsync(Arg.Any<bool?>(), Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("down"));
        var result = await _service.GetExpiriesAsync(false);
        Assert.False(result.IsSuccess);
        Assert.Equal(502, result.StatusCode);
    }

    [Fact]
    public void Versions_flag_contracts_drift_between_web_and_the_api()
    {
        var health = new LedgerPlatformHealthDto(Now, "Development", "2.21.0", "Database", null, 2, [], "2.0.9");
        var services = new LedgerServicesDto(Now,
        [
            new LedgerServiceDto("prism", "Prism", null, "Pass", null, 10, 200, "1.4.0", Now, null),
            new LedgerServiceDto("clamav", "ClamAV API", null, "Pass", null, 10, 200, null, Now, null),
            new LedgerServiceDto("redis", "Redis", null, "Pass", null, 1, null, null, Now, null),
        ], new LedgerSourceStateDto("Application Insights", "Ok", null));

        var view = LedgerVersions.Build(health, services, "3.1.0", "0.0.65", "2.0.10");

        Assert.True(view.Drift);
        Assert.Equal("Warn", view.Rows.Single(r => r.Component == "Contracts in Web").Status);
        Assert.Equal("Warn", view.Rows.Single(r => r.Component == "Contracts in API").Status);
        Assert.Equal("Pass", view.Rows.Single(r => r.Component == "Prism").Status);
        Assert.Equal("Unknown", view.Rows.Single(r => r.Component == "ClamAV API").Status);
        Assert.DoesNotContain(view.Rows, r => r.Component == "Redis");

        var same = LedgerVersions.Build(health with { ContractsVersion = "2.0.10" }, services, "3.1.0", "0.0.65", "2.0.10");
        Assert.False(same.Drift);
    }

    [Theory]
    [InlineData("1.2.0", "1.3.0", true)]
    [InlineData("1.3.0", "1.3.0", false)]
    [InlineData("0.0.65", "2.21.0", false)] // different series: no verdict
    [InlineData("not-a-version", "1.0.0", false)]
    public void Client_is_older_only_within_the_same_series(string client, string api, bool older) =>
        Assert.Equal(older, LedgerVersions.IsOlder(client, api));

    [Fact]
    public async Task Versions_fail_when_the_api_health_cannot_be_read()
    {
        _client.GetLedgerPlatformHealthAsync(Arg.Any<bool?>(), Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("down"));
        _client.GetLedgerServicesAsync(Arg.Any<bool?>(), Arg.Any<CancellationToken>()).Returns((LedgerServicesDto)null!);

        var result = await _service.GetVersionsAsync(false);
        Assert.False(result.IsSuccess);
        Assert.Equal(LedgerMessages.VersionsFailed, result.Error);
    }

    [Fact]
    public async Task Monitoring_targets_pass_through_and_a_failure_has_its_own_message()
    {
        var dto = new LedgerMonitoringTargetsDto([], null, [], [], "https://portal.azure.com");
        _client.GetLedgerMonitoringTargetsAsync(Arg.Any<CancellationToken>()).Returns(dto);
        Assert.Same(dto, (await _service.GetMonitoringTargetsAsync()).Data);

        _client.GetLedgerMonitoringTargetsAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("down"));
        var failed = await _service.GetMonitoringTargetsAsync();
        Assert.Equal(LedgerMessages.TargetsFailed, failed.Error);
    }
}
