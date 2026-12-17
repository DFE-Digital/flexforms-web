using System.Reflection;
using GovUK.Dfe.CoreLibs.Contracts.ExternalApplications.Models.Response;
using GovUK.Dfe.FlexForms.Api.Client.Contracts;

namespace GovUK.Dfe.FlexForms.Application.Admin;

/// <summary>One row of the Ledger's versions panel.</summary>
/// <param name="Status"><c>Pass</c>, <c>Warn</c> (drift) or <c>Unknown</c> (the service did not report one).</param>
public sealed record LedgerVersionRow(string Component, string? Version, string Source, string Status, string? Detail);

public sealed record LedgerVersionsView(DateTimeOffset GeneratedAtUtc, IReadOnlyList<LedgerVersionRow> Rows, bool Drift);

/// <summary>
/// What every part of the platform runs: Web itself, the API client and contracts Web was built with, the API and
/// the contracts it was built with, and each service's reported version. Contracts that differ between Web and the
/// API is drift: a DTO change one side has and the other has not, which is how silent field losses start.
/// </summary>
public static class LedgerVersions
{
    public static LedgerVersionsView Build(LedgerPlatformHealthDto health, LedgerServicesDto? services) =>
        Build(health, services, Of(Assembly.GetEntryAssembly()), Of(typeof(IPlatformLedgerClient).Assembly), Of(typeof(LedgerPlatformHealthDto).Assembly));

    internal static LedgerVersionsView Build(
        LedgerPlatformHealthDto health,
        LedgerServicesDto? services,
        string? webVersion,
        string? clientVersion,
        string? webContracts)
    {
        var contractsDrift = webContracts is not null && health.ContractsVersion is not null
            && !string.Equals(webContracts, health.ContractsVersion, StringComparison.OrdinalIgnoreCase);
        var clientBehind = clientVersion is not null && health.ApiVersion is not null && IsOlder(clientVersion, health.ApiVersion);

        var rows = new List<LedgerVersionRow>
        {
            new("Web", webVersion, "this site", webVersion is null ? "Unknown" : "Pass", null),
            new("API", health.ApiVersion, "API health", health.ApiVersion is null ? "Unknown" : "Pass", null),
            new("API client in Web", clientVersion, "this site", clientVersion is null ? "Unknown" : clientBehind ? "Warn" : "Pass",
                clientBehind ? "Older than the API: endpoints or fields added since are not used by Web yet." : null),
            new("Contracts in Web", webContracts, "this site", webContracts is null ? "Unknown" : contractsDrift ? "Warn" : "Pass",
                contractsDrift ? $"The API was built with {health.ContractsVersion}." : null),
            new("Contracts in API", health.ContractsVersion, "API health", health.ContractsVersion is null ? "Unknown" : contractsDrift ? "Warn" : "Pass",
                health.ContractsVersion is null ? "The API does not report it yet (needs an API build with the Ledger maintenance views)." : null),
        };

        foreach (var s in services?.Services ?? [])
        {
            if (s.Key is "api" or "web" or "redis" or "service-bus") continue;
            rows.Add(new LedgerVersionRow(s.Name, s.Version, "health check", s.Version is null ? "Unknown" : "Pass",
                s.Version is null ? "Its health check does not report a version." : null));
        }

        return new LedgerVersionsView(DateTimeOffset.UtcNow, rows, contractsDrift || clientBehind);
    }

    internal static string? Of(Assembly? assembly)
    {
        var version = assembly?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? assembly?.GetName().Version?.ToString();
        var plus = version?.IndexOf('+') ?? -1;
        return plus > 0 ? version![..plus] : version;
    }

    /// <summary>
    /// True when the client is an older line than the API. Api.Client versions (0.0.x) and API versions (x.y.z) are
    /// separate series, so this only compares when both parse and share a major version; otherwise it says nothing.
    /// </summary>
    internal static bool IsOlder(string client, string api)
    {
        static Version? Parse(string v) => Version.TryParse(v.Split('-')[0], out var p) ? p : null;
        var c = Parse(client);
        var a = Parse(api);
        return c is not null && a is not null && c.Major == a.Major && c.Major > 0 && c < a;
    }
}
