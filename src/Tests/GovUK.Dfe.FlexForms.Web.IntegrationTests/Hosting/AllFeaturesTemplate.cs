using System.Text.Json;
using System.Text.Json.Nodes;
using GovUK.Dfe.CoreLibs.Contracts.ExternalApplications.Enums;

namespace GovUK.Dfe.FlexForms.Web.IntegrationTests.Hosting;

/// <summary>
/// The all-features template, from <c>Application.Tests/Fixtures</c>. The Playwright drift check fails when the
/// template the end-to-end tests run against no longer matches it, so journeys here run on the same form.
/// </summary>
public static class AllFeaturesTemplate
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private static readonly Lazy<string> SchemaJson = new(() =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "all-features-template.json")));

    public static string Json => SchemaJson.Value;

    public static Guid TemplateId { get; } =
        Guid.Parse(JsonNode.Parse(SchemaJson.Value)!["templateId"]!.GetValue<string>());

    /// <summary>
    /// Serves a new in-progress application on this template to <paramref name="applicant"/>, and keeps the
    /// answers saved to it as the API does: every page load reads them back from the application's latest
    /// response, so they last only if the application comes back with them. Returns its reference.
    /// </summary>
    public static string StubApplication(StubFlexFormsApi api, TestUser applicant)
    {
        var id = Guid.NewGuid();
        var reference = $"APP-JRNY-{id.ToString("N")[..8].ToUpperInvariant()}";
        var savesPath = $"/v1/applications/{id}/responses";

        var application = IntegrationTestTenant.OpenedApplication(
            id, reference, ApplicationStatus.InProgress, applicant, TemplateId);
        application.TemplateSchema!.JsonSchema = Json;

        api.Respond(
            StubFlexFormsApi.Request("GET", $"/v1/applications/reference/{reference}", applicant),
            () => WithLatestResponse(application, api.Received("POST", savesPath).LastOrDefault()?.Body));
        api.Get($"/v1/templates/{TemplateId}/schema", application.TemplateSchema);
        api.Get($"/v1/applications/{id}/files", Array.Empty<object>());
        api.Respond(
            StubFlexFormsApi.Request("POST", savesPath, applicant),
            new { responseId = Guid.NewGuid(), applicationId = id },
            status: 201);

        return reference;
    }

    private static JsonNode WithLatestResponse(object application, string? lastSave)
    {
        var node = JsonSerializer.SerializeToNode(application, Web)!;
        if (lastSave is not null)
        {
            node["latestResponse"] = new JsonObject
            {
                ["responseId"] = Guid.NewGuid(),
                ["applicationId"] = node["applicationId"]!.DeepClone(),
                ["responseBody"] = JsonNode.Parse(lastSave)!["ResponseBody"]!.DeepClone(),
                ["createdOn"] = DateTime.UtcNow,
            };
        }

        return node;
    }
}
