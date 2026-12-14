using GovUK.Dfe.CoreLibs.Http.Models;
using GovUK.Dfe.FlexForms.Api.Client.Contracts;
using GovUK.Dfe.FlexForms.Application.Exceptions;
using GovUK.Dfe.FlexForms.Application.FormEngine;
using GovUK.Dfe.FlexForms.Application.Interfaces;
using GovUK.Dfe.FlexForms.Web.Constants;
using GovUK.Dfe.FlexForms.Web.Filters;
using GovUK.Dfe.FlexForms.Web.Interfaces;
using GovUK.Dfe.FlexForms.Web.Pages.FormEngine;
using GovUK.Dfe.FlexForms.Web.Security;
using GovUK.Dfe.FlexForms.Web.Services;
using GovUK.Dfe.FlexForms.Web.Telemetry;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.RazorPages.Infrastructure;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Primitives;
using NSubstitute;
using System.Text.Json;

namespace GovUK.Dfe.FlexForms.Web.UnitTests.Filters;

public class ExternalApiExceptionFilterTests
{
    private readonly ExternalApiPageExceptionFilter _pageFilter;
    private readonly ExternalApiMvcExceptionFilter _mvcFilter;

    public ExternalApiExceptionFilterTests()
    {
        _pageFilter = new ExternalApiPageExceptionFilter(NullLogger<ExternalApiPageExceptionFilter>.Instance);
        _mvcFilter = new ExternalApiMvcExceptionFilter(NullLogger<ExternalApiMvcExceptionFilter>.Instance);
    }

    #region ExternalApiPageExceptionFilter – selection

    [Fact]
    public async Task OnPageHandlerSelectionAsync_ShouldComplete()
    {
        var page = CreatePageModel();
        var context = new PageHandlerSelectedContext(page.PageContext, Array.Empty<IFilterMetadata>(), page);

        var task = _pageFilter.OnPageHandlerSelectionAsync(context);

        Assert.True(task.IsCompletedSuccessfully);
        await task;
    }

    #endregion

    #region ExternalApiPageExceptionFilter – ApplicationAccessException

    [Fact]
    public async Task OnPageHandlerExecutionAsync_ShouldRedirectToNotFound_WhenApplicationAccessExceptionThrown()
    {
        var page = CreatePageModel();
        var executingContext = CreateExecutingContext(page);
        var executedContext = CreateExecutedContext(executingContext, new ApplicationAccessException("REF-1"));

        await _pageFilter.OnPageHandlerExecutionAsync(executingContext, () => Task.FromResult(executedContext));

        var redirect = Assert.IsType<RedirectToPageResult>(executedContext.Result);
        Assert.Equal("/Error/NotFound", redirect.PageName);
        Assert.True(executedContext.ExceptionHandled);
    }

    #endregion

    #region ExternalApiPageExceptionFilter – StaleFormSessionException

    [Fact]
    public async Task OnPageHandlerExecutionAsync_ShouldRedirectToLocalReturnUrl_WhenStaleFormSessionExceptionThrown()
    {
        var page = CreatePageModel();
        var form = new FormCollection(new Dictionary<string, StringValues>
        {
            ["ReturnUrl"] = "/applications/REF-1/task-1/page-1"
        });
        var executingContext = CreateExecutingContext(page, path: "/applications/REF-1/task-1/page-1/upload-file", form: form);
        var executedContext = CreateExecutedContext(executingContext, new StaleFormSessionException(Guid.NewGuid(), null));

        await _pageFilter.OnPageHandlerExecutionAsync(executingContext, () => Task.FromResult(executedContext));

        var redirect = Assert.IsType<LocalRedirectResult>(executedContext.Result);
        Assert.Equal("/applications/REF-1/task-1/page-1", redirect.Url);
        Assert.True(executedContext.ExceptionHandled);
    }

    [Fact]
    public async Task OnPageHandlerExecutionAsync_ShouldIgnoreExternalReturnUrl_WhenStaleFormSessionExceptionThrown()
    {
        var page = CreatePageModel();
        var form = new FormCollection(new Dictionary<string, StringValues>
        {
            ["ReturnUrl"] = "//evil.example.com",
            ["referenceNumber"] = "REF-1"
        });
        var executingContext = CreateExecutingContext(page, form: form);
        var executedContext = CreateExecutedContext(executingContext, new StaleFormSessionException(Guid.NewGuid(), null));

        await _pageFilter.OnPageHandlerExecutionAsync(executingContext, () => Task.FromResult(executedContext));

        var redirect = Assert.IsType<LocalRedirectResult>(executedContext.Result);
        Assert.Equal("/applications/REF-1", redirect.Url);
        Assert.True(executedContext.ExceptionHandled);
    }

    #endregion

    #region ExternalApiPageExceptionFilter – plain ExternalApplicationsException (MapUnhandledApiException)

    [Theory]
    [InlineData(404, "/Error/NotFound", null)]
    [InlineData(401, "/Error/Forbidden", null)]
    [InlineData(500, "/Error/ServerError", null)]
    [InlineData(418, "/Error/General", "Unexpected error")]
    public async Task OnPageHandlerExecutionAsync_ShouldMapPlainApiException_ByStatusCode(
        int statusCode,
        string expectedPage,
        string? message)
    {
        var page = CreatePageModel();
        var executingContext = CreateExecutingContext(page, method: "POST", path: "/other");
        var exception = CreatePlainApiException(statusCode, message ?? $"Error {statusCode}");
        var executedContext = CreateExecutedContext(executingContext, exception);

        await _pageFilter.OnPageHandlerExecutionAsync(executingContext, () => Task.FromResult(executedContext));

        var redirect = Assert.IsType<RedirectToPageResult>(executedContext.Result);
        Assert.Equal(expectedPage, redirect.PageName);
        Assert.True(executedContext.ExceptionHandled);
        if (expectedPage == "/Error/General" && message is not null)
            Assert.Contains(message, page.TempData["ErrorMessage"]?.ToString());
    }

    [Fact]
    public async Task OnPageHandlerExecutionAsync_ShouldRedirectPlain403GetApplicationToNotFound()
    {
        var page = CreatePageModel();
        var executingContext = CreateExecutingContext(page, method: "GET", path: "/applications/REF-1/t1");
        var executedContext = CreateExecutedContext(executingContext, CreatePlainApiException(403, "Forbidden"));

        await _pageFilter.OnPageHandlerExecutionAsync(executingContext, () => Task.FromResult(executedContext));

        var redirect = Assert.IsType<RedirectToPageResult>(executedContext.Result);
        Assert.Equal("/Error/NotFound", redirect.PageName);
    }

