using System.Collections.ObjectModel;
using System.Reflection;
using GovUK.Dfe.CoreLibs.Contracts.ExternalApplications.Models.Request;
using GovUK.Dfe.CoreLibs.Contracts.ExternalApplications.Models.Response;
using GovUK.Dfe.FlexForms.Api.Client.Contracts;
using GovUK.Dfe.FlexForms.Application.Interfaces;
using GovUK.Dfe.FlexForms.Web.Constants;
using GovUK.Dfe.FlexForms.Web.Controllers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace GovUK.Dfe.FlexForms.Web.UnitTests.Controllers;

/// <summary>
/// The endpoints notifications.js and the Notifications page call: each passes the request to the API, and turns
/// the API refusing it into the same status with a message the page can show.
/// </summary>
public class NotificationsControllerTests
{
    private static readonly Dictionary<string, IEnumerable<string>> NoHeaders = new();

    private readonly INotificationsClient _client = Substitute.For<INotificationsClient>();
    private readonly IRequestAppConfiguration _configuration = Substitute.For<IRequestAppConfiguration>();
    private readonly NotificationsController _controller;

    public NotificationsControllerTests()
    {
        _configuration["ApplicationName"].Returns("Transfers");
        _controller = new NotificationsController(_client, _configuration);
    }

    private static ExternalApplicationsException ApiError(int status) =>
        new($"API said {status}", status, "", NoHeaders, null);

