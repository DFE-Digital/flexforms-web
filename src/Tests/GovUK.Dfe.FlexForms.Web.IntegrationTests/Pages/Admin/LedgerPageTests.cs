using System.Text.Json;
using GovUK.Dfe.FlexForms.Web.IntegrationTests.Hosting;

namespace GovUK.Dfe.FlexForms.Web.IntegrationTests.Pages.Admin;

/// <summary>
/// The Ledger's date filters through the whole Web host, model binding included: the days the browser asks
/// for are the days the API is asked for. GovUk.Frontend.AspNetCore binds DateOnly from day/month/year parts,
/// so a DateOnly handler parameter would silently drop <c>?from=yyyy-MM-dd</c>.
/// </summary>
public sealed class LedgerPageTests(FlexFormsWebHost host) : IClassFixture<FlexFormsWebHost>
{
    private const string OverviewPath = "/v1/admin/platform/ledger/overview";
    private const string ChangesPath = "/v1/admin/platform/ledger/config-changes";

    private static readonly TestUser SuperAdmin = new(
        "ledger.superadmin@alpha.example", "Sam", "SuperAdmin", ["SuperAdmin"], []);

    [Fact]
    public async Task Overview_WithACustomRange_ShouldAskTheApiForThoseDays()
    {
        host.Api.Respond(StubFlexFormsApi.Request("GET", OverviewPath), Overview("custom"));
        using var client = await host.SignInAsync(SuperAdmin);
        var before = host.Api.Received("GET", OverviewPath).Count;

        using var response = await client.GetAsync("/ledger?handler=Overview&from=2025-12-18&to=2026-12-17");

        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {body}");
        var sent = host.Api.Received("GET", OverviewPath).Skip(before).Single();
        Assert.Equal("2025-12-18", sent.Query!["from"].Single());
        Assert.Equal("2026-12-17", sent.Query!["to"].Single());
        Assert.False(sent.Query!.ContainsKey("range"));
        using var json = JsonDocument.Parse(body);
        Assert.Equal("custom", json.RootElement.GetProperty("range").GetString());
    }

    [Fact]
    public async Task ConfigChanges_WithDates_ShouldAskTheApiForThoseDays()
    {
        host.Api.Respond(
            StubFlexFormsApi.Request("GET", ChangesPath),
            new { generatedAtUtc = DateTimeOffset.UtcNow, changes = Array.Empty<object>(), hasMore = false });
        using var client = await host.SignInAsync(SuperAdmin);
        var before = host.Api.Received("GET", ChangesPath).Count;

        using var response = await client.GetAsync("/ledger?handler=ConfigChanges&from=2026-11-01&to=2026-11-30");

        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {body}");
        var sent = host.Api.Received("GET", ChangesPath).Skip(before).Single();
        Assert.StartsWith("2026-11-01", sent.Query!["from"].Single());
        Assert.StartsWith("2026-11-30", sent.Query!["to"].Single());
    }

    private static object Overview(string range) => new
    {
        range,
        generatedAtUtc = DateTimeOffset.UtcNow,
        tenantCount = 1,
        activeMemberCount = 1,
        tenantAdminCount = 1,
        templateCount = 1,
        liveTemplateCount = 1,
        applicationsCreated = 0,
        applicationsSubmitted = 0,
        previousApplicationsCreated = 0,
        previousApplicationsSubmitted = 0,
        series = Array.Empty<object>(),
        unavailableTenants = Array.Empty<string>(),
    };
}