    [Fact]
    public async Task OnPageHandlerExecutionAsync_ShouldRedirectPlain403AuthFailureToLogout()
    {
        var page = CreatePageModel();
        var executingContext = CreateExecutingContext(page, method: "POST", path: "/admin/settings");
        var executedContext = CreateExecutedContext(
            executingContext,
            CreatePlainApiException(403, "Access token expired"));

        await _pageFilter.OnPageHandlerExecutionAsync(executingContext, () => Task.FromResult(executedContext));

        var redirect = Assert.IsType<RedirectToPageResult>(executedContext.Result);
        Assert.Equal("/Logout", redirect.PageName);
        Assert.Equal("token_expired", redirect.RouteValues!["reason"]);
    }

    [Fact]
    public async Task OnPageHandlerExecutionAsync_ShouldRedirectPlain403OtherToForbidden()
    {
        var page = CreatePageModel();
        var executingContext = CreateExecutingContext(page, method: "POST", path: "/admin/settings");
        var executedContext = CreateExecutedContext(
            executingContext,
            CreatePlainApiException(403, "Insufficient permissions"));

        await _pageFilter.OnPageHandlerExecutionAsync(executingContext, () => Task.FromResult(executedContext));

        var redirect = Assert.IsType<RedirectToPageResult>(executedContext.Result);
        Assert.Equal("/Error/Forbidden", redirect.PageName);
    }

    #endregion

    #region ExternalApiPageExceptionFilter – typed ExternalApplicationsException<ExceptionResponse>

    [Fact]
    public async Task OnPageHandlerExecutionAsync_ShouldReturnPageResultWithModelState_WhenValidationErrorsInContext()
    {
        var page = CreatePageModel();
        var executingContext = CreateExecutingContext(page);
        var validationJson = JsonSerializer.SerializeToElement(new Dictionary<string, string[]>
        {
            ["email"] = ["Email is required"],
            ["name"] = ["Name is too long"]
        });
        var response = new ExceptionResponse
        {
            StatusCode = 422,
            Message = "Validation failed",
            ErrorId = "111111",
            Context = new Dictionary<string, object> { ["validationErrors"] = validationJson }
        };
        var executedContext = CreateExecutedContext(
            executingContext,
            CreateTypedApiException(response));

        await _pageFilter.OnPageHandlerExecutionAsync(executingContext, () => Task.FromResult(executedContext));

        Assert.IsType<PageResult>(executedContext.Result);
        Assert.True(executedContext.ExceptionHandled);
        Assert.Equal(2, page.ModelState.ErrorCount);
        Assert.Contains(page.ModelState["email"]!.Errors, e => e.ErrorMessage == "Email is required");
        Assert.Contains(page.ModelState["name"]!.Errors, e => e.ErrorMessage == "Name is too long");
    }

    [Theory]
    [InlineData(400, "Bad request")]
    [InlineData(409, "Conflict")]
    public async Task OnPageHandlerExecutionAsync_ShouldReturnPageResultWithMessage_When400Or409WithoutFieldErrors(
        int statusCode,
        string message)
    {
        var page = CreatePageModel();
        var executingContext = CreateExecutingContext(page);
        var response = new ExceptionResponse { StatusCode = statusCode, Message = message, ErrorId = "222222" };
        var executedContext = CreateExecutedContext(executingContext, CreateTypedApiException(response));

        await _pageFilter.OnPageHandlerExecutionAsync(executingContext, () => Task.FromResult(executedContext));

        Assert.IsType<PageResult>(executedContext.Result);
        Assert.True(executedContext.ExceptionHandled);
        Assert.Contains(page.ModelState["Error"]!.Errors, e => e.ErrorMessage == message);
    }

    [Fact]
    public async Task OnPageHandlerExecutionAsync_ShouldRedirect429ToGeneral_WithTempData()
    {
        var page = CreatePageModel();
        var executingContext = CreateExecutingContext(page);
        var response = new ExceptionResponse
        {
            StatusCode = 429,
            Message = "Too many requests",
            ErrorId = "333333"
        };
        var executedContext = CreateExecutedContext(executingContext, CreateTypedApiException(response));

        await _pageFilter.OnPageHandlerExecutionAsync(executingContext, () => Task.FromResult(executedContext));

        var redirect = Assert.IsType<RedirectToPageResult>(executedContext.Result);
        Assert.Equal("/Error/General", redirect.PageName);
        Assert.Equal("333333", ErrorReference.Get(page.HttpContext));
        Assert.Equal("Too many requests", page.TempData["ErrorMessage"]);
    }

    [Fact]
    public async Task OnPageHandlerExecutionAsync_ShouldRedirectTyped404ToNotFound()
    {
        var page = CreatePageModel();
        var executingContext = CreateExecutingContext(page);
        var response = new ExceptionResponse { StatusCode = 404, Message = "Not found", ErrorId = "444444" };
        var executedContext = CreateExecutedContext(executingContext, CreateTypedApiException(response));

        await _pageFilter.OnPageHandlerExecutionAsync(executingContext, () => Task.FromResult(executedContext));

        var redirect = Assert.IsType<RedirectToPageResult>(executedContext.Result);
        Assert.Equal("/Error/NotFound", redirect.PageName);
    }

    [Fact]
    public async Task OnPageHandlerExecutionAsync_ShouldRedirectTyped401ToForbidden_WithApiErrorIdAsReference()
    {
        var page = CreatePageModel();
        var executingContext = CreateExecutingContext(page);
        var response = new ExceptionResponse { StatusCode = 401, Message = "Unauthorized", ErrorId = "555555" };
        var executedContext = CreateExecutedContext(executingContext, CreateTypedApiException(response));

        await _pageFilter.OnPageHandlerExecutionAsync(executingContext, () => Task.FromResult(executedContext));

        var redirect = Assert.IsType<RedirectToPageResult>(executedContext.Result);
        Assert.Equal("/Error/Forbidden", redirect.PageName);
        Assert.Equal("555555", ErrorReference.Get(page.HttpContext));
    }

