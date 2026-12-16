using GovUK.Dfe.CoreLibs.Contracts.ExternalApplications.Models.Request;
using GovUK.Dfe.FlexForms.Application.Diagnostics;
using GovUK.Dfe.FlexForms.Application.Exceptions;
using GovUK.Dfe.FlexForms.Application.Interfaces;
using GovUK.Dfe.FlexForms.Domain.Caching;
using GovUK.Dfe.FlexForms.Api.Client.Contracts;
using GovUK.Dfe.FlexForms.Domain.Models;
using Microsoft.Extensions.Logging;
using System.Text.Json;
using Task = System.Threading.Tasks.Task;

namespace GovUK.Dfe.FlexForms.Infrastructure.Services;

public class ApplicationResponseService(
    IApplicationsClient applicationsClient,
    IInfectedFileStore infectedFileStore,
    IFormSessionStore sessionStore,
    IFormTemplateProvider formTemplateProvider,
    ILogger<ApplicationResponseService> logger)
    : IApplicationResponseService
{
    private const string SessionKeyFormData = FormSessionKeys.AccumulatedFormData;

    private string? _cachedSessionJson;
    private string? _cachedApplicationId;
    private Dictionary<string, object>? _cachedFormData;

    public async Task SaveApplicationResponseAsync(Guid applicationId, Dictionary<string, object> formData, CancellationToken cancellationToken = default)
    {
        // Every save sends the full response body built from session, so the session must hold this application's data.
        EnsureSessionBelongsToApplication(applicationId);

        try
        {            
            // Accumulate the new data with existing data (infected files filtered by blacklist)
            AccumulateFormData(formData);
            
            // Get all accumulated data
            var allFormData = GetAccumulatedFormData();
            
            var taskStatusData = GetTaskStatusFromSession(applicationId);

            FormTemplate? template;
            using (RequestTimings.Measure("get template for save"))
                template = await TryGetTemplateFromSessionAsync(cancellationToken);

            string encodedResponse;
            using (RequestTimings.Measure("build save body"))
            {
                var responseJson = TransformToResponseJson(allFormData, taskStatusData, template);
                encodedResponse = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(responseJson));
            }
            RequestTimings.Count("save body KB", encodedResponse.Length / 1024);

            var request = new AddApplicationResponseRequest { ResponseBody = encodedResponse };
            await applicationsClient.AddApplicationResponseAsync(applicationId, request, cancellationToken);
            
            // Update application status to InProgress when any data is saved
            // This ensures the dashboard shows the correct status
            await EnsureApplicationStatusIsInProgress(applicationId, allFormData, cancellationToken);
            
            logger.LogInformation("Successfully saved application response for {ApplicationId}", applicationId);
        }
        catch (ExternalApplicationsException ex) when (ex.StatusCode == 200)
        {
            // Handle the case where API returns 200 instead of 201
            logger.LogInformation("Application response saved successfully with status 200 for {ApplicationId}", applicationId);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to save application response for {ApplicationId}", applicationId);
            throw;
        }
    }

    private void EnsureSessionBelongsToApplication(Guid applicationId)
    {
        var sessionApplicationId = sessionStore.GetString(FormSessionKeys.CurrentAccumulatedApplicationId);
        if (Guid.TryParse(sessionApplicationId, out var ownerId) && ownerId == applicationId)
            return;

        logger.LogError(
            "Refusing to save application response for {ApplicationId}: session form data belongs to {SessionApplicationId}",
            applicationId,
            sessionApplicationId ?? "<none>");
        throw new StaleFormSessionException(applicationId, sessionApplicationId);
    }

    private async Task EnsureApplicationStatusIsInProgress(Guid applicationId, Dictionary<string, object> allFormData, CancellationToken cancellationToken)
    {
        try
        {
            // Check if any form fields have data
            var hasAnyData = allFormData.Any(kvp => !string.IsNullOrWhiteSpace(kvp.Value?.ToString()));
            
            if (hasAnyData)
            {
                // Get current application status from session
                var statusKey = $"ApplicationStatus_{applicationId}";
                var currentStatus = sessionStore.GetString(statusKey);
                
                // Promote Created/empty session status to InProgress once data is saved.
                // Do not overwrite Submitted (or other terminal statuses).
                if (string.IsNullOrEmpty(currentStatus)
                    || currentStatus.Equals("Created", StringComparison.OrdinalIgnoreCase)
                    || currentStatus.Equals("InProgress", StringComparison.OrdinalIgnoreCase))
                {
                    sessionStore.SetString(statusKey, "InProgress");
                    logger.LogInformation("Updated application {ApplicationId} status to InProgress due to form data being saved", applicationId);
                }
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to update application status for {ApplicationId}, continuing with save operation", applicationId);
            // Don't throw - this is not critical to the save operation
        }
    }

    public void AccumulateFormData(Dictionary<string, object> newData)
    {
        using var timing = RequestTimings.Measure("write session answers");

        // Get existing data (infected files will be filtered by blacklist)
        var existingData = GetAccumulatedFormData();
        
        foreach (var kvp in newData)
        {
            var normalizedFieldName = NormalizeFieldName(kvp.Key);
            var fieldNameToUse = normalizedFieldName;
            
            logger.LogDebug("Normalizing field name: '{OriginalKey}' -> '{NormalizedKey}'", kvp.Key, fieldNameToUse);
            
            existingData[fieldNameToUse] = kvp.Value;
            
            var alternativeKeys = existingData.Keys
                .Where(key => key != fieldNameToUse && AreEquivalentFieldNames(key, fieldNameToUse))
                .ToList();
            
            foreach (var altKey in alternativeKeys)
            {
                logger.LogDebug("Removing duplicate field entry: {OldKey} in favor of {NewKey}", altKey, fieldNameToUse);
                existingData.Remove(altKey);
            }
        }
        
        var jsonString = JsonSerializer.Serialize(existingData);
        sessionStore.SetString(SessionKeyFormData, jsonString);
    }

    public void RemoveFormData(IEnumerable<string> fieldIds)
    {
        var existingData = GetAccumulatedFormData();
        var removedAny = false;
        foreach (var fieldId in fieldIds)
        {
            var normalized = NormalizeFieldName(fieldId);
            foreach (var key in existingData.Keys.Where(key => AreEquivalentFieldNames(key, normalized)).ToList())
                removedAny |= existingData.Remove(key);
        }

        if (removedAny)
            sessionStore.SetString(SessionKeyFormData, JsonSerializer.Serialize(existingData));
    }

    private bool AreEquivalentFieldNames(string fieldName1, string fieldName2)
    {
        var normalized1 = NormalizeFieldName(fieldName1);
        var normalized2 = NormalizeFieldName(fieldName2);
        
        return string.Equals(normalized1, normalized2, StringComparison.OrdinalIgnoreCase);
    }

    private string NormalizeFieldName(string fieldName)
    {
        if (string.IsNullOrEmpty(fieldName))
            return fieldName;
            
        if (fieldName.StartsWith("Data_", StringComparison.OrdinalIgnoreCase))
        {
            return fieldName.Substring(5);
        }
        
        return fieldName;
    }

    /// <summary>
    /// Gets accumulated form data with infected file filtering
    /// </summary>
    public Dictionary<string, object> GetAccumulatedFormData()
    {
        using var timing = RequestTimings.Measure("read session answers");
        var jsonString = sessionStore.GetString(SessionKeyFormData);
        
        if (string.IsNullOrEmpty(jsonString))
        {
            return new Dictionary<string, object>();
        }
        
        // Get applicationId from session for filename-based blacklist checking
        var applicationId = sessionStore.GetString(FormSessionKeys.ApplicationId);

        // This service is scoped, so the cache lasts one request. Callers may change the dictionary they get back.
        if (_cachedFormData != null
            && string.Equals(jsonString, _cachedSessionJson, StringComparison.Ordinal)
            && string.Equals(applicationId, _cachedApplicationId, StringComparison.Ordinal))
        {
            return new Dictionary<string, object>(_cachedFormData);
        }

        try
        {
            var rawData = JsonSerializer.Deserialize<Dictionary<string, object>>(jsonString) 
                         ?? new Dictionary<string, object>();
            
            // Filter out any infected files from the data
            var filteredData = FilterInfectedFilesFromData(rawData, applicationId);
            
            var cleanedData = new Dictionary<string, object>();
            foreach (var kvp in filteredData)
            {
                cleanedData[kvp.Key] = CleanFormValue(kvp.Value);
            }

            _cachedSessionJson = jsonString;
            _cachedApplicationId = applicationId;
            _cachedFormData = cleanedData;

            return new Dictionary<string, object>(cleanedData);
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "Failed to deserialize accumulated form data from session. Starting fresh.");
            return new Dictionary<string, object>();
        }
    }
    
    private object CleanFormValue(object value)
    {
        if (value == null)
            return string.Empty;

        if (value is JsonElement jsonElement)
        {
            switch (jsonElement.ValueKind)
            {
                case JsonValueKind.String:
                    return jsonElement.GetString() ?? string.Empty;
                case JsonValueKind.Array:
                    var allStrings = jsonElement.EnumerateArray().All(e => e.ValueKind == JsonValueKind.String);
                    if (allStrings)
                    {
                        return jsonElement.GetArrayLength() == 1
                            ? jsonElement[0].GetString() ?? string.Empty
                            : jsonElement.EnumerateArray().Select(x => x.GetString() ?? string.Empty).ToArray();
                    }
                    // return raw JSON for arrays of objects
                    return jsonElement.ToString();
                case JsonValueKind.Number:
                    return jsonElement.GetDecimal().ToString();
                case JsonValueKind.True:
                    return "true";
                case JsonValueKind.False:
                    return "false";
                case JsonValueKind.Object:
                    return jsonElement.ToString();
                default:
                    return value.ToString() ?? string.Empty;
            }
        }

        if (value is IEnumerable<string> stringEnumerable)
        {
            value = stringEnumerable.Where(v => !string.IsNullOrWhiteSpace(v)).ToArray();
        }

        if (value is string[] stringArray)
        {
            if (stringArray.Length == 0)
                return string.Empty;
            return stringArray.Length == 1 ? stringArray[0] : stringArray;
        }

        return value.ToString() ?? string.Empty;
    }

    private static string FormatValueForResponseStorage(object? value)
    {
        if (value == null)
            return string.Empty;

        if (value is string s)
            return s;

        if (value is string[] stringArray)
        {
            if (stringArray.Length == 0)
                return string.Empty;
            if (stringArray.Length == 1)
                return stringArray[0];
            return JsonSerializer.Serialize(stringArray);
        }

        if (value is JsonElement jsonElement)
            return FormatJsonElementForResponseStorage(jsonElement);

        if (value is IEnumerable<string> stringEnumerable)
        {
            var items = stringEnumerable.Where(v => !string.IsNullOrWhiteSpace(v)).ToArray();
            if (items.Length == 0)
                return string.Empty;
            if (items.Length == 1)
                return items[0];
            return JsonSerializer.Serialize(items);
        }

        if (value is bool boolean)
            return boolean ? "true" : "false";

        if (value is IFormattable formattable)
            return formattable.ToString(null, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;

        try
        {
            return JsonSerializer.Serialize(value);
        }
        catch
        {
            return value.ToString() ?? string.Empty;
        }
    }

    private static string FormatJsonElementForResponseStorage(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.String:
                return element.GetString() ?? string.Empty;
            case JsonValueKind.Array:
                var allStrings = element.EnumerateArray().All(e => e.ValueKind == JsonValueKind.String);
                if (allStrings)
                {
                    var items = element.EnumerateArray()
                        .Select(e => e.GetString() ?? string.Empty)
                        .ToArray();
                    if (items.Length == 0)
                        return string.Empty;
                    if (items.Length == 1)
                        return items[0];
                    return JsonSerializer.Serialize(items);
                }

                return element.GetRawText();
            case JsonValueKind.Number:
            case JsonValueKind.True:
            case JsonValueKind.False:
                return element.GetRawText();
            case JsonValueKind.Object:
                return element.GetRawText();
            default:
                return string.Empty;
        }
    }

    public void ClearAccumulatedFormData()
    {
        sessionStore.Remove(SessionKeyFormData);
        logger.LogInformation("Cleared accumulated form data from session");
    }

    /// <summary>
    /// Filters out infected files from form data using Redis blacklist.
    /// Checks both file ID-based and filename-based blacklists, for every uploaded file in one round trip.
    /// Lists of objects are rewritten as JSON strings; every other value is kept as it is.
    /// </summary>
    private Dictionary<string, object> FilterInfectedFilesFromData(Dictionary<string, object> data, string? applicationId)
    {
        try
        {
            var objectLists = new Dictionary<string, List<JsonElement>>();
            var candidates = new List<InfectedFileCandidate>();

            foreach (var kvp in data)
            {
                if (!TryReadObjectList(kvp.Value?.ToString(), out var items))
                    continue;

                objectLists[kvp.Key] = items;
                foreach (var item in items)
                {
                    if (TryReadUploadedFile(item, out var fileId, out var originalFileName))
                        candidates.Add(new InfectedFileCandidate(fileId, originalFileName));
                }
            }

            var infected = candidates.Count == 0
                ? new HashSet<Guid>()
                : infectedFileStore.FindInfectedFiles(applicationId, candidates);

            int filteredCount = 0;
            var filteredData = new Dictionary<string, object>(data);
            foreach (var (key, items) in objectLists)
            {
                var cleanItems = new List<JsonElement>(items.Count);
                foreach (var item in items)
                {
                    if (TryReadUploadedFile(item, out var fileId, out var originalFileName) && infected.Contains(fileId))
                    {
                        filteredCount++;
                        logger.LogWarning(
                            "Filtered infected file {FileId} ({FileName}) from field {FieldKey}",
                            fileId,
                            originalFileName ?? "unknown",
                            key);
                        continue;
                    }

                    cleanItems.Add(item);
                }

                filteredData[key] = JsonSerializer.Serialize(cleanItems);
            }

            if (filteredCount > 0)
            {
                logger.LogInformation(
                    "Filtered {Count} infected file(s) from form data",
                    filteredCount);
            }

            return filteredData;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error filtering infected files from data");
            return data; // Return original data if filtering fails
        }
    }

    /// <summary>
    /// Reads a JSON list whose items are all objects with no id or a text id. Other values, including lists of
    /// plain text such as checkbox answers, are not rewritten.
    /// </summary>
    private static bool TryReadObjectList(string? value, out List<JsonElement> items)
    {
        items = [];
        if (string.IsNullOrEmpty(value) || !value.AsSpan().TrimStart().StartsWith("["))
            return false;

        try
        {
            var parsed = JsonSerializer.Deserialize<List<JsonElement>>(value);
            if (parsed == null)
                return false;

            foreach (var item in parsed)
            {
                if (item.ValueKind != JsonValueKind.Object)
                    return false;
                if (item.TryGetProperty("id", out var id)
                    && id.ValueKind is not (JsonValueKind.String or JsonValueKind.Null))
                    return false;
            }

            items = parsed;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>
    /// Uploaded files carry a file name or size; repeatable-list items and search results do not.
    /// </summary>
    private static bool TryReadUploadedFile(JsonElement item, out Guid fileId, out string? originalFileName)
    {
        fileId = Guid.Empty;
        originalFileName = null;

        var hasOriginalFileName = item.TryGetProperty("originalFileName", out var nameProp);
        var looksLikeFile = hasOriginalFileName
            || item.TryGetProperty("fileName", out _)
            || item.TryGetProperty("fileSize", out _);

        if (!looksLikeFile
            || !item.TryGetProperty("id", out var idProp)
            || !Guid.TryParse(idProp.GetString(), out fileId))
            return false;

        originalFileName = hasOriginalFileName && nameProp.ValueKind == JsonValueKind.String ? nameProp.GetString() : null;
        return true;
    }

    public string TransformToResponseJson(
        Dictionary<string, object> formData,
        Dictionary<string, string> taskStatusData,
        FormTemplate? template = null)
    {
        var responseData = new Dictionary<string, object>();
        var fieldLookup = ResponseFieldMetadataResolver.BuildLookup(template);

        // Add form field data
        foreach (var kvp in formData)
        {
            var fieldId = kvp.Key;
            var value = FormatValueForResponseStorage(kvp.Value);
            var completed = ResponseFieldMetadataResolver.ResolveCompleted(fieldId, fieldLookup, taskStatusData);

            responseData[fieldId] = ResponseFieldMetadataResolver.BuildFormFieldEntry(
                fieldId,
                value,
                fieldLookup,
                completed);
        }

        // Add task completion status (unchanged shape)
        foreach (var kvp in taskStatusData)
        {
            var taskStatusKey = $"TaskStatus_{kvp.Key}";
            responseData[taskStatusKey] = new
            {
                value = kvp.Value,
                completed = ResponseFieldMetadataResolver.IsTaskMarkedCompleted(kvp.Key, taskStatusData)
            };
        }

        return JsonSerializer.Serialize(responseData, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = true
        });
    }

    private async Task<FormTemplate?> TryGetTemplateFromSessionAsync(CancellationToken cancellationToken)
    {
        try
        {
            var templateId = sessionStore.GetString(FormSessionKeys.TemplateId);
            if (string.IsNullOrWhiteSpace(templateId))
            {
                logger.LogWarning("No TemplateId in session when saving application response; question/dataType will use runtime fallbacks only");
                return null;
            }

            return await formTemplateProvider.GetTemplateAsync(templateId, cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to load template for response enrichment; continuing with runtime fallbacks");
            return null;
        }
    }

    public Dictionary<string, string> GetTaskStatusFromSession(Guid applicationId)
    {
        var taskStatusData = new Dictionary<string, string>();
        
        var sessionKeys = sessionStore.Keys.Where(k => k.StartsWith($"TaskStatus_{applicationId}_")).ToList();
        
        foreach (var sessionKey in sessionKeys)
        {
            var taskId = sessionKey.Substring($"TaskStatus_{applicationId}_".Length);
            var statusValue = sessionStore.GetString(sessionKey);
            
            if (!string.IsNullOrEmpty(statusValue))
            {
                taskStatusData[taskId] = statusValue;
            }
        }
        
        return taskStatusData;
    }

    public void SaveTaskStatusToSession(Guid applicationId, string taskId, string status)
    {
        var sessionKey = $"TaskStatus_{applicationId}_{taskId}";
        sessionStore.SetString(sessionKey, status);
    }

    public void StoreFormDataInSession(Dictionary<string, object> formData)
    {
        // Clear existing data and store new data
        ClearAccumulatedFormData();
        AccumulateFormData(formData);
    }

    public void SetCurrentAccumulatedApplicationId(Guid applicationId)
    {
        sessionStore.SetString(FormSessionKeys.CurrentAccumulatedApplicationId, applicationId.ToString());
    }

} 