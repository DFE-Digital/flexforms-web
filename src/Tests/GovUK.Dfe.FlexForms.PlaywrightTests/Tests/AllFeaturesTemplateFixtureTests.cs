using System.Text.Json;
using System.Text.Json.Nodes;
using GovUK.Dfe.FlexForms.PlaywrightTests.Api;
using GovUK.Dfe.FlexForms.PlaywrightTests.Infrastructure;

namespace GovUK.Dfe.FlexForms.PlaywrightTests.Tests;

/// <summary>
/// The in-process journey tests in Application.Tests serve <c>Fixtures/all-features-template.json</c> instead of calling an
/// environment, so the copy must stay the same as the template these journeys run against (<c>TEMPLATE_ID</c>).
/// When it differs, this test saves the live template next to its other artefacts and says how to refresh the copy.
/// </summary>
[TestFixture(Description = "All-features template fixture")]
public sealed class AllFeaturesTemplateFixtureTests : PlaywrightTestBase
{
    private const string FixtureName = "all-features-template.json";
    private const string RepositoryPath = $"src/Tests/GovUK.Dfe.FlexForms.Application.Tests/Fixtures/{FixtureName}";

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    [TestCase(TestName = "The checked-in all-features template matches the template the journeys run against")]
    public async Task CheckedInTemplateMatchesTheLiveTemplateAsync()
    {
        var liveJson = await Templates.GetLatestSchemaJsonAsync(AdminApiClient, ApiConfig.TemplateId);
        var live = JsonNode.Parse(liveJson);
        var fixturePath = Path.Combine(AppContext.BaseDirectory, "Fixtures", FixtureName);

        if (!File.Exists(fixturePath))
        {
            Assert.Fail($"There is no {RepositoryPath} yet. {RefreshInstructions(SaveLiveTemplate(live))}");
        }

        var checkedIn = JsonNode.Parse(await File.ReadAllTextAsync(fixturePath));
        if (!JsonNode.DeepEquals(checkedIn, live))
        {
            Assert.Fail(
                $"{RepositoryPath} no longer matches template {ApiConfig.TemplateId} on {ApiConfig.BaseUrl}. " +
                $"First difference: {FirstDifference(checkedIn, live, "$") ?? "(none found)"}. " +
                RefreshInstructions(SaveLiveTemplate(live)));
        }
    }

    private static string SaveLiveTemplate(JsonNode? live)
    {
        var path = Path.Combine(CurrentTestArtifactsDirectory(), FixtureName);
        File.WriteAllText(path, live?.ToJsonString(Indented) + Environment.NewLine);
        return path;
    }

    private static string RefreshInstructions(string savedPath) =>
        $"The live template has been saved to {savedPath} (in CI, the playwright-results artifact). " +
        $"If the template change is intended, replace {RepositoryPath} with that file, check it holds nothing that " +
        "should not be public, and run the in-process journey tests before committing.";

    /// <summary>The JSON path of the first value that differs, so the failure points at the change.</summary>
    private static string? FirstDifference(JsonNode? expected, JsonNode? actual, string path)
    {
        switch (expected, actual)
        {
            case (JsonObject e, JsonObject a):
                foreach (var name in e.Select(p => p.Key).Union(a.Select(p => p.Key)))
                {
                    var childPath = $"{path}.{name}";
                    if (!e.ContainsKey(name) || !a.ContainsKey(name))
                    {
                        return $"{childPath} is {(e.ContainsKey(name) ? "missing from the live template" : "new in the live template")}";
                    }

                    if (FirstDifference(e[name], a[name], childPath) is { } difference)
                    {
                        return difference;
                    }
                }

                return null;
            case (JsonArray e, JsonArray a):
                for (var i = 0; i < Math.Max(e.Count, a.Count); i++)
                {
                    if (i >= e.Count || i >= a.Count)
                    {
                        return $"{path} has {e.Count} items checked in and {a.Count} live";
                    }

                    if (FirstDifference(e[i], a[i], $"{path}[{i}]") is { } difference)
                    {
                        return difference;
                    }
                }

                return null;
            default:
                return JsonNode.DeepEquals(expected, actual)
                    ? null
                    : $"{path} is {expected?.ToJsonString() ?? "null"} checked in and {actual?.ToJsonString() ?? "null"} live";
        }
    }
}
