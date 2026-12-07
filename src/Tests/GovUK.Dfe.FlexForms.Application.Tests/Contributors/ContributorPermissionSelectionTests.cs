using GovUK.Dfe.CoreLibs.Contracts.ExternalApplications.Enums;
using GovUK.Dfe.CoreLibs.Contracts.ExternalApplications.Models.Response;
using GovUK.Dfe.FlexForms.Application.Contributors;

namespace GovUK.Dfe.FlexForms.Application.Tests.Contributors;

public class ContributorPermissionSelectionTests
{
    private static readonly Guid ApplicationId = Guid.Parse("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa");
    private static readonly Guid OtherApplicationId = Guid.Parse("bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb");

    [Fact]
    public void FromContributor_MapsEveryGrantOnThisApplication()
    {
        var contributor = Contributor(
            Permission(ApplicationId, ResourceType.Application, AccessType.Read),
            Permission(ApplicationId, ResourceType.Application, AccessType.Write),
            Permission(ApplicationId, ResourceType.ApplicationFiles, AccessType.Read),
            Permission(ApplicationId, ResourceType.ApplicationFiles, AccessType.Write),
            Permission(ApplicationId, ResourceType.ApplicationFiles, AccessType.Delete));

        var selection = ContributorPermissionSelection.FromContributor(contributor, ApplicationId);

        Assert.Equal(new ContributorPermissionSelection(true, true, true, true), selection);
    }

    [Fact]
    public void FromContributor_ViewOnly_LeavesEditAndFileOptionsOff()
    {
        var contributor = Contributor(
            Permission(ApplicationId, ResourceType.Application, AccessType.Read));

        var selection = ContributorPermissionSelection.FromContributor(contributor, ApplicationId);

        Assert.Equal(new ContributorPermissionSelection(false, false, false, false), selection);
    }

    [Fact]
    public void FromContributor_IgnoresOtherApplicationsAndResourceTypes()
    {
        var contributor = Contributor(
            Permission(OtherApplicationId, ResourceType.Application, AccessType.Write),
            Permission(OtherApplicationId, ResourceType.ApplicationFiles, AccessType.Delete),
            Permission(ApplicationId, ResourceType.Notifications, AccessType.Write),
            Permission(ApplicationId, ResourceType.Application, AccessType.Read));

        var selection = ContributorPermissionSelection.FromContributor(contributor, ApplicationId);

        Assert.Equal(new ContributorPermissionSelection(false, false, false, false), selection);
    }

    [Fact]
    public void FromContributor_WhenAuthorizationMissing_ReturnsAllOff()
    {
        var selection = ContributorPermissionSelection.FromContributor(new UserDto(), ApplicationId);

        Assert.Equal(new ContributorPermissionSelection(false, false, false, false), selection);
    }

    [Fact]
    public void Normalised_WithoutFileOptions_TurnsFileOptionsOff()
    {
        var selection = new ContributorPermissionSelection(true, true, true, true);

        Assert.Equal(
            new ContributorPermissionSelection(true, false, false, false),
            selection.Normalised(showFilePermissions: false));
    }

    [Fact]
    public void Normalised_UploadOrDelete_ImpliesViewUploadedFiles()
    {
        Assert.Equal(
            new ContributorPermissionSelection(false, true, true, false),
            new ContributorPermissionSelection(false, false, true, false).Normalised(showFilePermissions: true));
        Assert.Equal(
            new ContributorPermissionSelection(false, true, false, true),
            new ContributorPermissionSelection(false, false, false, true).Normalised(showFilePermissions: true));
    }

    [Fact]
    public void Normalised_DetectsNoChange_ForTheSameGrants()
    {
        var current = ContributorPermissionSelection.FromContributor(
            Contributor(
                Permission(ApplicationId, ResourceType.Application, AccessType.Read),
                Permission(ApplicationId, ResourceType.Application, AccessType.Write),
                Permission(ApplicationId, ResourceType.ApplicationFiles, AccessType.Read)),
            ApplicationId).Normalised(showFilePermissions: true);

        var posted = new ContributorPermissionSelection(true, true, false, false).Normalised(showFilePermissions: true);

        Assert.Equal(current, posted);
    }

    [Fact]
    public void Normalised_DetectsChange_WhenOneTickDiffers()
    {
        var current = new ContributorPermissionSelection(true, true, false, false).Normalised(showFilePermissions: true);
        var posted = new ContributorPermissionSelection(false, true, false, false).Normalised(showFilePermissions: true);

        Assert.NotEqual(current, posted);
    }

    [Fact]
    public void Normalised_FormWithoutUploads_IgnoresExistingFileGrants()
    {
        // Contributor has file grants, but the form has no upload fields so the boxes are not shown.
        var current = ContributorPermissionSelection.FromContributor(
            Contributor(
                Permission(ApplicationId, ResourceType.Application, AccessType.Read),
                Permission(ApplicationId, ResourceType.ApplicationFiles, AccessType.Read),
                Permission(ApplicationId, ResourceType.ApplicationFiles, AccessType.Write)),
            ApplicationId).Normalised(showFilePermissions: false);

        var posted = new ContributorPermissionSelection(false, false, false, false).Normalised(showFilePermissions: false);

        Assert.Equal(current, posted);
    }

    private static UserDto Contributor(params UserPermissionDto[] permissions) =>
        new()
        {
            Authorization = new UserAuthorizationDto
            {
                Roles = ["User"],
                Permissions = permissions
            }
        };

    private static UserPermissionDto Permission(Guid applicationId, ResourceType resourceType, AccessType accessType) =>
        new()
        {
            ApplicationId = applicationId,
            ResourceType = resourceType,
            AccessType = accessType,
            ResourceKey = applicationId.ToString()
        };
}
