using GovUK.Dfe.FlexForms.Api.Client.Contracts;
using GovUK.Dfe.FlexForms.Application.Admin;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Task = System.Threading.Tasks.Task;

namespace GovUK.Dfe.FlexForms.Application.Tests.Admin;

public class PlatformHandoffServiceTests
{
    private readonly IPlatformLedgerClient _ledger = Substitute.For<IPlatformLedgerClient>();
    private readonly ITokensClient _tokens = Substitute.For<ITokensClient>();
    private readonly PlatformHandoffService _service;

    public PlatformHandoffServiceTests()
    {
        _service = new PlatformHandoffService(_ledger, _tokens, NullLogger<PlatformHandoffService>.Instance);
    }

    [Fact]
    public async Task CreateAsync_ReturnsTheCodeAndHostname()
    {
        var id = Guid.NewGuid();
        _ledger.CreateLedgerTenantHandoffAsync(id, Arg.Any<CancellationToken>())
            .Returns(new Dictionary<string, string> { ["code"] = "abc", ["hostname"] = "visits.dev-flexforms.example", ["expiresAtUtc"] = "x" });

        var result = await _service.CreateAsync(id);

        Assert.True(result.IsSuccess);
        Assert.Equal(new PlatformHandoffTicket("abc", "visits.dev-flexforms.example"), result.Data);
    }

    [Theory]
    [InlineData("evil.example/path")]
    [InlineData("user@evil.example")]
    [InlineData("evil.example?x=1")]
    [InlineData("evil.example#x")]
    [InlineData("//evil.example")]
    [InlineData("")]
    public async Task CreateAsync_RefusesAHostnameThatCouldRedirectElsewhere(string hostname)
    {
        var id = Guid.NewGuid();
        _ledger.CreateLedgerTenantHandoffAsync(id, Arg.Any<CancellationToken>())
            .Returns(new Dictionary<string, string> { ["code"] = "abc", ["hostname"] = hostname });

        var result = await _service.CreateAsync(id);

        Assert.False(result.IsSuccess);
        Assert.Equal(400, result.StatusCode);
    }

    [Theory]
    [InlineData("visits.dev-flexforms.example", true)]
    [InlineData("localhost:7020", true)]
    [InlineData("127.0.0.1", true)]
    [InlineData("a b", false)]
    [InlineData("evil.example\\x", false)]
    public void IsSafeHostname(string hostname, bool expected)
        => Assert.Equal(expected, PlatformHandoffService.IsSafeHostname(hostname));

    [Fact]
    public async Task CreateAsync_ReportsAForbiddenAsForbidden()
    {
        var id = Guid.NewGuid();
        _ledger.CreateLedgerTenantHandoffAsync(id, Arg.Any<CancellationToken>())
            .ThrowsAsync(new ExternalApplicationsException("Forbidden", 403, null, null, null));

        var result = await _service.CreateAsync(id);

        Assert.Equal(403, result.StatusCode);
    }

    [Fact]
    public async Task RedeemAsync_SendsTheCodeAndHost_AndReturnsTheSession()
    {
        _tokens.RedeemPlatformHandoffAsync(
                Arg.Is<IDictionary<string, string>>(d => d["code"] == "abc" && d["hostname"] == "visits.example:7020"),
                Arg.Any<CancellationToken>())
            .Returns(new Dictionary<string, string>
            {
                ["email"] = "sa@education.gov.uk",
                ["name"] = "Sam Admin",
                ["assertion"] = "ffh1.sealed",
                ["expiresAtUtc"] = "2026-12-15T17:00:00.0000000+00:00"
            });

        var result = await _service.RedeemAsync(" abc ", "visits.example:7020");

        Assert.True(result.IsSuccess);
        Assert.Equal("sa@education.gov.uk", result.Data!.Email);
        Assert.Equal("Sam Admin", result.Data.Name);
        Assert.Equal("ffh1.sealed", result.Data.Assertion);
        Assert.Equal(new DateTimeOffset(2026, 12, 15, 17, 0, 0, TimeSpan.Zero), result.Data.ExpiresAtUtc);
    }

    [Fact]
    public async Task RedeemAsync_WithoutACode_DoesNotCallTheApi()
    {
        var result = await _service.RedeemAsync(null, "visits.example");

        Assert.Equal(PlatformHandoffMessages.MissingCode, result.Error);
        await _tokens.DidNotReceiveWithAnyArgs().RedeemPlatformHandoffAsync(default!, default);
    }

    [Fact]
    public async Task RedeemAsync_ApiRefusal_IsAnError()
    {
        _tokens.RedeemPlatformHandoffAsync(Arg.Any<IDictionary<string, string>>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new ExternalApplicationsException("Bad Request", 400, null, null, null));

        var result = await _service.RedeemAsync("abc", "visits.example");

        Assert.False(result.IsSuccess);
        Assert.Equal(400, result.StatusCode);
        Assert.StartsWith(PlatformHandoffMessages.RedeemFailed, result.Error);
    }

    [Fact]
    public async Task RedeemAsync_IncompleteResponse_IsAnError()
    {
        _tokens.RedeemPlatformHandoffAsync(Arg.Any<IDictionary<string, string>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<string, string> { ["email"] = "sa@education.gov.uk" });

        var result = await _service.RedeemAsync("abc", "visits.example");

        Assert.Equal(502, result.StatusCode);
    }
}