    [Fact]
    public async Task OnPageHandlerExecutionAsync_ShouldUseHttpStatus_WhenExceptionResponseOmitsStatusCode()
    {
        // TokenExchangeHandler's synthetic Exchange-401 historically omitted StatusCode on the body
        // (default 0). Routing on the body alone sent users to /Error/General.
        var page = CreatePageModel();
        var executingContext = CreateExecutingContext(page);
        var response = new ExceptionResponse
        {
            StatusCode = 0,
            Message = "Authentication tokens are invalid or expired",
            ErrorId = "Exchange-401"
        };
        var executedContext = CreateExecutedContext(
            executingContext,
            CreateTypedApiException(response, httpStatusCode: 401));

        await _pageFilter.OnPageHandlerExecutionAsync(executingContext, () => Task.FromResult(executedContext));

        var redirect = Assert.IsType<RedirectToPageResult>(executedContext.Result);
        Assert.Equal("/Error/Forbidden", redirect.PageName);
        // A synthetic id is not a 6-digit reference, so the user gets a new one.
        Assert.True(ErrorReference.IsValid(ErrorReference.Get(page.HttpContext)));
        Assert.Null(page.TempData["ErrorMessage"]);
    }

    [Fact]
    public async Task OnPageHandlerExecutionAsync_ShouldRedirectTyped403GetApplicationToNotFound()
    {
        var page = CreatePageModel();
        var executingContext = CreateExecutingContext(page, method: "GET", path: "/applications/REF-1/t1");
        var response = new ExceptionResponse
        {
            StatusCode = 403,
            Message = "No access",
            ErrorId = "666666"
        };
        var executedContext = CreateExecutedContext(executingContext, CreateTypedApiException(response));

        await _pageFilter.OnPageHandlerExecutionAsync(executingContext, () => Task.FromResult(executedContext));

        var redirect = Assert.IsType<RedirectToPageResult>(executedContext.Result);
        Assert.Equal("/Error/NotFound", redirect.PageName);
        Assert.Equal("No access", page.TempData["AccessDeniedReason"]);
    }

    [Fact]
    public async Task OnPageHandlerExecutionAsync_ShouldRedirectTyped403AuthFailureToLogout()
    {
        var page = CreatePageModel();
        var executingContext = CreateExecutingContext(page, method: "POST", path: "/admin/settings");
        var response = new ExceptionResponse
        {
            StatusCode = 403,
            Message = "Bearer token expired",
            ErrorId = "777777"
        };
        var executedContext = CreateExecutedContext(executingContext, CreateTypedApiException(response));

        await _pageFilter.OnPageHandlerExecutionAsync(executingContext, () => Task.FromResult(executedContext));

        var redirect = Assert.IsType<RedirectToPageResult>(executedContext.Result);
        Assert.Equal("/Logout", redirect.PageName);
        Assert.Equal("token_expired", redirect.RouteValues!["reason"]);
    }

    [Fact]
    public async Task OnPageHandlerExecutionAsync_ShouldRedirectTyped403OtherToForbidden()
    {
        var page = CreatePageModel();
        var executingContext = CreateExecutingContext(page, method: "POST", path: "/admin/settings");
        var response = new ExceptionResponse
        {
            StatusCode = 403,
            Message = "Role required",
            ErrorId = "888888"
        };
        var executedContext = CreateExecutedContext(executingContext, CreateTypedApiException(response));

        await _pageFilter.OnPageHandlerExecutionAsync(executingContext, () => Task.FromResult(executedContext));

        var redirect = Assert.IsType<RedirectToPageResult>(executedContext.Result);
        Assert.Equal("/Error/Forbidden", redirect.PageName);
        Assert.Equal("Role required", page.TempData["AccessDeniedReason"]);
    }

    /// <summary>
    /// The API's 403 when a non-admin saves to, or uploads or deletes a file on, a submitted application
    /// (API <c>ApplicationAmendmentPolicy.SubmittedMessage</c>). Web shows the form again with its own
    /// permission message; it must not log the user out, which it would if the message mentioned a token.
    /// </summary>
    private const string SubmittedApplicationMessage = "Only an administrator can change a submitted application";

    public static TheoryData<string?, string> SubmittedApplicationChanges() => new()
    {
        { null, ApplicationAccessMessages.NoWritePermission },
        { "OnPostUploadFileAsync", ApplicationAccessMessages.NoFileWritePermission },
        { "OnPostDeleteFileAsync", ApplicationAccessMessages.NoFileDeletePermission },
    };

    [Theory]
    [MemberData(nameof(SubmittedApplicationChanges))]
    public async Task OnPageHandlerExecutionAsync_ShowsTheFormWithAnError_WhenANonAdminChangesASubmittedApplication(
        string? handler,
        string expectedError)
    {
        foreach (var exception in new ExternalApplicationsException[]
                 {
                     CreateTypedApiException(new ExceptionResponse
                     {
                         StatusCode = 403,
                         Message = SubmittedApplicationMessage,
                         ErrorId = "999999"
                     }),
                     CreatePlainApiException(403, SubmittedApplicationMessage)
                 })
        {
            var page = CreatePageModel();
            var executingContext = CreateExecutingContext(
                page,
                method: "POST",
                path: "/applications/REF-1/t1",
                handlerMethod: handler is null ? null : new HandlerMethodDescriptor { Name = handler });
            var executedContext = CreateExecutedContext(executingContext, exception);

            await _pageFilter.OnPageHandlerExecutionAsync(executingContext, () => Task.FromResult(executedContext));

            Assert.True(executedContext.ExceptionHandled);
            Assert.IsType<PageResult>(executedContext.Result);
            Assert.Contains(page.ModelState["Error"]!.Errors, e => e.ErrorMessage == expectedError);
        }
    }

