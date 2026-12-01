using AngleSharp.Dom;
using AngleSharp.Html.Dom;

namespace GovUK.Dfe.FlexForms.Web.IntegrationTests.Hosting;

/// <summary>
/// Goes through a form engine task the way a person in a browser would: answers the page it is on, presses
/// Save and continue, and follows the redirect to wherever that leads.
/// </summary>
public sealed class FormJourney
{
    private const string SaveFormField = "CurrentPageId";

    private readonly HttpClient _client;
    private readonly string _taskPath;

    private FormJourney(HttpClient client, string taskPath, HtmlPage page)
    {
        _client = client;
        _taskPath = taskPath;
        Page = page;
    }

    public HtmlPage Page { get; private set; }

    /// <summary>Where the journey is, without the query string.</summary>
    public string CurrentPath => Page.Path.Split('?')[0];

    /// <summary>Opens <paramref name="pageId"/> of the task, or the task's summary when no page is given.</summary>
    public static async Task<FormJourney> OpenAsync(HttpClient client, string reference, string taskId, string? pageId = null)
    {
        var taskPath = $"/applications/{reference}/{taskId}";
        var page = await HtmlPage.GetAsync(client, pageId is null ? taskPath : $"{taskPath}/{pageId}");
        return new FormJourney(client, taskPath, page);
    }

    /// <summary>Ticks the radio or checkboxes labelled <paramref name="labels"/>, then saves and continues.</summary>
    public async Task ChooseAndContinueAsync(params string[] labels)
    {
        var choices = labels.Select(ChoiceLabelled).ToList();
        var names = choices.Select(c => c.Name!).Distinct().ToList();
        Assert.True(names.Count == 1, $"The labels {string.Join(", ", labels)} are not options of one question on {Page.Path}.");

        await SaveAndContinueAsync(choices.Select(c => KeyValuePair.Create(names[0], (string?)c.Value)));
    }

    /// <summary>Types <paramref name="text"/> into the field <paramref name="fieldId"/>, then saves and continues.</summary>
    public async Task FillAndContinueAsync(string fieldId, string text)
    {
        var name = $"Data[{fieldId}]";
        Assert.True(
            Page.FormWith(SaveFormField).Elements.Any(e => e.GetAttribute("name") == name),
            $"There is no {fieldId} field to fill in on {Page.Path}.");
        await SaveAndContinueAsync([KeyValuePair.Create(name, (string?)text)]);
    }

    /// <summary>Follows the Change link of <paramref name="fieldId"/>'s row on the task summary.</summary>
    public async Task ChangeAnswerAsync(string fieldId)
        => await GoToLinkAsync($"field-{fieldId.ToLowerInvariant()}-change-link");

    /// <summary>Follows the link with the id <paramref name="id"/>.</summary>
    public async Task GoToLinkAsync(string id)
    {
        var link = Page.Query($"a[id=\"{id}\"]")
                   ?? throw new InvalidOperationException($"No link #{id} on {Page.Path}.");
        Page = await HtmlPage.GetAsync(_client, link.GetAttribute("href")!);
    }

    /// <summary>Expects the journey to be on <paramref name="pageId"/> of this task.</summary>
    public void ExpectPage(string pageId)
        => Assert.True(
            CurrentPath.StartsWith(_taskPath + "/") && CurrentPath.EndsWith("/" + pageId),
            $"Expected page {pageId} of {_taskPath}, but was on {Page.Path}.");

    /// <summary>Expects the journey to be back on this task's summary.</summary>
    public void ExpectSummary() => Assert.Equal(_taskPath, CurrentPath);

    /// <summary>Whether the task summary has a row for <paramref name="fieldId"/>.</summary>
    public bool Lists(string fieldId) => Page.Query($"[id=\"field-{fieldId.ToLowerInvariant()}\"]") is not null;

    private async Task SaveAndContinueAsync(IEnumerable<KeyValuePair<string, string?>> answers)
    {
        using var response = await Page.SubmitAsync(_client, Page.FormWith(SaveFormField), answers);
        var error = response.IsSuccessStatusCode
            ? (await HtmlPage.ParseAsync(Page.Path, response)).Query(".govuk-error-summary")?.TextContent.Trim()
            : null;
        Assert.True(error is null, $"Save and continue on {Page.Path} was refused: {error}");
        Page = await HtmlPage.FollowAsync(_client, response);
    }

    private IHtmlInputElement ChoiceLabelled(string label)
    {
        var form = Page.FormWith(SaveFormField);
        return form.QuerySelectorAll("input[type=radio], input[type=checkbox]").OfType<IHtmlInputElement>()
                   .FirstOrDefault(input => LabelOf(form, input) == label)
               ?? throw new InvalidOperationException($"No option labelled '{label}' on {Page.Path}.");
    }

    private static string? LabelOf(IElement form, IElement input)
        => form.QuerySelector($"label[for=\"{input.Id}\"]")?.TextContent.Trim();
}
