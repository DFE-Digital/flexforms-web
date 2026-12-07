using System.Net;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;

namespace GovUK.Dfe.FlexForms.Web.IntegrationTests.Hosting;

/// <summary>
/// A page the Web host served, parsed. <see cref="SubmitAsync"/> posts one of its forms the way a browser
/// would: every field the form holds (the antiforgery token included), with the values a test changes.
/// </summary>
public sealed class HtmlPage
{
    private HtmlPage(string path, IDocument document)
    {
        Path = path;
        Document = document;
    }

    /// <summary>The path the page was served from, which is where a form without an action posts.</summary>
    public string Path { get; }

    public IDocument Document { get; }

    public IElement? Heading => Document.QuerySelector("h1");

    public string Text => Document.Body?.TextContent ?? string.Empty;

    /// <summary>GETs <paramref name="path"/> and expects the page itself (200), not a redirect.</summary>
    public static async Task<HtmlPage> GetAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"GET {path} returned {(int)response.StatusCode} {response.Headers.Location}");
        return await ParseAsync(path, response);
    }

    /// <summary>Follows a redirect the Web host returned, and expects the page it points to.</summary>
    public static async Task<HtmlPage> FollowAsync(HttpClient client, HttpResponseMessage redirect)
    {
        Assert.Equal(HttpStatusCode.Redirect, redirect.StatusCode);
        var location = redirect.Headers.Location!;
        var path = location.IsAbsoluteUri ? location.PathAndQuery : location.OriginalString;
        return await GetAsync(client, path);
    }

    public static async Task<HtmlPage> ParseAsync(string path, HttpResponseMessage response)
        => new(path, new HtmlParser().ParseDocument(await response.Content.ReadAsStringAsync()));

    public IElement? Query(string selector) => Document.QuerySelector(selector);

    public IReadOnlyList<IElement> QueryAll(string selector) => Document.QuerySelectorAll(selector).ToList();

    /// <summary>The form that holds a field named <paramref name="fieldName"/>.</summary>
    public IHtmlFormElement FormWith(string fieldName)
        => Document.QuerySelectorAll("form").OfType<IHtmlFormElement>()
               .FirstOrDefault(f => f.Elements.Any(e => e.GetAttribute("name") == fieldName))
           ?? throw new InvalidOperationException($"No form on {Path} has a field named '{fieldName}'.");

    /// <summary>The form that holds a submit button reading <paramref name="buttonText"/>.</summary>
    public IHtmlFormElement FormWithButton(string buttonText)
        => Document.QuerySelectorAll("form").OfType<IHtmlFormElement>()
               .FirstOrDefault(f => FindButton(f, buttonText) is not null)
           ?? throw new InvalidOperationException($"No form on {Path} has a button '{buttonText}'.");

    /// <summary>
    /// Posts <paramref name="form"/>. <paramref name="values"/> replace the form's own values; a null value
    /// leaves the field out, as an unticked checkbox would be, and a name given more than once is sent once
    /// per value, as ticked checkboxes are. <paramref name="button"/> is the text of the submit button pressed,
    /// when the form has more than one.
    /// </summary>
    public async Task<HttpResponseMessage> SubmitAsync(
        HttpClient client,
        IHtmlFormElement form,
        IEnumerable<KeyValuePair<string, string?>>? values = null,
        string? button = null)
    {
        var fields = new List<KeyValuePair<string, string>>();
        foreach (var element in form.Elements)
        {
            var name = element.GetAttribute("name");
            if (string.IsNullOrEmpty(name) || element.HasAttribute("disabled"))
                continue;

            switch (element)
            {
                case IHtmlInputElement input when input.Type is "checkbox" or "radio":
                    if (input.IsChecked)
                        fields.Add(new(name, input.Value));
                    break;
                case IHtmlInputElement input when input.Type is "submit" or "button" or "image" or "file":
                    break;
                case IHtmlInputElement input:
                    fields.Add(new(name, input.Value));
                    break;
                case IHtmlTextAreaElement textArea:
                    fields.Add(new(name, textArea.Value));
                    break;
                case IHtmlSelectElement select:
                    fields.Add(new(name, select.Value ?? string.Empty));
                    break;
            }
        }

        foreach (var field in (values ?? []).GroupBy(v => v.Key))
        {
            fields.RemoveAll(f => f.Key == field.Key);
            fields.AddRange(field.Where(v => v.Value is not null).Select(v => KeyValuePair.Create(field.Key, v.Value!)));
        }

        var action = form.GetAttribute("action");
        if (button is not null)
        {
            var pressed = FindButton(form, button)
                          ?? throw new InvalidOperationException($"No button '{button}' in the form on {Path}.");
            action = pressed.GetAttribute("formaction") ?? action;
            if (pressed.GetAttribute("name") is { Length: > 0 } pressedName)
                fields.Add(new(pressedName, pressed.GetAttribute("value") ?? string.Empty));
        }

        var target = string.IsNullOrEmpty(action) ? Path : ResolveAction(action);
        return await client.PostAsync(target, new FormUrlEncodedContent(fields));
    }

    private static IElement? FindButton(IHtmlFormElement form, string text)
        => form.QuerySelectorAll("button, input[type=submit]")
            .FirstOrDefault(b => b.TextContent.Trim() == text || b.GetAttribute("value") == text);

    private string ResolveAction(string action)
    {
        if (action.StartsWith('/'))
            return action;

        // "?handler=X" posts to the page's own path with that query.
        var path = Path.Split('?')[0];
        return action.StartsWith('?') ? path + action : action;
    }
}
