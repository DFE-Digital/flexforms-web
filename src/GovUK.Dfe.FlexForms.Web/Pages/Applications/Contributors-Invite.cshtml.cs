using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;
using GovUK.Dfe.FlexForms.Application.Contributors;
using GovUK.Dfe.FlexForms.Application.DisplayCopy;
using GovUK.Dfe.FlexForms.Application.Interfaces;
using GovUK.Dfe.CoreLibs.Contracts.ExternalApplications.Models.Request;
using GovUK.Dfe.CoreLibs.Contracts.ExternalApplications.Models.Response;
using GovUK.Dfe.FlexForms.Domain.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Task = System.Threading.Tasks.Task;

namespace GovUK.Dfe.FlexForms.Web.Pages.Applications;

/// <summary>
/// Page model for inviting contributors to an application
/// </summary>
[ExcludeFromCodeCoverage]
[Authorize]
public class ContributorsInviteModel(
    IContributorService contributorService,
    IApplicationStateService applicationStateService,
    IContributorPatternService contributorPatternService,
    ITemplateManagementService templateManagementService,
    IComplexFieldConfigurationService complexFieldConfigurationService,
    IRequestAppConfiguration requestConfiguration,
    ITemplateCopyContext templateCopyContext,
    ILogger<ContributorsInviteModel> logger) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "referenceNumber")]
    public string ReferenceNumber { get; set; } = string.Empty;

    [BindProperty]
    [Required(ErrorMessage = "Enter the email address of the person you want to invite as a contributor")]
    [EmailAddress(ErrorMessage = "Enter a valid email address")]
    [Display(Name = "Email address")]
    public string EmailAddress { get; set; } = string.Empty;

    [BindProperty]
    [Required(ErrorMessage = "Enter the name of the person you want to invite as a contributor")]
    [Display(Name = "Name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Set when the lead applicant is changing an existing contributor's permissions. The API treats a
    /// re-invite of the same email as "replace this application's grants", so this reuses the invite call.
    /// Name and email always come from the API for this contributor, never from the posted form.
    /// </summary>
    [BindProperty(SupportsGet = true, Name = "contributorId")]
    public Guid? ContributorId { get; set; }

    public bool IsEditing => ContributorId.HasValue;

    /// <summary>Always granted; shown checked and disabled on the page.</summary>
    public bool CanViewApplication => true;

    [BindProperty]
    public bool CanChangeApplication { get; set; }

    [BindProperty]
    public bool CanViewUploadedFiles { get; set; }

    [BindProperty]
    public bool CanUploadFiles { get; set; }

    [BindProperty]
    public bool CanDeleteUploadedFiles { get; set; }

    public bool ShowFilePermissions { get; private set; }

    public Guid? ApplicationId { get; private set; }
    public bool HasError { get; private set; }
    public string? ErrorMessage { get; private set; }

    /// <summary>
    /// True when the contributor's current permissions could not be loaded. The form is hidden then,
    /// because showing it with default ticks could save (and so revoke) access by accident.
    /// </summary>
    public bool LookupFailed { get; private set; }

    /// <summary>
    /// Handles GET request to display the invite form
    /// </summary>
    public async Task<IActionResult> OnGetAsync()
    {
        var (applicationId, application) = await applicationStateService.EnsureApplicationIdAsync(ReferenceNumber);

        var redirect = await RedirectIfContributorPatternDisabledAsync(application);
        if (redirect != null)
        {
            return redirect;
        }

        ApplicationId = applicationId;

        if (IsEditing)
        {
            await LoadPermissionOptionsAsync(application, applyTemplateDefaults: false);

            var (lookupSucceeded, contributor) = await FindContributorAsync(applicationId!.Value, ContributorId!.Value);
            if (!lookupSucceeded)
            {
                LookupFailed = true;
                HasError = true;
                ErrorMessage = "We could not load this contributor's current permissions, so nothing has been changed. Try again.";
                return Page();
            }

            if (contributor is null)
            {
                logger.LogWarning(
                    "Contributor {ContributorId} not found on application {ApplicationId} when changing permissions",
                    ContributorId, applicationId);
                return RedirectToPage("/Applications/Contributors", new { referenceNumber = ReferenceNumber });
            }

            Name = contributor.Name;
            EmailAddress = contributor.Email;
            ApplyExistingPermissions(contributor, applicationId.Value);
            return Page();
        }

        await LoadPermissionOptionsAsync(application, applyTemplateDefaults: true);
        return Page();
    }

    /// <summary>
    /// Handles POST request to send contributor invitation
    /// </summary>
    public async Task<IActionResult> OnPostSendInviteAsync()
    {
        var (applicationId, application) = await applicationStateService.EnsureApplicationIdAsync(ReferenceNumber);

        var redirect = await RedirectIfContributorPatternDisabledAsync(application);
        if (redirect != null)
        {
            return redirect;
        }

        ApplicationId = applicationId;
        await LoadPermissionOptionsAsync(application, applyTemplateDefaults: false);

        ContributorPermissionSelection? currentSelection = null;

        if (IsEditing)
        {
            var (lookupSucceeded, contributor) = await FindContributorAsync(applicationId!.Value, ContributorId!.Value);
            if (!lookupSucceeded)
            {
                // Do not redirect as if the save worked: the ticks the lead applicant chose were not applied.
                // The form stays on screen with their ticks so they can retry.
                HasError = true;
                ErrorMessage = "We could not save your changes, so this contributor's access has not been changed. Select 'Save changes' to try again.";
                return Page();
            }

            if (contributor is null)
            {
                logger.LogWarning(
                    "Contributor {ContributorId} not found on application {ApplicationId} when saving permissions",
                    ContributorId, applicationId);
                return RedirectToPage("/Applications/Contributors", new { referenceNumber = ReferenceNumber });
            }

            // Identity is taken from the API, not the form, so a posted email cannot target someone else.
            Name = contributor.Name;
            EmailAddress = contributor.Email;
            ModelState.Remove(nameof(Name));
            ModelState.Remove(nameof(EmailAddress));

            currentSelection = ContributorPermissionSelection
                .FromContributor(contributor, applicationId.Value)
                .Normalised(ShowFilePermissions);
        }

        if (!ModelState.IsValid)
        {
            return Page();
        }

        if (!ShowFilePermissions)
        {
            CanViewUploadedFiles = false;
            CanUploadFiles = false;
            CanDeleteUploadedFiles = false;
        }

        // Nothing changed: don't call the API. A re-invite would rewrite the grants for no reason
        // and email the contributor "access granted" again.
        if (currentSelection is not null)
        {
            var requestedSelection = new ContributorPermissionSelection(
                    CanChangeApplication,
                    CanViewUploadedFiles,
                    CanUploadFiles,
                    CanDeleteUploadedFiles)
                .Normalised(ShowFilePermissions);

            if (requestedSelection == currentSelection)
            {
                logger.LogInformation(
                    "Permissions for contributor {ContributorId} on application {ApplicationId} unchanged; not calling the API",
                    ContributorId, applicationId.Value);
                return RedirectToPage("/Applications/Contributors", new { referenceNumber = ReferenceNumber });
            }
        }

        var inviteRequest = new AddContributorRequest
        {
            Email = EmailAddress,
            Name = Name,
            Permissions = new ContributorInvitePermissions
            {
                ApplicationWrite = CanChangeApplication,
                ApplicationFilesRead = CanViewUploadedFiles || CanUploadFiles || CanDeleteUploadedFiles,
                ApplicationFilesWrite = CanUploadFiles,
                ApplicationFilesDelete = CanDeleteUploadedFiles
            }
        };

        await contributorService.InviteContributorAsync(applicationId.Value, inviteRequest);

        logger.LogInformation(
            IsEditing
                ? "Successfully updated permissions for contributor {Name} ({Email}) on application {ApplicationId}"
                : "Successfully invited contributor {Name} ({Email}) to application {ApplicationId}",
            Name, EmailAddress, applicationId.Value);

        return RedirectToPage("/Applications/Contributors", new { referenceNumber = ReferenceNumber });
    }

    /// <summary>
    /// Looks the contributor up. <c>LookupSucceeded = false</c> means the API call failed;
    /// <c>Contributor = null</c> with success means they are genuinely not on this application.
    /// </summary>
    private async Task<(bool LookupSucceeded, UserDto? Contributor)> FindContributorAsync(Guid applicationId, Guid contributorId)
    {
        var contributors = await contributorService.TryGetApplicationContributorsAsync(applicationId);
        if (contributors is null)
        {
            return (false, null);
        }

        return (true, contributors.FirstOrDefault(c => c.UserId == contributorId));
    }

    private void ApplyExistingPermissions(UserDto contributor, Guid applicationId)
    {
        // Normalised the same way as the "unchanged" check on save, so what is shown is what is compared.
        var selection = ContributorPermissionSelection
            .FromContributor(contributor, applicationId)
            .Normalised(ShowFilePermissions);

        CanChangeApplication = selection.CanChangeApplication;
        CanViewUploadedFiles = selection.CanViewUploadedFiles;
        CanUploadFiles = selection.CanUploadFiles;
        CanDeleteUploadedFiles = selection.CanDeleteUploadedFiles;
    }

    /// <summary>
    /// Handles request to cancel and return to contributors page
    /// </summary>
    public async Task<IActionResult> OnPostCancel()
    {
        logger.LogInformation("User cancelled contributor invitation for application reference {ReferenceNumber}", ReferenceNumber);

        var (_, application) = await applicationStateService.EnsureApplicationIdAsync(ReferenceNumber);
        var redirect = await RedirectIfContributorPatternDisabledAsync(application);
        if (redirect != null)
        {
            return redirect;
        }

        return RedirectToPage("/Applications/Contributors", new { referenceNumber = ReferenceNumber });
    }

    private async Task LoadPermissionOptionsAsync(ApplicationDto? application, bool applyTemplateDefaults)
    {
        var templateId = HttpContext.Session.GetString("TemplateId") ?? requestConfiguration["Template:Id"] ?? string.Empty;
        var template = await templateManagementService.LoadTemplateAsync(templateId, application);
        templateCopyContext.Use(template);
        ShowFilePermissions = TemplateUploadFieldDetector.HasUploadFields(template, complexFieldConfigurationService);

        if (!applyTemplateDefaults)
            return;

        ApplyTemplateDefaults(template);
    }

    private void ApplyTemplateDefaults(FormTemplate template)
    {
        var fullEdit = ContributorInviteDefaultAccess.IsFullEditByDefault(template.ContributorRoleId);

        CanChangeApplication = fullEdit;

        if (!ShowFilePermissions)
        {
            CanViewUploadedFiles = false;
            CanUploadFiles = false;
            CanDeleteUploadedFiles = false;
            return;
        }

        // View files is selected for both full-edit and view-only defaults when the form has uploads.
        CanViewUploadedFiles = true;
        CanUploadFiles = fullEdit;
        CanDeleteUploadedFiles = fullEdit;
    }

    private async Task<IActionResult?> RedirectIfContributorPatternDisabledAsync(ApplicationDto? application = null)
    {
        var templateId = HttpContext.Session.GetString("TemplateId") ?? requestConfiguration["Template:Id"] ?? string.Empty;
        if (await contributorPatternService.IsEnabledAsync(templateId, application))
        {
            return null;
        }

        logger.LogInformation(
            "Contributor pattern disabled for template {TemplateId}; redirecting away from invite page for application {ReferenceNumber}",
            templateId,
            ReferenceNumber);
        return RedirectToPage("/FormEngine/RenderForm", new { referenceNumber = ReferenceNumber });
    }
}
