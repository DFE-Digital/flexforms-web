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
