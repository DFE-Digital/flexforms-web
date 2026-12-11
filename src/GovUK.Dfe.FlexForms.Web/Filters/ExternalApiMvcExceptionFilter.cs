using GovUK.Dfe.CoreLibs.Http.Models;
using GovUK.Dfe.FlexForms.Api.Client.Contracts;
using GovUK.Dfe.FlexForms.Web.Services;
using GovUK.Dfe.FlexForms.Web.Telemetry;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Logging;

namespace GovUK.Dfe.FlexForms.Web.Filters
{
    public sealed class ExternalApiMvcExceptionFilter(ILogger<ExternalApiMvcExceptionFilter> logger) : IExceptionFilter
    {
        public void OnException(ExceptionContext context)
        {
            if (context.Exception is not ExternalApplicationsException<ExceptionResponse> ex)
            {
                return;
            }

            var r = ex.Result;
            var errorReference = ErrorReference.GetOrCreate(context.HttpContext, r.ErrorId);

            string? templateId = context.HttpContext.Session.GetString("TemplateId");
            if (r.Context is not null
                && r.Context.TryGetValue(FlexFormsLogContextKeys.TemplateId, out var contextTemplate)
                && contextTemplate is not null)
            {
                templateId = contextTemplate.ToString();
            }

            logger.LogWarning(
                "API exception for MVC action. StatusCode={StatusCode} ErrorId={ErrorId} ApiErrorId={ApiErrorId} CorrelationId={CorrelationId} TenantId={TenantId} UserEmail={UserEmail} TemplateId={TemplateId} ExceptionType={ExceptionType} Message={Message}",
                r.StatusCode,
                errorReference,
                r.ErrorId,
                context.HttpContext.Request.Headers.TryGetValue(CorrelationIdForwardingHandler.HeaderName, out var correlationHeader)
                    ? correlationHeader.ToString()
                    : r.CorrelationId,
                r.TenantId,
                r.UserEmail ?? context.HttpContext.User?.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value,
                templateId,
                r.ExceptionType,
                r.Message);

            var problem = new ProblemDetails
            {
                Title = string.IsNullOrWhiteSpace(r.Message)
                    ? (r.StatusCode is 401 or 403 ? "Access denied" : "API error")
                    : r.Message,
                Status = r.StatusCode,
            };
            // The 6-digit reference to show the user; the API's ErrorId when it sent a valid one.
            problem.Extensions["errorId"] = errorReference;
            problem.Extensions["exceptionType"] = r.ExceptionType;

            if (r.StatusCode is 401 or 403)
            {
                context.Result = new ObjectResult(problem) { StatusCode = r.StatusCode };
                context.ExceptionHandled = true;
                return;
            }

            if (r.StatusCode is 429)
            {
                context.Result = new ObjectResult(problem) { StatusCode = 429 };
                context.ExceptionHandled = true;
                return;
            }

            if (r.StatusCode is 400 or 409)
            {
                context.Result = new BadRequestObjectResult(problem);
                context.ExceptionHandled = true;
                return;
            }

            context.Result = new ObjectResult(problem) { StatusCode = problem.Status ?? 500 };
            context.ExceptionHandled = true;
        }
    }
}


