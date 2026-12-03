using GovUK.Dfe.CoreLibs.Contracts.ExternalApplications.Enums;
using GovUK.Dfe.CoreLibs.Contracts.ExternalApplications.Models.Response;

namespace GovUK.Dfe.FlexForms.Web.IntegrationTests.Hosting;

/// <summary>Stubs for the application endpoints the task list, preview and submitted pages call.</summary>
public static class TestApplications
{
    /// <summary>
    /// Serves <paramref name="reference"/> to <paramref name="viewer"/>, led by <paramref name="leadApplicant"/>
    /// (the viewer, unless given).
    /// </summary>
    public static ApplicationDto StubOpened(
        StubFlexFormsApi api,
        TestUser viewer,
        Guid id,
        string reference,
        ApplicationStatus status,
        Guid? templateId = null,
        TestUser? leadApplicant = null)
    {
        var application = IntegrationTestTenant.OpenedApplication(id, reference, status, leadApplicant ?? viewer, templateId);
        api.Respond(StubFlexFormsApi.Request("GET", $"/v1/applications/reference/{reference}", viewer), application);
        return application;
    }

    /// <summary>
    /// Answers <paramref name="viewer"/>'s request for <paramref name="reference"/> as the API does when the
    /// application is not theirs, or has been deleted: 403.
    /// </summary>
    public static void StubRefused(StubFlexFormsApi api, TestUser viewer, string reference)
        => api.Respond(
            StubFlexFormsApi.Request("GET", $"/v1/applications/reference/{reference}", viewer),
            new { statusCode = 403, message = "You do not have access to this application", exceptionType = "Forbidden" },
            status: 403);
}
