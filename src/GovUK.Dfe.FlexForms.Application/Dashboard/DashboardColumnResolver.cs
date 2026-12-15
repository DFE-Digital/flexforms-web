using GovUK.Dfe.FlexForms.Domain.Models;

namespace GovUK.Dfe.FlexForms.Application.Dashboard;

/// <summary>
/// Resolved dashboard column ready for rendering.
/// </summary>
public sealed record DashboardColumn(
    string Key,
    string Header,
    DashboardColumnKind Kind,
    string? FieldId,
    int Order,
    IReadOnlyList<string>? FieldIds = null)
{
    public IReadOnlyList<string> ResolvedFieldIds =>
        FieldIds is { Count: > 0 }
            ? FieldIds
            : !string.IsNullOrWhiteSpace(FieldId)
                ? [FieldId]
                : [];
}

public enum DashboardColumnKind
{
    System,
    Field
}

/// <summary>
/// Builds the ordered dashboard column list from the latest template (Policy 1).
/// </summary>
public static class DashboardColumnResolver
{
    public const string SystemReference = "reference";
    public const string SystemDateStarted = "dateStarted";
    public const string SystemDateSubmitted = "dateSubmitted";
    public const string SystemStatus = "status";
    public const string SystemAction = "action";
    public const string SystemLeadApplicantName = "leadApplicantName";
    public const string SystemLeadApplicantEmail = "leadApplicantEmail";

    private static readonly IReadOnlyDictionary<string, string> DefaultSystemHeaders =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [SystemReference] = "Reference number",
            [SystemDateStarted] = "Date started",
            [SystemDateSubmitted] = "Date submitted",
            [SystemStatus] = "Status",
            [SystemAction] = "Action",
            [SystemLeadApplicantName] = "Lead applicant",
            [SystemLeadApplicantEmail] = "Lead applicant email"
        };

    /// <summary>
    /// Default system-only layout when the template has no <c>dashboard</c> node.
    /// </summary>
    public static IReadOnlyList<DashboardColumn> DefaultColumns { get; } =
    [
        new(SystemReference, DefaultSystemHeaders[SystemReference], DashboardColumnKind.System, null, 10),
        new(SystemDateStarted, DefaultSystemHeaders[SystemDateStarted], DashboardColumnKind.System, null, 20),
        new(SystemDateSubmitted, DefaultSystemHeaders[SystemDateSubmitted], DashboardColumnKind.System, null, 30),
        new(SystemStatus, DefaultSystemHeaders[SystemStatus], DashboardColumnKind.System, null, 40),
        new(SystemAction, DefaultSystemHeaders[SystemAction], DashboardColumnKind.System, null, 50)
    ];

    public static IReadOnlyList<DashboardColumn> Resolve(FormTemplate? template)
    {
        var configured = template?.Dashboard?.Columns;
        if (configured is null || configured.Count == 0)
            return DefaultColumns;

        var resolved = new List<DashboardColumn>();
        // Column keys are used as dictionary keys when rendering rows, so a column listed twice in
        // the template (same field or system id) must only appear once. First definition wins.
        var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var customFieldCount = 0;

        for (var index = 0; index < configured.Count; index++)
        {
            var definition = configured[index];
            var order = definition.Order ?? ((index + 1) * 10);
            var kind = ResolveKind(definition);

            if (kind == DashboardColumnKind.Field)
            {
                var fieldIds = ResolveFieldIds(definition);
                if (fieldIds.Count == 0)
                    continue;

                if (customFieldCount >= DashboardConfiguration.MaxCustomFieldColumns)
                    continue;

                var primaryFieldId = fieldIds[0];
                var fieldKey = fieldIds.Count == 1
                    ? $"field:{primaryFieldId}"
                    : $"field:{string.Join("|", fieldIds)}";
                if (!seenKeys.Add(fieldKey))
                    continue;

                customFieldCount++;
                var header = string.IsNullOrWhiteSpace(definition.Header)
                    ? primaryFieldId
                    : definition.Header.Trim();

                resolved.Add(new DashboardColumn(
                    Key: fieldKey,
                    Header: header,
                    Kind: DashboardColumnKind.Field,
                    FieldId: primaryFieldId,
                    Order: order,
                    FieldIds: fieldIds));
                continue;
            }

            var systemId = definition.Id?.Trim();
            if (string.IsNullOrWhiteSpace(systemId)
                || !DefaultSystemHeaders.TryGetValue(systemId, out var defaultHeader)
                || !seenKeys.Add(systemId))
            {
                continue;
            }

            var systemHeader = string.IsNullOrWhiteSpace(definition.Header)
                ? defaultHeader
                : definition.Header.Trim();

            resolved.Add(new DashboardColumn(
                Key: systemId,
                Header: systemHeader,
                Kind: DashboardColumnKind.System,
                FieldId: null,
                Order: order));
        }

        if (resolved.Count == 0)
            return DefaultColumns;

        // If the author only listed field columns, keep default system columns and merge by order.
        if (resolved.All(c => c.Kind == DashboardColumnKind.Field))
        {
            resolved.AddRange(DefaultColumns);
        }
        else if (!resolved.Any(c => c.Kind == DashboardColumnKind.System && c.Key == SystemAction))
        {
            // Always keep an Action column so rows remain usable.
            var maxOrder = resolved.Max(c => c.Order);
            resolved.Add(new DashboardColumn(
                SystemAction,
                DefaultSystemHeaders[SystemAction],
                DashboardColumnKind.System,
                null,
                maxOrder + 10));
        }

        return resolved
            .OrderBy(c => c.Order)
            .ThenBy(c => c.Key, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static DashboardColumnKind ResolveKind(DashboardColumnDefinition definition)
    {
        if (!string.IsNullOrWhiteSpace(definition.Type))
        {
            if (string.Equals(definition.Type, "system", StringComparison.OrdinalIgnoreCase))
                return DashboardColumnKind.System;

            if (string.Equals(definition.Type, "field", StringComparison.OrdinalIgnoreCase))
                return DashboardColumnKind.Field;
        }

        if (!string.IsNullOrWhiteSpace(definition.FieldId)
            || definition.FieldIds?.Any(f => !string.IsNullOrWhiteSpace(f)) == true)
            return DashboardColumnKind.Field;

        return DashboardColumnKind.System;
    }

    private static IReadOnlyList<string> ResolveFieldIds(DashboardColumnDefinition definition)
    {
        if (definition.FieldIds is { Count: > 0 })
        {
            var resolved = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in definition.FieldIds)
            {
                if (string.IsNullOrWhiteSpace(entry))
                    continue;

                var trimmed = entry.Trim();
                if (seen.Add(trimmed))
                    resolved.Add(trimmed);
            }

            if (resolved.Count > 0)
                return resolved;
        }

        return !string.IsNullOrWhiteSpace(definition.FieldId)
            ? [definition.FieldId.Trim()]
            : [];
    }
}