    [Theory]
    [InlineData("GET", "/applications/dashboard")]
    [InlineData("POST", "/applications/REF-1/t1")]
    public async Task OnPageHandlerExecutionAsync_ShouldShowTenantDenialReason_WhenUntyped403IsNoTenantMembership(
        string method,
        string path)
    {
        var page = CreatePageModel();
        var executingContext = CreateExecutingContext(page, method: method, path: path);
        var body = JsonSerializer.Serialize(new ExceptionResponse
        {
            StatusCode = 403,
            Message = "You are not authorised to access this service.",
            ErrorId = TenantMembershipDenial.ErrorId
        });
        var exception = new ExternalApplicationsException(
            "The HTTP status code of the response was not expected (403).",
            403,
            body,
            new Dictionary<string, IEnumerable<string>>(),
            null);
        var executedContext = CreateExecutedContext(executingContext, exception);

        await _pageFilter.OnPageHandlerExecutionAsync(executingContext, () => Task.FromResult(executedContext));

        var redirect = Assert.IsType<RedirectToPageResult>(executedContext.Result);
        Assert.Equal("/Error/Forbidden", redirect.PageName);
        Assert.Equal(ApplicationAccessMessages.NotAuthorisedForTenant, page.TempData["AccessDeniedReason"]);
        Assert.Equal(TenantMembershipDenial.ErrorId, page.TempData["ApiErrorId"]);
        Assert.True(executedContext.ExceptionHandled);
    }

    [Fact]
    public async Task OnPageHandlerExecutionAsync_ShouldShowTenantDenialReason_WhenRawApiMembership403ReachesWeb()
    {
        var page = CreatePageModel();
        var executingContext = CreateExecutingContext(page, method: "GET", path: "/applications/dashboard");
        var executedContext = CreateExecutedContext(
            executingContext,
            CreatePlainApiException(403, "User is not a member of tenant 'Transfers'."));

        await _pageFilter.OnPageHandlerExecutionAsync(executingContext, () => Task.FromResult(executedContext));

        var redirect = Assert.IsType<RedirectToPageResult>(executedContext.Result);
        Assert.Equal("/Error/Forbidden", redirect.PageName);
        Assert.Equal(ApplicationAccessMessages.NotAuthorisedForTenant, page.TempData["AccessDeniedReason"]);
    }

    [Fact]
    public async Task OnPageHandlerExecutionAsync_ShouldRedirectTyped500ToServerError()
    {
        var page = CreatePageModel();
        var executingContext = CreateExecutingContext(page);
        var response = new ExceptionResponse { StatusCode = 500, Message = "Server error", ErrorId = "999999" };
        var executedContext = CreateExecutedContext(executingContext, CreateTypedApiException(response));

        await _pageFilter.OnPageHandlerExecutionAsync(executingContext, () => Task.FromResult(executedContext));

        var redirect = Assert.IsType<RedirectToPageResult>(executedContext.Result);
        Assert.Equal("/Error/ServerError", redirect.PageName);
        Assert.Equal("999999", ErrorReference.Get(page.HttpContext));
    }

    [Fact]
    public async Task OnPageHandlerExecutionAsync_ShouldRedirectTypedOtherStatusToGeneral()
    {
        var page = CreatePageModel();
        var executingContext = CreateExecutingContext(page);
        var response = new ExceptionResponse
        {
            StatusCode = 418,
            Message = "I am a teapot",
            ErrorId = "101010"
        };
        var executedContext = CreateExecutedContext(executingContext, CreateTypedApiException(response));

        await _pageFilter.OnPageHandlerExecutionAsync(executingContext, () => Task.FromResult(executedContext));

        var redirect = Assert.IsType<RedirectToPageResult>(executedContext.Result);
        Assert.Equal("/Error/General", redirect.PageName);
        Assert.Equal("101010", ErrorReference.Get(page.HttpContext));
        Assert.Equal("I am a teapot", page.TempData["ErrorMessage"]);
    }

    /// <summary>
    /// The standalone upload page (<c>/applications/{ref}/…/upload-file</c>). A 403 on upload sends the user
    /// back to the page they came from with the upload permission error. It never logs out, even when the
    /// message mentions a token, because file access is checked before the token-failure rule.
    /// </summary>
    [Theory]
    [InlineData(SubmittedApplicationMessage)]
    [InlineData("The token has expired")]
    public async Task OnPageHandlerExecutionAsync_SendsTheStandaloneUploadBackWithAnError_On403(string message)
    {
        const string returnUrl = "/applications/REF-1/t1/p1";
        foreach (var exception in new ExternalApplicationsException[]
                 {
                     CreateTypedApiException(new ExceptionResponse { StatusCode = 403, Message = message, ErrorId = "999999" }),
                     CreatePlainApiException(403, message)
                 })
        {
            var formErrorStore = Substitute.For<IFormErrorStore>();
            var services = new ServiceCollection();
            services.AddSingleton(formErrorStore);
            var page = CreateUploadFilePage(returnUrl, services.BuildServiceProvider());
            var executingContext = CreateExecutingContext(
                page,
                method: "POST",
                path: "/applications/REF-1/t1/p1/upload-file",
                form: UploadForm(fieldId: "evidence", returnUrl: returnUrl),
                handlerMethod: new HandlerMethodDescriptor { Name = "OnPostUploadFileAsync" });
            var executedContext = CreateExecutedContext(executingContext, exception);

            await _pageFilter.OnPageHandlerExecutionAsync(executingContext, () => Task.FromResult(executedContext));

            Assert.True(executedContext.ExceptionHandled);
            var redirect = Assert.IsType<RedirectResult>(executedContext.Result);
            Assert.Equal(returnUrl, redirect.Url);
            Assert.Contains(page.ModelState["Error"]!.Errors, e => e.ErrorMessage == ApplicationAccessMessages.NoFileWritePermission);
            formErrorStore.Received(1).Save("evidence", page.ModelState, null);
        }
    }

    #endregion

    #region ExternalApiPageExceptionFilter – upload / file operation detection

    [Fact]
    public async Task OnPageHandlerExecutionAsync_ShouldDetectUploadViaQueryHandler()
    {
        var page = CreatePageModel();
        var form = UploadForm(fieldId: "fileField1");
        var executingContext = CreateExecutingContext(
            page,
            method: "POST",
            path: "/applications/REF-1/t1",
            query: "?handler=UploadFile",
            form: form);

        PageHandlerExecutedContext? capturedExecuted = null;
        await _pageFilter.OnPageHandlerExecutionAsync(executingContext, () =>
        {
            capturedExecuted = CreateExecutedContext(executingContext);
            return Task.FromResult(capturedExecuted);
        });

        Assert.True(executingContext.HttpContext.Items.ContainsKey("UploadRequestInfo"));
        Assert.True(executingContext.HttpContext.Items.ContainsKey("FileOperationInfo"));
        var uploadInfo = Assert.IsType<ValueTuple<bool, string>>(executingContext.HttpContext.Items["UploadRequestInfo"]);
        Assert.True(uploadInfo.Item1);
        Assert.Equal("fileField1", uploadInfo.Item2);
    }

