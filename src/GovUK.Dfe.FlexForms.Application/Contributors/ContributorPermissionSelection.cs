using GovUK.Dfe.CoreLibs.Contracts.ExternalApplications.Enums;
using GovUK.Dfe.CoreLibs.Contracts.ExternalApplications.Models.Response;

namespace GovUK.Dfe.FlexForms.Application.Contributors;

/// <summary>
/// The permission checkbox values for a contributor on one application. Used to prefill the
/// "change permissions" form so saving it (a re-invite, which replaces this application's
/// grants) keeps every grant the lead applicant does not untick.
/// </summary>
public sealed record ContributorPermissionSelection(
    bool CanChangeApplication,
    bool CanViewUploadedFiles,
    bool CanUploadFiles,
    bool CanDeleteUploadedFiles)
{
    /// <summary>Reads the contributor's Application / ApplicationFiles grants for <paramref name="applicationId"/>.</summary>
    public static ContributorPermissionSelection FromContributor(UserDto contributor, Guid applicationId)
    {
        ArgumentNullException.ThrowIfNull(contributor);

        var permissions = contributor.Authorization?.Permissions?
            .Where(permission =>
                permission.ApplicationId == applicationId
                && permission.ResourceType is ResourceType.Application or ResourceType.ApplicationFiles)
            .ToList()
            ?? [];

        return new ContributorPermissionSelection(
            CanChangeApplication: Has(permissions, ResourceType.Application, AccessType.Write),
            CanViewUploadedFiles: Has(permissions, ResourceType.ApplicationFiles, AccessType.Read),
            CanUploadFiles: Has(permissions, ResourceType.ApplicationFiles, AccessType.Write),
            CanDeleteUploadedFiles: Has(permissions, ResourceType.ApplicationFiles, AccessType.Delete));
    }

    /// <summary>
    /// The selection as the change-permissions form treats it, so two selections can be compared with <c>==</c>:
    /// file options are off when the form has no file options (<paramref name="showFilePermissions"/> false),
    /// and upload or delete implies view uploaded files (the API grants files Read in that case).
    /// </summary>
    public ContributorPermissionSelection Normalised(bool showFilePermissions)
    {
        if (!showFilePermissions)
            return this with { CanViewUploadedFiles = false, CanUploadFiles = false, CanDeleteUploadedFiles = false };

        return this with { CanViewUploadedFiles = CanViewUploadedFiles || CanUploadFiles || CanDeleteUploadedFiles };
    }

    private static bool Has(
        IEnumerable<UserPermissionDto> permissions,
        ResourceType resourceType,
        AccessType accessType) =>
        permissions.Any(permission =>
            permission.ResourceType == resourceType && permission.AccessType == accessType);
}
