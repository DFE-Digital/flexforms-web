using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace GovUK.Dfe.FlexForms.PlaywrightTests.Pages.Admin;

public sealed class TemplateStudio(IPage page) : BasePage(page)
{
    public async Task OpenAsync(string templateId)
    {
        await Page.GotoAsync("/admin/template-studio");
        await ById("SelectedTemplateId").SelectOptionAsync(templateId.ToLowerInvariant());
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Open template" }).ClickAsync();
    }

    public async Task ExpectOpenAsync(string templateName)
    {
        await Assertions.Expect(Page).ToHaveURLAsync(new Regex(@"/admin/template-studio(?:\?.*)?$"));
        await Assertions.Expect(Page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = templateName, Level = 1 }))
            .ToBeVisibleAsync();
        await Assertions.Expect(Status()).ToHaveTextAsync("No unsaved changes");
    }

    // ---- Structure -------------------------------------------------------------------------------------------------

    /// <summary>Opens sections, tasks and pages in the structure by name, in order.</summary>
    public async Task ExpandAsync(params string[] names)
    {
        foreach (var name in names)
        {
            var summary = Structure().Locator("summary").Filter(new LocatorFilterOptions
            {
                Has = Page.GetByText(name, new PageGetByTextOptions { Exact = true })
            }).First;
            if (await summary.Locator("xpath=..").GetAttributeAsync("open") is null)
                await summary.ClickAsync();
        }
    }

    /// <summary>Selects a section, task, page or list. <paramref name="kind"/> is how the structure names it, for example "page".</summary>
    public async Task SelectAsync(string kind, string title)
    {
        await ExpandAsync(title);
        await Structure().GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = $"Edit {kind} {title}", Exact = true }).ClickAsync();
        await ExpectSelectedAsync(title);
    }

    public async Task ExpectSelectedAsync(string title) =>
        await Assertions.Expect(ById("tpl-inspector-title")).ToHaveTextAsync(title);

    /// <summary>Adds a question to the selected page.</summary>
    public async Task AddQuestionAsync(string type, string question)
    {
        await ById("tpl-new-field-type").SelectOptionAsync(new SelectOptionValue { Label = type });
        await ById("tpl-new-field-label").FillAsync(question);
        await ById("tpl-new-field-button").ClickAsync();
        await ExpectSelectedAsync(question);
    }

    public async Task ExpectUnsavedChangesAsync() =>
        await Assertions.Expect(Status()).ToContainTextAsync("Unsaved changes");

    // ---- Checking, previewing and saving ---------------------------------------------------------------------------

    public async Task<TemplateStudioPreview> OpenPreviewAsync()
    {
        var preview = await Page.Context.RunAndWaitForPageAsync(() => ById("tpl-preview-button").ClickAsync());
        await preview.WaitForLoadStateAsync();
        return new TemplateStudioPreview(preview);
    }

    /// <summary>Saves a new version and returns its number. Leave <paramref name="version"/> out to use the suggested number.</summary>
    public async Task<string> SaveNewVersionAsync(string? version = null, bool saveOverNewerVersion = false)
    {
        if (version is not null)
            await ById("NewVersion").FillAsync(version);
        var number = await ById("NewVersion").InputValueAsync();
        await ById("AcknowledgeReportingImpact").CheckAsync();
        if (saveOverNewerVersion)
            await ById("SaveOverNewerVersion").CheckAsync();
        await ById("tpl-save-button").ClickAsync();
        return number;
    }

    public async Task ExpectSavedAsync(string version) =>
        await Assertions.Expect(Page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = $"Version {version} saved" })).ToBeVisibleAsync();

    public async Task ExpectNewerVersionErrorAsync(string newerVersion) =>
        await Assertions.Expect(Page.Locator(".govuk-error-summary"))
            .ToContainTextAsync($"Version {newerVersion} was saved after you opened Template Studio");

    private ILocator Structure() => ById("tpl-tree");

    private ILocator Status() => ById("tpl-status");
}