    [Fact]
    public async Task OnPageHandlerExecutionAsync_ShouldDetectUploadViaHandlerMethodName()
    {
        var page = CreatePageModel();
        var form = UploadForm(fieldId: "attachment");
        var handlerMethod = new HandlerMethodDescriptor { Name = "OnPostUploadFileAsync" };
        var executingContext = CreateExecutingContext(
            page,
            method: "POST",
            path: "/applications/REF-1/t1",
            form: form,
            handlerMethod: handlerMethod);

        await _pageFilter.OnPageHandlerExecutionAsync(
            executingContext,
            () => Task.FromResult(CreateExecutedContext(executingContext)));

        var fileOpInfo = Assert.IsType<ValueTuple<bool, string, string>>(
            executingContext.HttpContext.Items["FileOperationInfo"]);
        Assert.True(fileOpInfo.Item1);
        Assert.Equal("upload", fileOpInfo.Item2);
        Assert.Equal("attachment", fileOpInfo.Item3);
    }

    #endregion

    #region ExternalApiPageExceptionFilter – file validation / access handlers

    [Fact]
    public async Task OnPageHandlerExecutionAsync_ShouldHandleFileValidationError_OnUpload400()
    {
        var formErrorStore = Substitute.For<IFormErrorStore>();
        var services = new ServiceCollection();
        services.AddSingleton(formErrorStore);
        var page = CreatePageModel(services.BuildServiceProvider());
        var form = UploadForm(fieldId: "uploadField", returnUrl: "/applications/REF-1/t1?pageId=p1");
        var executingContext = CreateExecutingContext(
            page,
            method: "POST",
            path: "/applications/REF-1/t1",
            form: form,
            handlerMethod: new HandlerMethodDescriptor { Name = "OnPostUploadFileAsync" });
        var response = new ExceptionResponse
        {
            StatusCode = 400,
            Message = "File type not allowed",
            ErrorId = "121212"
        };
        var executedContext = CreateExecutedContext(executingContext, CreateTypedApiException(response));

        await _pageFilter.OnPageHandlerExecutionAsync(executingContext, () => Task.FromResult(executedContext));

        var redirect = Assert.IsType<RedirectResult>(executedContext.Result);
        Assert.Equal("/applications/REF-1/t1?pageId=p1", redirect.Url);
        formErrorStore.Received().Save("uploadField", page.ModelState, null);
        Assert.Contains(page.ModelState["Error"]!.Errors, e => e.ErrorMessage == "File type not allowed");
    }

    [Fact]
    public async Task OnPageHandlerExecutionAsync_ShouldReturnPageResult_WhenFileValidationErrorWithoutReturnUrl()
    {
        var page = CreatePageModel();
        var form = UploadForm(fieldId: "uploadField");
        var executingContext = CreateExecutingContext(
            page,
            method: "POST",
            path: "/applications/REF-1/t1",
            form: form,
            handlerMethod: new HandlerMethodDescriptor { Name = "OnPostUploadFileAsync" });
        var response = new ExceptionResponse
        {
            StatusCode = 422,
            Message = "Virus detected",
            ErrorId = "131313"
        };
        var executedContext = CreateExecutedContext(executingContext, CreateTypedApiException(response));

        await _pageFilter.OnPageHandlerExecutionAsync(executingContext, () => Task.FromResult(executedContext));

        Assert.IsType<PageResult>(executedContext.Result);
        Assert.Contains(page.ModelState["Error"]!.Errors, e => e.ErrorMessage == "Virus detected");
    }

    [Fact]
    public async Task OnPageHandlerExecutionAsync_ShouldUseLocalReferer_WhenFileValidationReturnUrlIsExternal()
    {
        var formErrorStore = Substitute.For<IFormErrorStore>();
        var services = new ServiceCollection();
        services.AddSingleton(formErrorStore);
        var page = CreatePageModel(services.BuildServiceProvider());
        var form = UploadForm(fieldId: "uploadField", returnUrl: "https://evil.example/phish");
        var executingContext = CreateExecutingContext(
            page,
            method: "POST",
            path: "/applications/REF-1/t1",
            form: form,
            handlerMethod: new HandlerMethodDescriptor { Name = "OnPostUploadFileAsync" });
        executingContext.HttpContext.Request.Headers.Referer = "/applications/REF-1/t1?pageId=p1";
        var response = new ExceptionResponse
        {
            StatusCode = 400,
            Message = "File type not allowed",
            ErrorId = "121212"
        };
        var executedContext = CreateExecutedContext(executingContext, CreateTypedApiException(response));

        await _pageFilter.OnPageHandlerExecutionAsync(executingContext, () => Task.FromResult(executedContext));

        var redirect = Assert.IsType<RedirectResult>(executedContext.Result);
        Assert.Equal("/applications/REF-1/t1?pageId=p1", redirect.Url);
    }

    [Fact]
    public async Task OnPageHandlerExecutionAsync_ShouldIgnoreExternalReferer_WhenFileValidationReturnUrlIsExternal()
    {
        var page = CreatePageModel();
        var form = UploadForm(fieldId: "uploadField", returnUrl: "//evil.example");
        var executingContext = CreateExecutingContext(
            page,
            method: "POST",
            path: "/applications/REF-1/t1",
            form: form,
            handlerMethod: new HandlerMethodDescriptor { Name = "OnPostUploadFileAsync" });
        executingContext.HttpContext.Request.Headers.Referer = "https://evil.example/phish";
        var response = new ExceptionResponse
        {
            StatusCode = 422,
            Message = "Virus detected",
            ErrorId = "131313"
        };
        var executedContext = CreateExecutedContext(executingContext, CreateTypedApiException(response));

        await _pageFilter.OnPageHandlerExecutionAsync(executingContext, () => Task.FromResult(executedContext));

        Assert.IsType<PageResult>(executedContext.Result);
    }