    [Fact]
    public async Task GetUnread_ShouldReturnTheUsersUnreadNotifications_WithoutFilteringByContext()
    {
        var unread = new ObservableCollection<NotificationDto> { new() { Id = "n1", Message = "Saved" } };
        _client.GetUnreadNotificationsAsync(null, null, Arg.Any<CancellationToken>()).Returns(unread);

        var result = Assert.IsType<OkObjectResult>(await _controller.GetUnreadAsync(CancellationToken.None));

        Assert.Same(unread, result.Value);
        await _client.Received(1).GetUnreadNotificationsAsync(null, null, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetAll_ShouldReturnAllTheUsersNotifications()
    {
        var all = new ObservableCollection<NotificationDto> { new() { Id = "n1" }, new() { Id = "n2" } };
        _client.GetAllNotificationsAsync(null, null, Arg.Any<CancellationToken>()).Returns(all);

        var result = Assert.IsType<OkObjectResult>(await _controller.GetAllAsync(CancellationToken.None));

        Assert.Same(all, result.Value);
    }

    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    public async Task Reading_ShouldPassOnTheApiRefusingIt_WithTheApisMessage(int status)
    {
        var error = ApiError(status);
        _client.GetUnreadNotificationsAsync(null, null, Arg.Any<CancellationToken>()).ThrowsAsync(error);

        var result = Assert.IsType<ObjectResult>(await _controller.GetUnreadAsync(CancellationToken.None));

        Assert.Equal(status, result.StatusCode);
        Assert.Equal(error.Message, MessageOf(result));
    }

    [Fact]
    public async Task Reading_ShouldLetOtherApiErrorsThrough()
    {
        _client.GetAllNotificationsAsync(null, null, Arg.Any<CancellationToken>()).ThrowsAsync(ApiError(500));

        var error = await Assert.ThrowsAsync<ExternalApplicationsException>(() => _controller.GetAllAsync(CancellationToken.None));
        Assert.Equal(500, error.StatusCode);
    }

    public static TheoryData<string, string> Changes() => new()
    {
        { "read", ApplicationAccessMessages.NoNotificationWritePermission },
        { "read-all", ApplicationAccessMessages.NoNotificationWritePermission },
        { "remove", ApplicationAccessMessages.NoNotificationDeletePermission },
        { "clear", ApplicationAccessMessages.NoNotificationDeletePermission },
    };

    [Theory]
    [MemberData(nameof(Changes))]
    public async Task AChange_ShouldReturnOk_WhenTheApiMakesIt(string change, string _)
    {
        Stub(change).Returns(true);

        Assert.IsType<OkResult>(await Send(change));
        await Received(change);
    }

    [Theory]
    [MemberData(nameof(Changes))]
    public async Task AChange_ShouldBeAServerError_WhenTheApiDoesNotMakeIt(string change, string _)
    {
        Stub(change).Returns(false);

        var result = Assert.IsType<ObjectResult>(await Send(change));

        Assert.Equal(500, result.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Changes))]
    public async Task AChange_ShouldExplainItIsNotAllowed_WhenTheApiRefusesIt(string change, string message)
    {
        foreach (var status in new[] { 401, 403 })
        {
            Stub(change).ThrowsAsync(ApiError(status));

            var result = Assert.IsType<ObjectResult>(await Send(change));

            Assert.Equal(status, result.StatusCode);
            Assert.Equal(message, MessageOf(result));
        }
    }

    [Theory]
    [MemberData(nameof(Changes))]
    public async Task AChange_ShouldLetOtherApiErrorsThrough(string change, string _)
    {
        Stub(change).ThrowsAsync(ApiError(404));

        await Assert.ThrowsAsync<ExternalApplicationsException>(() => Send(change));
    }

    [Fact]
    public async Task Create_ShouldScopeTheNotificationToTheApplication_AndReturnWhatTheApiCreated()
    {
        var created = new NotificationDto { Id = "n1" };
        _client.CreateNotificationAsync(Arg.Any<AddNotificationRequest>(), Arg.Any<CancellationToken>()).Returns(created);
        var request = new AddNotificationRequest { Message = "Uploaded", Context = " file-upload|f1 " };

        var result = Assert.IsType<OkObjectResult>(await _controller.CreateAsync(request, CancellationToken.None));

        Assert.Same(created, result.Value);
        await _client.Received(1).CreateNotificationAsync(
            Arg.Is<AddNotificationRequest>(sent => sent.Context == "Transfers|file-upload|f1" && sent.Message == "Uploaded"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Create_ShouldUseTheTenantName_WhenThereIsNoApplicationName_AndTheScopeAlone_WithoutAContext()
    {
        _configuration["ApplicationName"].Returns((string?)null);
        _configuration["TenantName"].Returns("Alpha");
        var request = new AddNotificationRequest { Message = "Uploaded" };

        await _controller.CreateAsync(request, CancellationToken.None);

        Assert.Equal("Alpha", request.Context);
    }

    [Fact]
    public async Task Create_ShouldRefuse_WhenTheTenantHasNeitherName()
    {
        _configuration["ApplicationName"].Returns((string?)null);
        _configuration["TenantName"].Returns((string?)null);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _controller.CreateAsync(new AddNotificationRequest { Message = "Uploaded" }, CancellationToken.None));

        Assert.Contains("ApplicationName (or TenantName)", error.Message);
        await _client.DidNotReceiveWithAnyArgs().CreateNotificationAsync(default!, default);
    }

    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    public async Task Create_ShouldPassOnTheApiRefusingIt(int status)
    {
        _client.CreateNotificationAsync(Arg.Any<AddNotificationRequest>(), Arg.Any<CancellationToken>()).ThrowsAsync(ApiError(status));

        var result = Assert.IsType<ObjectResult>(await _controller.CreateAsync(new AddNotificationRequest { Message = "x" }, CancellationToken.None));

        Assert.Equal(status, result.StatusCode);
    }

    [Fact]
    public void EveryEndpoint_ShouldNeedASignedInUser_AndEveryChange_AnAntiforgeryToken()
    {
        Assert.NotNull(typeof(NotificationsController).GetCustomAttribute<AuthorizeAttribute>());
        Assert.Equal("notifications", typeof(NotificationsController).GetCustomAttribute<RouteAttribute>()!.Template);

        var actions = typeof(NotificationsController).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
        var routes = actions.ToDictionary(
            action => action.Name,
            action => (Post: action.GetCustomAttribute<HttpPostAttribute>()?.Template, Get: action.GetCustomAttribute<HttpGetAttribute>()?.Template,
                Antiforgery: action.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>() is not null));

        Assert.Equal(new Dictionary<string, (string?, string?, bool)>
        {
            [nameof(NotificationsController.GetUnreadAsync)] = (null, "unread", false),
            [nameof(NotificationsController.GetAllAsync)] = (null, "all", false),
            [nameof(NotificationsController.MarkAsReadAsync)] = ("read/{id}", null, true),
            [nameof(NotificationsController.MarkAllAsReadAsync)] = ("read-all", null, true),
            [nameof(NotificationsController.RemoveAsync)] = ("remove/{id}", null, true),
            [nameof(NotificationsController.ClearAllAsync)] = ("clear", null, true),
            [nameof(NotificationsController.CreateAsync)] = ("create", null, true),
        }, routes.ToDictionary(pair => pair.Key, pair => (pair.Value.Post, pair.Value.Get, pair.Value.Antiforgery)));
    }

    private Task<bool> Stub(string change) => change switch
    {
        "read" => _client.MarkNotificationAsReadAsync("n1", Arg.Any<CancellationToken>()),
        "read-all" => _client.MarkAllNotificationsAsReadAsync(null, null, Arg.Any<CancellationToken>()),
        "remove" => _client.RemoveNotificationAsync("n1", Arg.Any<CancellationToken>()),
        "clear" => _client.ClearAllNotificationsAsync(Arg.Any<CancellationToken>()),
        _ => throw new ArgumentOutOfRangeException(nameof(change)),
    };

    private Task<IActionResult> Send(string change) => change switch
    {
        "read" => _controller.MarkAsReadAsync("n1", CancellationToken.None),
        "read-all" => _controller.MarkAllAsReadAsync(CancellationToken.None),
        "remove" => _controller.RemoveAsync("n1", CancellationToken.None),
        "clear" => _controller.ClearAllAsync(CancellationToken.None),
        _ => throw new ArgumentOutOfRangeException(nameof(change)),
    };

    private async Task Received(string change)
    {
        switch (change)
        {
            case "read": await _client.Received(1).MarkNotificationAsReadAsync("n1", Arg.Any<CancellationToken>()); break;
            case "read-all": await _client.Received(1).MarkAllNotificationsAsReadAsync(null, null, Arg.Any<CancellationToken>()); break;
            case "remove": await _client.Received(1).RemoveNotificationAsync("n1", Arg.Any<CancellationToken>()); break;
            case "clear": await _client.Received(1).ClearAllNotificationsAsync(Arg.Any<CancellationToken>()); break;
        }
    }

    private static string? MessageOf(ObjectResult result) =>
        result.Value?.GetType().GetProperty("message")?.GetValue(result.Value) as string;
}
