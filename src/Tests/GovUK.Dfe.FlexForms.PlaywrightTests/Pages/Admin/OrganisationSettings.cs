using Microsoft.Playwright;

namespace GovUK.Dfe.FlexForms.PlaywrightTests.Pages.Admin;

public sealed class OrganisationSettings : BasePage
{
    private readonly List<Func<Task>> _changes = [];

    public OrganisationSettings(IPage page)
        : base(page)
    {
        ApplicationTerminology = new ApplicationTerminologySettings(this);
    }

    public ApplicationTerminologySettings ApplicationTerminology { get; }

    public async Task GoToAsync() => await Page.GotoAsync("/admin/organisation-settings");

    public async Task SaveAsync()
    {
        foreach (var change in _changes)
        {
            await change();
        }

        _changes.Clear();
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Save settings" }).ClickAsync();
        await Assertions.Expect(Page.GetByRole(AriaRole.Alert)).ToContainTextAsync("Organisation settings saved.");
    }

    internal TSection Enqueue<TSection>(TSection section, string fieldId, Func<ILocator, Task> change)
    {
        _changes.Add(() => change(ById(fieldId)));
        return section;
    }
}

public sealed class ApplicationTerminologySettings(OrganisationSettings settings)
{
    public ApplicationTerminologySettings WithSingular(string singular) =>
        settings.Enqueue(this, "TerminologySingular", field => field.FillAsync(singular));

    public ApplicationTerminologySettings WithPlural(string plural) =>
        settings.Enqueue(this, "TerminologyPlural", field => field.FillAsync(plural));

    public Task SaveAsync() => settings.SaveAsync();
}