    [Fact]
    public async Task OnPageHandlerExecutionAsync_ShouldClearUploadFileReturnUrl_WhenFileValidationFallsBackToPage()
    {
        var page = CreateUploadFilePage(returnUrl: "https://evil.example/phish");
        var form = UploadForm(fieldId: "uploadField", returnUrl: "https://evil.example/phish");
        var executingContext = CreateExecutingContext(
            page,
            method: "POST",
            path: "/applications/REF-1/t1/upload-file",
            form: form,
            handlerMethod: new HandlerMethodDescriptor { Name = "OnPostUploadFileAsync" });
        executingContext.HttpContext.Request.Headers.Referer = "https://evil.example/phish";
        var response = new ExceptionResponse
        {
            StatusCode = 422,
            Message = "Virus detected",
            ErrorId = "131313"
        };
        var executedContext = CreateExecutedContext(executingContext, CreateTypedApiException(response));

        await _pageFilter.OnPageHandlerExecutionAsync(executingContext, () => Task.FromResult(executedContext));

        Assert.IsType<PageResult>(executedContext.Result);
        Assert.Equal(string.Empty, page.ReturnUrl);
    }

    [Fact]
    public async Task OnPageHandlerExecutionAsync_ShouldClearUploadFileReturnUrl_WhenFileAccessDeniedFallsBackToPage()
    {
        var page = CreateUploadFilePage(returnUrl: "//evil.example");
        var form = UploadForm(fieldId: "docField", returnUrl: "//evil.example");
        var executingContext = CreateExecutingContext(
            page,
            method: "POST",
            path: "/applications/REF-1/t1",
            form: form,
            handlerMethod: new HandlerMethodDescriptor { Name = "OnPostUploadFileAsync" });
        var response = new ExceptionResponse
        {
            StatusCode = 403,
            Message = "Forbidden",
            ErrorId = "151515"
        };
        var executedContext = CreateExecutedContext(executingContext, CreateTypedApiException(response));

        await _pageFilter.OnPageHandlerExecutionAsync(executingContext, () => Task.FromResult(executedContext));

        Assert.IsType<PageResult>(executedContext.Result);
        Assert.Equal(string.Empty, page.ReturnUrl);
    }

    [Fact]
    public async Task OnPageHandlerExecutionAsync_ShouldHandleApplicationWriteAccessDenied_OnMutating403()
    {
        var page = CreatePageModel();
        var executingContext = CreateExecutingContext(
            page,
            method: "POST",
            path: "/applications/REF-1/t1",
            form: new FormCollection(new Dictionary<string, StringValues> { ["handler"] = "Page" }));
        var response = new ExceptionResponse
        {
            StatusCode = 403,
            Message = "Read only",
            ErrorId = "141414"
        };
        var executedContext = CreateExecutedContext(executingContext, CreateTypedApiException(response));

        await _pageFilter.OnPageHandlerExecutionAsync(executingContext, () => Task.FromResult(executedContext));

        Assert.IsType<PageResult>(executedContext.Result);
        Assert.Contains(
            page.ModelState["Error"]!.Errors,
            e => e.ErrorMessage == ApplicationAccessMessages.NoWritePermission);
    }

    [Fact]
    public async Task OnPageHandlerExecutionAsync_ShouldHandleApplicationFileAccessDenied_OnUpload403()
    {
        var page = CreatePageModel();
        var form = UploadForm(fieldId: "docField");
        var executingContext = CreateExecutingContext(
            page,
            method: "POST",
            path: "/applications/REF-1/t1",
            form: form,
            handlerMethod: new HandlerMethodDescriptor { Name = "OnPostUploadFileAsync" });
        var response = new ExceptionResponse
        {
            StatusCode = 403,
            Message = "Forbidden",
            ErrorId = "151515"
        };
        var executedContext = CreateExecutedContext(executingContext, CreateTypedApiException(response));

        await _pageFilter.OnPageHandlerExecutionAsync(executingContext, () => Task.FromResult(executedContext));

        Assert.IsType<PageResult>(executedContext.Result);
        Assert.Contains(
            page.ModelState["Error"]!.Errors,
            e => e.ErrorMessage == ApplicationAccessMessages.NoFileWritePermission);
    }

    [Fact]
    public async Task OnPageHandlerExecutionAsync_ShouldRedirectForbidden_WhenDownloadFileAccessDenied403()
    {
        var page = CreatePageModel();
        var executingContext = CreateExecutingContext(
            page,
            method: "POST",
            path: "/applications/REF-1/t1",
            form: new FormCollection(new Dictionary<string, StringValues> { ["handler"] = "DownloadFile" }),
            handlerMethod: new HandlerMethodDescriptor { Name = "OnPostDownloadFileAsync" });
        var response = new ExceptionResponse
        {
            StatusCode = 403,
            Message = "Forbidden",
            ErrorId = "161616"
        };
        var executedContext = CreateExecutedContext(executingContext, CreateTypedApiException(response));

        await _pageFilter.OnPageHandlerExecutionAsync(executingContext, () => Task.FromResult(executedContext));

        var redirect = Assert.IsType<RedirectToPageResult>(executedContext.Result);
        Assert.Equal("/Error/Forbidden", redirect.PageName);
        Assert.Equal(ApplicationAccessMessages.NoFileReadPermission, page.TempData["AccessDeniedReason"]);
    }

    #endregion

    #region ExternalApiMvcExceptionFilter

    [Fact]
    public void OnException_ShouldIgnoreNonApiExceptions()
    {
        var context = CreateExceptionContext(new InvalidOperationException("boom"));

        _mvcFilter.OnException(context);

        Assert.False(context.ExceptionHandled);
        Assert.Null(context.Result);
    }

    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    public void OnException_ShouldReturnObjectResult_For401Or403(int statusCode)
    {
        var response = new ExceptionResponse
        {
            StatusCode = statusCode,
            Message = "Access denied",
            ErrorId = "121212",
            ExceptionType = "ForbiddenException"
        };
        var context = CreateExceptionContext(CreateTypedApiException(response));

        _mvcFilter.OnException(context);

        var result = Assert.IsType<ObjectResult>(context.Result);
        Assert.Equal(statusCode, result.StatusCode);
        var problem = Assert.IsType<ProblemDetails>(result.Value);
        Assert.Equal("Access denied", problem.Title);
        Assert.Equal("121212", problem.Extensions["errorId"]);
        Assert.True(context.ExceptionHandled);
    }

    [Fact]
    public void OnException_ShouldReturnObjectResult_For429()
    {
        var response = new ExceptionResponse
        {
            StatusCode = 429,
            Message = "Rate limited",
            ErrorId = "bbbbbb"
        };
        var context = CreateExceptionContext(CreateTypedApiException(response));

        _mvcFilter.OnException(context);

        var result = Assert.IsType<ObjectResult>(context.Result);
        Assert.Equal(429, result.StatusCode);
        Assert.True(context.ExceptionHandled);
    }

