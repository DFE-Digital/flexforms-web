using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;

namespace GovUK.Dfe.FlexForms.Application.Dashboard;

/// <summary>
/// Reads plain-text display values from an application response body for dashboard cells.
/// </summary>
public static class DashboardAnswerReader
{
    /// <summary>
    /// Parses <paramref name="responseBody"/> (plain JSON or base64 JSON) into a field map.
    /// </summary>
    public static IReadOnlyDictionary<string, object> ParseFormData(string? responseBody)
    {
        if (string.IsNullOrWhiteSpace(responseBody))
            return new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

        var json = DecodeResponseBody(responseBody);
        if (string.IsNullOrWhiteSpace(json))
            return new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

        try
        {
            var raw = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json);
            if (raw is null || raw.Count == 0)
                return new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

            var formData = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            foreach (var (key, element) in raw)
            {
                if (key.StartsWith("TaskStatus_", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (element.ValueKind == JsonValueKind.Object
                    && element.TryGetProperty("value", out var valueElement))
                {
                    formData[key] = GetJsonElementValue(valueElement);
                }
                else
                {
                    formData[key] = GetJsonElementValue(element);
                }
            }

            return formData;
        }
        catch
        {
            return new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// Returns a plain-text value suitable for a GOV.UK table cell (no HTML).
    /// Supports top-level fields, dotted paths (<c>field.property</c>), and fields
    /// nested inside multi-collection-flow item arrays.
    /// </summary>
    public static string GetDisplayValue(string fieldPath, IReadOnlyDictionary<string, object> formData) =>
        string.Join(", ", GetDisplayValues(fieldPath, formData));

    /// <summary>
    /// Returns one or more plain-text display values for a single field path.
    /// Arrays (such as checkboxes or repeatable-list items) return one entry per non-empty item.
    /// </summary>
    /// <param name="derivedItemIds">
    /// Optional: for each derived collection flow field id, the ids of the items its source list currently holds,
    /// in source-list order (see <see cref="DashboardDerivedItems"/>). When a flow is listed, its answers are read in
    /// that order and answers stored for items no longer in the source list are ignored. Flows not listed fall back
    /// to every stored <c>{flowFieldId}_data_{itemId}</c> entry in storage order.
    /// </param>
    public static IReadOnlyList<string> GetDisplayValues(
        string fieldPath,
        IReadOnlyDictionary<string, object> formData,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? derivedItemIds = null)
    {
        if (string.IsNullOrWhiteSpace(fieldPath))
            return [];

        // Exact key match (rare, but keep behaviour for odd keys containing dots).
        if (!fieldPath.Contains('[') && formData.TryGetValue(fieldPath, out var exact) && exact is not null)
            return FormatValues(exact);

        var pathSegments = ParseFieldPath(fieldPath);
        if (pathSegments.Count == 0)
            return [];

        var first = pathSegments[0];
        var remainder = pathSegments.Skip(1).ToList();

        if (formData.TryGetValue(first.Name, out var topLevel) && topLevel is not null)
        {
            if (TryGetCollectionItems(topLevel, out var items))
            {
                items = ApplyItemIndex(items, first.Index);

                // detailsOfIncomingTrust[0].incomingTrustsSearch-field-flow.name
                if (remainder.Count == 0)
                    return FormatCollectionItemValues(items);

                var nested = remainder[0];
                var nestedPropertyPath = remainder.Skip(1).Select(s => s.Name).ToList();
                return CollectFromItems(items, nested.Name, nestedPropertyPath, nested.Index);
            }

            var propertyPath = remainder.Select(s => s.Name).ToList();
            return FormatValuesWithPath(topLevel, propertyPath);
        }

        // Derived collection flow entries stored as {flowFieldId}_data_{itemId}.
        if (TryGetDerivedCollectionItems(formData, first.Name, derivedItemIds, out var derivedItems))
        {
            derivedItems = ApplyItemIndex(derivedItems, first.Index);

            if (remainder.Count == 0)
                return FormatCollectionItemValues(derivedItems);

            var nested = remainder[0];
            var nestedPropertyPath = remainder.Skip(1).Select(s => s.Name).ToList();
            return CollectFromItems(derivedItems, nested.Name, nestedPropertyPath, nested.Index);
        }

        // Field lives inside a collection item (e.g. incomingTrustsSearch-field-flow.name).
        var propertyPathRemainder = remainder.Select(s => s.Name).ToList();
        return CollectFromAllCollections(formData, first.Name, propertyPathRemainder, derivedItemIds, first.Index);
    }

    /// <summary>
    /// Returns display values across one or more candidate field paths.
    /// When all paths target fields inside the same repeatable list or derived collection flow
    /// (e.g. <c>visitOrganisations.*</c>), each item is evaluated in order and contributes all of
    /// its non-empty matching fields in <paramref name="fieldPaths"/> order.
    /// </summary>
    public static IReadOnlyList<string> GetDisplayValues(
        IReadOnlyList<string> fieldPaths,
        IReadOnlyDictionary<string, object> formData,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? derivedItemIds = null)
    {
        if (fieldPaths is null || fieldPaths.Count == 0)
            return [];

        if (fieldPaths.Count == 1)
            return GetDisplayValues(fieldPaths[0], formData, derivedItemIds);

        if (TryGetSharedCollectionValues(fieldPaths, formData, derivedItemIds, out var sharedValues))
            return sharedValues;

        var values = new List<string>();
        foreach (var path in fieldPaths)
        {
            values.AddRange(GetDisplayValues(path, formData, derivedItemIds));
        }

        return values;
    }

    private static bool TryGetSharedCollectionValues(
        IReadOnlyList<string> fieldPaths,
        IReadOnlyDictionary<string, object> formData,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? derivedItemIds,
        out IReadOnlyList<string> values)
    {
        values = [];

        var parsed = new List<List<FieldPathSegment>>(fieldPaths.Count);
        string? collectionName = null;
        int? collectionIndex = null;

        foreach (var path in fieldPaths)
        {
            var segments = ParseFieldPath(path);
            if (segments.Count < 2)
                return false;

            if (collectionName is null)
            {
                collectionName = segments[0].Name;
                collectionIndex = segments[0].Index;
            }
            else if (!string.Equals(collectionName, segments[0].Name, StringComparison.OrdinalIgnoreCase)
                || collectionIndex != segments[0].Index)
            {
                return false;
            }

            parsed.Add(segments);
        }

        IReadOnlyList<IReadOnlyDictionary<string, object>> items;
        if (collectionName is null)
            return false;

        if (formData.TryGetValue(collectionName, out var topLevel)
            && topLevel is not null
            && TryGetCollectionItems(topLevel, out var directItems))
        {
            items = directItems;
        }
        else if (TryGetDerivedCollectionItems(formData, collectionName, derivedItemIds, out var derivedItems))
        {
            items = derivedItems;
        }
        else
        {
            return false;
        }

        items = ApplyItemIndex(items, collectionIndex);
        var result = new List<string>();

        foreach (var item in items)
        {
            foreach (var segments in parsed)
            {
                var nested = segments[1];
                if (!TryGetItemValue(item, nested.Name, out var fieldRaw) || fieldRaw is null)
                    continue;

                if (nested.Index is int index)
                {
                    if (!TrySelectIndexedValue(fieldRaw, index, out fieldRaw) || fieldRaw is null)
                        continue;
                }

                var propertyPath = segments.Skip(2).Select(s => s.Name).ToList();
                var itemValues = FormatValuesWithPath(fieldRaw, propertyPath);
                if (itemValues.Count > 0)
                    result.AddRange(itemValues);
            }
        }

        values = result;
        return true;
    }

    private const string DerivedDataKeySeparator = "_data_";

    private static readonly IReadOnlyDictionary<string, object> EmptyItem =
        new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

    private static bool TryGetDerivedCollectionItems(
        IReadOnlyDictionary<string, object> formData,
        string flowFieldId,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? derivedItemIds,
        out IReadOnlyList<IReadOnlyDictionary<string, object>> items)
    {
        if (derivedItemIds is not null && derivedItemIds.TryGetValue(flowFieldId, out var currentIds))
        {
            items = ReadCurrentDerivedItems(formData, flowFieldId, currentIds);
            return true;
        }

        var prefix = $"{flowFieldId}{DerivedDataKeySeparator}";
        var parsed = new List<IReadOnlyDictionary<string, object>>();

        foreach (var (key, raw) in formData)
        {
            if (key.Length <= prefix.Length
                || !key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (TryParseItem(raw, out var item))
                parsed.Add(item);
        }

        if (parsed.Count == 0)
        {
            items = Array.Empty<IReadOnlyDictionary<string, object>>();
            return false;
        }

        items = parsed;
        return true;
    }

    /// <summary>
    /// One entry per item the flow's source list holds now, in source-list order. An item with no saved answers
    /// is an empty entry, so item-number paths (<c>flow[0]</c>) still point at the source item in that position.
    /// Answers saved for items that have since left the source list are not read.
    /// </summary>
    private static IReadOnlyList<IReadOnlyDictionary<string, object>> ReadCurrentDerivedItems(
        IReadOnlyDictionary<string, object> formData,
        string flowFieldId,
        IReadOnlyList<string> currentItemIds)
    {
        var items = new List<IReadOnlyDictionary<string, object>>(currentItemIds.Count);
        foreach (var itemId in currentItemIds)
        {
            var key = $"{flowFieldId}{DerivedDataKeySeparator}{itemId}";
            items.Add(formData.TryGetValue(key, out var raw) && TryParseItem(raw, out var item) ? item : EmptyItem);
        }

        return items;
    }

    private static bool TryGetDerivedFlowFieldId(string key, out string flowFieldId)
    {
        flowFieldId = string.Empty;
        var sepIndex = key.IndexOf(DerivedDataKeySeparator, StringComparison.OrdinalIgnoreCase);
        if (sepIndex <= 0 || sepIndex + DerivedDataKeySeparator.Length >= key.Length)
            return false;

        flowFieldId = key[..sepIndex];
        return true;
    }

    private static IReadOnlyList<string> CollectFromAllCollections(
        IReadOnlyDictionary<string, object> formData,
        string fieldId,
        IReadOnlyList<string> propertyPath,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? derivedItemIds,
        int? collectionItemIndex = null)
    {
        var values = new List<string>();

        foreach (var (key, raw) in formData)
        {
            if (TryGetCollectionItems(raw, out var items))
            {
                items = ApplyItemIndex(items, collectionItemIndex);

                foreach (var item in items)
                {
                    if (!TryGetItemValue(item, fieldId, out var fieldRaw) || fieldRaw is null)
                        continue;

                    values.AddRange(FormatValuesWithPath(fieldRaw, propertyPath));
                }

                continue;
            }

            // Flows with known current items are read below, in source-list order.
            if (collectionItemIndex is null
                && TryGetDerivedFlowFieldId(key, out var derivedFlowFieldId)
                && derivedItemIds?.ContainsKey(derivedFlowFieldId) != true
                && TryParseItem(raw, out var derivedItem)
                && TryGetItemValue(derivedItem, fieldId, out var derivedFieldRaw)
                && derivedFieldRaw is not null)
            {
                values.AddRange(FormatValuesWithPath(derivedFieldRaw, propertyPath));
            }
        }

        if (collectionItemIndex is null && derivedItemIds is not null)
        {
            foreach (var (flowFieldId, currentIds) in derivedItemIds)
            {
                var items = ReadCurrentDerivedItems(formData, flowFieldId, currentIds);
                values.AddRange(CollectFromItems(items, fieldId, propertyPath));
            }
        }

        return values;
    }

    private static IReadOnlyList<string> CollectFromItems(
        IReadOnlyList<IReadOnlyDictionary<string, object>> items,
        string fieldId,
        IReadOnlyList<string> propertyPath,
        int? fieldValueIndex = null)
    {
        var values = new List<string>();
        foreach (var item in items)
        {
            if (!TryGetItemValue(item, fieldId, out var fieldRaw) || fieldRaw is null)
                continue;

            if (fieldValueIndex is int index)
            {
                if (!TrySelectIndexedValue(fieldRaw, index, out fieldRaw) || fieldRaw is null)
                    continue;
            }

            values.AddRange(FormatValuesWithPath(fieldRaw, propertyPath));
        }

        return values;
    }

    private readonly record struct FieldPathSegment(string Name, int? Index);

    private static List<FieldPathSegment> ParseFieldPath(string fieldPath)
    {
        var segments = new List<FieldPathSegment>();
        foreach (var segment in fieldPath.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!TryParseIndexedSegment(segment, out var name, out var index))
                continue;

            if (!string.IsNullOrWhiteSpace(name))
                segments.Add(new FieldPathSegment(name, index));
        }

        return segments;
    }

    private static bool TryParseIndexedSegment(string segment, out string name, out int? index)
    {
        index = null;
        name = segment;
        var open = segment.IndexOf('[');
        if (open < 0)
            return true;

        var close = segment.LastIndexOf(']');
        if (close <= open)
            return true;

        name = segment[..open];
        var indexText = segment[(open + 1)..close].Trim();
        if (int.TryParse(indexText, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) && parsed >= 0)
            index = parsed;

        return !string.IsNullOrWhiteSpace(name);
    }

    private static IReadOnlyList<IReadOnlyDictionary<string, object>> ApplyItemIndex(
        IReadOnlyList<IReadOnlyDictionary<string, object>> items,
        int? index)
    {
        if (index is null)
            return items;

        if (index.Value < 0 || index.Value >= items.Count)
            return Array.Empty<IReadOnlyDictionary<string, object>>();

        return new[] { items[index.Value] };
    }

    private static bool TrySelectIndexedValue(object raw, int index, out object? selected)
    {
        selected = null;
        if (!TryGetCollectionItems(raw, out var items))
            return false;

        if (index < 0 || index >= items.Count)
            return false;

        selected = items[index];
        return true;
    }

    private static IReadOnlyList<string> FormatCollectionItemValues(IReadOnlyList<IReadOnlyDictionary<string, object>> items)
    {
        var values = new List<string>();
        foreach (var item in items)
        {
            foreach (var preferred in new[] { "name", "title", "label" })
            {
                if (TryGetItemValue(item, preferred, out var raw) && raw is not null)
                {
                    var formatted = FormatValues(raw);
                    if (formatted.Count > 0)
                    {
                        values.AddRange(formatted);
                        break;
                    }
                }
            }
        }

        return values;
    }

    private static bool TryGetCollectionItems(
        object? raw,
        out IReadOnlyList<IReadOnlyDictionary<string, object>> items)
    {
        items = Array.Empty<IReadOnlyDictionary<string, object>>();
        if (raw is null)
            return false;

        if (raw is string s)
        {
            var trimmed = NormalizeJsonText(s);
            if (!trimmed.StartsWith('['))
                return false;

            try
            {
                using var doc = JsonDocument.Parse(trimmed);
                if (doc.RootElement.ValueKind != JsonValueKind.Array)
                    return false;

                items = ParseItemArray(doc.RootElement);
                return items.Count > 0 || doc.RootElement.GetArrayLength() == 0;
            }
            catch
            {
                return false;
            }
        }

        if (raw is JsonElement je)
        {
            if (je.ValueKind == JsonValueKind.Array)
            {
                items = ParseItemArray(je);
                return true;
            }

            if (je.ValueKind == JsonValueKind.String)
                return TryGetCollectionItems(je.GetString(), out items);

            return false;
        }

        if (raw is IEnumerable<object> list)
        {
            var parsed = new List<IReadOnlyDictionary<string, object>>();
            foreach (var entry in list)
            {
                if (TryParseItem(entry, out var item))
                    parsed.Add(item);
            }

            if (parsed.Count == 0)
                return false;

            items = parsed;
            return true;
        }

        return false;
    }

    private static IReadOnlyList<IReadOnlyDictionary<string, object>> ParseItemArray(JsonElement array)
    {
        var items = new List<IReadOnlyDictionary<string, object>>();
        foreach (var element in array.EnumerateArray())
        {
            if (TryParseItem(GetJsonElementValue(element), out var item))
                items.Add(item);
        }

        return items;
    }

    private static bool TryParseItem(object? raw, out IReadOnlyDictionary<string, object> item)
    {
        item = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        if (raw is null)
            return false;

        if (raw is IReadOnlyDictionary<string, object> dict)
        {
            item = dict;
            return true;
        }

        if (raw is Dictionary<string, object> mutable)
        {
            item = mutable;
            return true;
        }

        if (raw is JsonElement je)
        {
            if (je.ValueKind == JsonValueKind.Object)
            {
                item = JsonElementToDictionary(je);
                return true;
            }

            if (je.ValueKind == JsonValueKind.String)
                return TryParseItem(je.GetString(), out item);

            return false;
        }

        if (raw is string s)
        {
            var trimmed = NormalizeJsonText(s);
            if (!trimmed.StartsWith('{'))
                return false;

            try
            {
                using var doc = JsonDocument.Parse(trimmed);
                if (doc.RootElement.ValueKind != JsonValueKind.Object)
                    return false;

                item = JsonElementToDictionary(doc.RootElement);
                return true;
            }
            catch
            {
                return false;
            }
        }

        return false;
    }

    private static Dictionary<string, object> JsonElementToDictionary(JsonElement element)
    {
        var dict = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        foreach (var prop in element.EnumerateObject())
        {
            if (prop.Value.ValueKind == JsonValueKind.Object
                && prop.Value.TryGetProperty("value", out var wrapped))
            {
                dict[prop.Name] = GetJsonElementValue(wrapped);
            }
            else
            {
                dict[prop.Name] = GetJsonElementValue(prop.Value);
            }
        }

        return dict;
    }

    private static bool TryGetItemValue(
        IReadOnlyDictionary<string, object> item,
        string fieldId,
        out object? value)
    {
        if (item.TryGetValue(fieldId, out value) && value is not null)
            return true;

        value = null;
        return false;
    }

    private static IReadOnlyList<string> FormatValuesWithPath(object raw, IReadOnlyList<string> propertyPath)
    {
        if (propertyPath.Count == 0)
            return FormatValues(raw);

        var current = raw;
        foreach (var segment in propertyPath)
        {
            if (!TryGetProperty(current, segment, out var next) || next is null)
                return [];

            current = next;
        }

        return FormatValues(current);
    }

    private static bool TryGetProperty(object raw, string propertyName, out object? value)
    {
        value = null;

        if (raw is IReadOnlyDictionary<string, object> dict)
            return dict.TryGetValue(propertyName, out value) && value is not null;

        if (raw is Dictionary<string, object> mutable)
            return mutable.TryGetValue(propertyName, out value) && value is not null;

        var text = raw switch
        {
            string s => s,
            JsonElement je when je.ValueKind == JsonValueKind.String => je.GetString(),
            JsonElement je when je.ValueKind == JsonValueKind.Object => je.GetRawText(),
            _ => Convert.ToString(raw)
        };

        if (string.IsNullOrWhiteSpace(text))
            return false;

        var trimmed = NormalizeJsonText(text);
        if (!trimmed.StartsWith('{') && !trimmed.StartsWith('['))
            return false;

        try
        {
            using var doc = JsonDocument.Parse(trimmed);
            if (doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty(propertyName, out var prop))
            {
                value = GetJsonElementValue(prop);
                return true;
            }
        }
        catch
        {
            // ignore
        }

        return false;
    }

    private static string DecodeResponseBody(string responseBody)
    {
        try
        {
            var decodedBytes = Convert.FromBase64String(responseBody);
            return Encoding.UTF8.GetString(decodedBytes);
        }
        catch
        {
            return responseBody;
        }
    }

    /// <summary>
    /// Complex autocomplete values are often stored HTML-encoded (e.g. <c>&amp;quot;</c>).
    /// </summary>
    private static string NormalizeJsonText(string value)
    {
        var decoded = WebUtility.HtmlDecode(value)?.Trim() ?? string.Empty;
        // Some payloads are double-encoded.
        if (decoded.Contains("&quot;", StringComparison.Ordinal)
            || decoded.Contains("&#", StringComparison.Ordinal))
        {
            decoded = WebUtility.HtmlDecode(decoded)?.Trim() ?? decoded;
        }

        return decoded;
    }

    private static object GetJsonElementValue(JsonElement element) =>
        element.ValueKind switch
        {
            JsonValueKind.String => element.GetString() ?? string.Empty,
            JsonValueKind.Number => element.TryGetInt64(out var l) ? l : element.GetDouble(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Null => string.Empty,
            JsonValueKind.Array => element.EnumerateArray()
                .Select(GetJsonElementValue)
                .ToList(),
            JsonValueKind.Object => element.GetRawText(),
            _ => element.ToString()
        };

    private static IReadOnlyList<string> FormatValues(object raw)
    {
        switch (raw)
        {
            case string s:
                return FormatScalarValues(s);
            case bool b:
                return [b ? "Yes" : "No"];
            case IEnumerable<object> list:
                return list.SelectMany(FormatValues).Where(v => !string.IsNullOrWhiteSpace(v)).ToList();
            case JsonElement je:
                return FormatValues(GetJsonElementValue(je));
            default:
                return FormatScalarValues(Convert.ToString(raw) ?? string.Empty);
        }
    }

    private static IReadOnlyList<string> FormatScalarValues(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return [];

        var trimmed = NormalizeJsonText(value);
        if (string.IsNullOrWhiteSpace(trimmed) || IsPlaceholder(trimmed))
            return [];
        if (trimmed.StartsWith('{') || trimmed.StartsWith('['))
        {
            // Autocomplete / complex JSON — prefer a readable name/title property when present.
            try
            {
                using var doc = JsonDocument.Parse(trimmed);
                if (doc.RootElement.ValueKind == JsonValueKind.Object)
                {
                    foreach (var propName in new[] { "name", "title", "label", "text", "value" })
                    {
                        if (doc.RootElement.TryGetProperty(propName, out var prop)
                            && prop.ValueKind == JsonValueKind.String
                            && !string.IsNullOrWhiteSpace(prop.GetString()))
                        {
                            return [prop.GetString()!];
                        }
                    }
                }

                if (doc.RootElement.ValueKind == JsonValueKind.Array)
                {
                    return doc.RootElement.EnumerateArray()
                        .SelectMany(el => FormatValues(GetJsonElementValue(el)))
                        .Where(v => !string.IsNullOrWhiteSpace(v))
                        .ToList();
                }
            }
            catch
            {
                // Fall through to raw text.
            }
        }

        if ((trimmed.Contains('-') || trimmed.Contains('/'))
            && TryParseDisplayDate(trimmed, out var date))
        {
            return [date.ToString("d MMMM yyyy", CultureInfo.InvariantCulture)];
        }

        return [trimmed];
    }

    private static bool TryParseDisplayDate(string value, out DateTime date) =>
        DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date)
        || DateTime.TryParseExact(value, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out date)
        || DateTime.TryParseExact(value, "d/M/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    private static bool IsPlaceholder(string value) =>
        string.Equals(value, "undefined", StringComparison.OrdinalIgnoreCase)
        || string.Equals(value, "null", StringComparison.OrdinalIgnoreCase);
}
