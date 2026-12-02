using GovUK.Dfe.CoreLibs.Contracts.ExternalApplications.Models.Response;
using GovUK.Dfe.FlexForms.Api.Client.Contracts;
using GovUK.Dfe.FlexForms.Infrastructure.Services;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Task = System.Threading.Tasks.Task;

namespace GovUK.Dfe.FlexForms.Infrastructure.UnitTests.Services;

public class ContributorServiceTests
{
    private static readonly Guid ApplicationId = Guid.Parse("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa");

    private readonly IApplicationsClient _applications = Substitute.For<IApplicationsClient>();
    private readonly ContributorService _service;

    public ContributorServiceTests()
    {
        _service = new ContributorService(_applications, NullLogger<ContributorService>.Instance);
    }

    [Fact]
    public async Task TryGetApplicationContributorsAsync_ReturnsContributors_WhenCallSucceeds()
    {
        _applications.GetContributorsAsync(ApplicationId, true, Arg.Any<CancellationToken>())
            .Returns([new UserDto { Name = "Ann", Email = "ann@example.test" }]);

        var result = await _service.TryGetApplicationContributorsAsync(ApplicationId);

        Assert.NotNull(result);
        Assert.Equal("Ann", Assert.Single(result).Name);
    }

    [Fact]
    public async Task TryGetApplicationContributorsAsync_ReturnsEmptyList_WhenApplicationHasNoContributors()
    {
        _applications.GetContributorsAsync(ApplicationId, true, Arg.Any<CancellationToken>())
            .Returns([]);

        var result = await _service.TryGetApplicationContributorsAsync(ApplicationId);

        Assert.NotNull(result);
        Assert.Empty(result);
    }

    [Fact]
    public async Task TryGetApplicationContributorsAsync_ReturnsNull_WhenCallFails()
    {
        _applications.GetContributorsAsync(ApplicationId, true, Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("timeout"));

        var result = await _service.TryGetApplicationContributorsAsync(ApplicationId);

        Assert.Null(result);
    }

    [Fact]
    public async Task TryGetApplicationContributorsAsync_Rethrows_WhenClientAborted()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        _applications.GetContributorsAsync(ApplicationId, true, Arg.Any<CancellationToken>())
            .ThrowsAsync(new OperationCanceledException(cts.Token));

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => _service.TryGetApplicationContributorsAsync(ApplicationId, cts.Token));
    }

    [Fact]
    public async Task GetApplicationContributorsAsync_StillReturnsEmptyList_WhenCallFails()
    {
        _applications.GetContributorsAsync(ApplicationId, true, Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("timeout"));

        var result = await _service.GetApplicationContributorsAsync(ApplicationId);

        Assert.Empty(result);
    }
}