    [Theory]
    [InlineData(400)]
    [InlineData(409)]
    public void OnException_ShouldReturnBadRequestObjectResult_For400Or409(int statusCode)
    {
        var response = new ExceptionResponse
        {
            StatusCode = statusCode,
            Message = "Validation failed",
            ErrorId = "cccccc"
        };
        var context = CreateExceptionContext(CreateTypedApiException(response));

        _mvcFilter.OnException(context);

        var result = Assert.IsType<BadRequestObjectResult>(context.Result);
        var problem = Assert.IsType<ProblemDetails>(result.Value);
        Assert.Equal(statusCode, problem.Status);
        Assert.True(context.ExceptionHandled);
    }

    [Fact]
    public void OnException_ShouldReturnObjectResult_ForOtherStatusCodes()
    {
        var response = new ExceptionResponse
        {
            StatusCode = 500,
            Message = "Server error",
            ErrorId = "dddddd",
            ExceptionType = "InternalServerError"
        };
        var context = CreateExceptionContext(CreateTypedApiException(response));

        _mvcFilter.OnException(context);

        var result = Assert.IsType<ObjectResult>(context.Result);
        Assert.Equal(500, result.StatusCode);
        Assert.True(context.ExceptionHandled);
    }

    [Fact]
    public void OnException_ShouldUseCorrelationHeader_WhenPresent()
    {
        var response = new ExceptionResponse
        {
            StatusCode = 500,
            Message = "Server error",
            ErrorId = "eeeeee",
            CorrelationId = "from-response"
        };
        var httpContext = CreateHttpContext();
        httpContext.Request.Headers[CorrelationIdForwardingHandler.HeaderName] = "from-header";
        var context = CreateExceptionContext(CreateTypedApiException(response), httpContext);

        _mvcFilter.OnException(context);

        Assert.True(context.ExceptionHandled);
        Assert.IsType<ObjectResult>(context.Result);
    }

    #endregion

    #region Helpers

    private sealed class TestPageModel : PageModel;

    private sealed class StubSessionFeature : ISessionFeature
    {
        public ISession Session { get; set; } = Substitute.For<ISession>();
    }

    #region ExternalApiPageExceptionFilter – response not written by the API (gateway / firewall)

    /// <summary>
    /// The Application Gateway firewall answered an upload with an HTML 403. The generated client could
    /// not read it as JSON. The user must not be told they lack permission (they do not).
    /// </summary>
    [Fact]
    public async Task OnPageHandlerExecutionAsync_ShowsUploadFailed_NotNoPermission_WhenGatewayBlocksUpload()
    {
        const string returnUrl = "/applications/REF-1/t1/p1";
        var formErrorStore = Substitute.For<IFormErrorStore>();
        var services = new ServiceCollection();
        services.AddSingleton(formErrorStore);
        var page = CreateUploadFilePage(returnUrl, services.BuildServiceProvider());
        var executingContext = CreateExecutingContext(
            page,
            method: "POST",
            path: "/applications/REF-1/t1/p1/upload-file",
            form: UploadForm(fieldId: "evidence", returnUrl: returnUrl),
            handlerMethod: new HandlerMethodDescriptor { Name = "OnPostUploadFileAsync" });
        var executedContext = CreateExecutedContext(executingContext, CreateNonApiException(403));

        await _pageFilter.OnPageHandlerExecutionAsync(executingContext, () => Task.FromResult(executedContext));

        Assert.True(executedContext.ExceptionHandled);
        var redirect = Assert.IsType<RedirectResult>(executedContext.Result);
        Assert.Equal(returnUrl, redirect.Url);
        var errors = page.ModelState["Error"]!.Errors;
        Assert.Contains(errors, e => e.ErrorMessage == ServiceErrorMessages.FileUploadFailed);
        Assert.DoesNotContain(errors, e => e.ErrorMessage == ApplicationAccessMessages.NoFileWritePermission);
        formErrorStore.Received(1).Save("evidence", page.ModelState, null);
        Assert.True(ErrorReference.IsValid(ErrorReference.Get(page.HttpContext)));
    }

    [Fact]
    public async Task OnPageHandlerExecutionAsync_ShowsChangesNotSaved_WhenGatewayBlocksAnApplicationChange()
    {
        var page = CreatePageModel();
        var executingContext = CreateExecutingContext(page, method: "POST", path: "/applications/REF-1/t1");
        var executedContext = CreateExecutedContext(executingContext, CreateNonApiException(403));

        await _pageFilter.OnPageHandlerExecutionAsync(executingContext, () => Task.FromResult(executedContext));

        Assert.IsType<PageResult>(executedContext.Result);
        Assert.Contains(page.ModelState["Error"]!.Errors, e => e.ErrorMessage == ServiceErrorMessages.ChangesNotSaved);
        Assert.DoesNotContain(page.ModelState["Error"]!.Errors, e => e.ErrorMessage == ApplicationAccessMessages.NoWritePermission);
    }

    [Theory]
    [InlineData(403)]
    [InlineData(502)]
    public async Task OnPageHandlerExecutionAsync_RedirectsToServerError_WhenGatewayAnswersAPageLoad(int statusCode)
    {
        var page = CreatePageModel();
        var executingContext = CreateExecutingContext(page, method: "GET", path: "/applications/dashboard");
        var executedContext = CreateExecutedContext(executingContext, CreateNonApiException(statusCode));

        await _pageFilter.OnPageHandlerExecutionAsync(executingContext, () => Task.FromResult(executedContext));

        var redirect = Assert.IsType<RedirectToPageResult>(executedContext.Result);
        Assert.Equal("/Error/ServerError", redirect.PageName);
        Assert.True(ErrorReference.IsValid(ErrorReference.Get(page.HttpContext)));
    }

    [Fact]
    public async Task OnPageHandlerExecutionAsync_KeepsReferenceAlreadyAssignedEarlierInTheRequest()
    {
        var page = CreatePageModel();
        ErrorReference.GetOrCreate(page.HttpContext, "246810");
        var executingContext = CreateExecutingContext(page);
        var response = new ExceptionResponse { StatusCode = 500, Message = "Server error", ErrorId = "999999" };
        var executedContext = CreateExecutedContext(executingContext, CreateTypedApiException(response));

        await _pageFilter.OnPageHandlerExecutionAsync(executingContext, () => Task.FromResult(executedContext));

        Assert.Equal("246810", ErrorReference.Get(page.HttpContext));
    }

    #endregion

    [Fact]
    public void OnException_ReturnsTheApiErrorIdAsTheReference()
    {
        var httpContext = CreateHttpContext();
        var response = new ExceptionResponse { StatusCode = 500, Message = "Boom", ErrorId = "123456" };
        var context = CreateExceptionContext(CreateTypedApiException(response), httpContext);

        _mvcFilter.OnException(context);

        var result = Assert.IsType<ObjectResult>(context.Result);
        var problem = Assert.IsType<ProblemDetails>(result.Value);
        Assert.Equal("123456", problem.Extensions["errorId"]);
        Assert.Equal("123456", ErrorReference.Get(httpContext));
    }

    private static ExternalApplicationsException CreateNonApiException(int statusCode) =>
        new(
            "Could not deserialize the response body stream as GovUK.Dfe.CoreLibs.Http.Models.ExceptionResponse.",
            statusCode,
            string.Empty,
            new Dictionary<string, IEnumerable<string>>
            {
                ["Content-Type"] = ["text/html"],
                ["Server"] = ["Microsoft-Azure-Application-Gateway/v2"]
            },
            null);

    private static TestPageModel CreatePageModel(IServiceProvider? requestServices = null)
    {
        var httpContext = CreateHttpContext(requestServices);
        var pageContext = CreatePageContext(httpContext);

        var page = new TestPageModel { PageContext = pageContext };
        page.TempData = new TempDataDictionary(httpContext, Substitute.For<ITempDataProvider>());
        return page;
    }

    private static PageContext CreatePageContext(HttpContext httpContext, ModelStateDictionary? modelState = null)
    {
        modelState ??= new ModelStateDictionary();
        var actionContext = new ActionContext(
            httpContext,
            new RouteData(),
            new CompiledPageActionDescriptor(),
            modelState);

        var pageContext = new PageContext(actionContext)
        {
            ViewData = new ViewDataDictionary(new EmptyModelMetadataProvider(), modelState)
        };
        pageContext.RouteData = new RouteData();
        return pageContext;
    }

    private static DefaultHttpContext CreateHttpContext(IServiceProvider? requestServices = null)
    {
        var httpContext = new DefaultHttpContext();
        httpContext.RequestServices = requestServices ?? new ServiceCollection().BuildServiceProvider();
        httpContext.Request.Headers[CorrelationIdForwardingHandler.HeaderName] = "corr-test";
        httpContext.Features.Set<ISessionFeature>(new StubSessionFeature { Session = Substitute.For<ISession>() });
        return httpContext;
    }

    private static UploadFileModel CreateUploadFilePage(string returnUrl, IServiceProvider? requestServices = null)
    {
        var httpContext = CreateHttpContext(requestServices);
        var pageContext = CreatePageContext(httpContext);
        var config = Substitute.For<IRequestAppConfiguration>();
        config["ApplicationName"].Returns("Test");

        var page = new UploadFileModel(
            Substitute.For<IUploadFormFile>(),
            Substitute.For<IDeleteFormFile>(),
            Substitute.For<IDownloadFormFile>(),
            Substitute.For<IFormFileFieldService>(),
            Substitute.For<IFileUploadService>(),
            Substitute.For<IApplicationResponseService>(),
            Substitute.For<IApplicationStateService>(),
            Substitute.For<ITemplateManagementService>(),
            Substitute.For<INotificationsClient>(),
            Substitute.For<IFormErrorStore>(),
            config,
            NullLogger<UploadFileModel>.Instance)
        {
            PageContext = pageContext,
            ReturnUrl = returnUrl
        };
        page.TempData = new TempDataDictionary(httpContext, Substitute.For<ITempDataProvider>());
        return page;
    }

    private static PageHandlerExecutingContext CreateExecutingContext(
        PageModel page,
        string method = "POST",
        string path = "/page",
        string query = "",
        IFormCollection? form = null,
        HandlerMethodDescriptor? handlerMethod = null)
    {
        var httpContext = page.HttpContext;
        httpContext.Request.Method = method;
        httpContext.Request.Path = path;
        httpContext.Request.QueryString = new QueryString(query);
        if (form is not null)
        {
            httpContext.Request.ContentType = "application/x-www-form-urlencoded";
            httpContext.Features.Set<IFormFeature>(new FormFeature(form));
        }

        var pageContext = CreatePageContext(httpContext, page.ModelState);

        return new PageHandlerExecutingContext(
            pageContext,
            Array.Empty<IFilterMetadata>(),
            handlerMethod,
            new Dictionary<string, object?>(),
            page);
    }

    private static PageHandlerExecutedContext CreateExecutedContext(
        PageHandlerExecutingContext executingContext,
        Exception? exception = null)
    {
        var page = (PageModel)executingContext.HandlerInstance;
        var pageContext = CreatePageContext(executingContext.HttpContext, page.ModelState);
        var executed = new PageHandlerExecutedContext(
            pageContext,
            executingContext.Filters,
            executingContext.HandlerMethod,
            page)
        {
            Exception = exception
        };
        return executed;
    }

    private static ExternalApplicationsException CreatePlainApiException(int statusCode, string message) =>
        new(message, statusCode, message, new Dictionary<string, IEnumerable<string>>(), null);

    private static ExternalApplicationsException<ExceptionResponse> CreateTypedApiException(
        ExceptionResponse response,
        int? httpStatusCode = null) =>
        new(
            response.Message,
            httpStatusCode ?? response.StatusCode,
            response.Message,
            new Dictionary<string, IEnumerable<string>>(),
            response,
            null);

    private static ExceptionContext CreateExceptionContext(Exception exception, HttpContext? httpContext = null)
    {
        httpContext ??= CreateHttpContext();
        var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());
        return new ExceptionContext(actionContext, Array.Empty<IFilterMetadata>())
        {
            Exception = exception
        };
    }

    private static FormCollection UploadForm(string fieldId, string? returnUrl = null)
    {
        var fields = new Dictionary<string, StringValues>
        {
            ["handler"] = "UploadFile",
            ["FieldId"] = fieldId
        };
        if (returnUrl is not null)
            fields["ReturnUrl"] = returnUrl;

        return new FormCollection(fields);
    }

    #endregion
}
