using GovUK.Dfe.CoreLibs.Contracts.ExternalApplications.Models.Request;
using GovUK.Dfe.CoreLibs.Contracts.ExternalApplications.Models.Response;
using GovUK.Dfe.FlexForms.Api.Client.Contracts;
using GovUK.Dfe.FlexForms.Application.Admin;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Task = System.Threading.Tasks.Task;

namespace GovUK.Dfe.FlexForms.Application.Tests.Admin;

public class UserManagerEditAdminServiceTests
{
    private readonly IUsersClient _users = Substitute.For<IUsersClient>();
    private readonly ITemplatesClient _templates = Substitute.For<ITemplatesClient>();
    private readonly IRolesClient _roles = Substitute.For<IRolesClient>();
    private readonly UserManagerEditAdminService _service;
    private readonly Guid _userId = Guid.NewGuid();
    private readonly UserManagerEditWorkState _state;

    public UserManagerEditAdminServiceTests()
    {
        _templates.GetAccessibleTemplatesAsync(Arg.Any<CancellationToken>()).Returns([]);
        _roles.ListAsync(Arg.Any<CancellationToken>()).Returns(
        [
            new TenantRoleDto { RoleId = Guid.NewGuid(), Name = "User", IsSystem = true },
            new TenantRoleDto { RoleId = Guid.NewGuid(), Name = "Caseworker", IsSystem = false }
        ]);

        _service = new UserManagerEditAdminService(
            _users,
            _templates,
            _roles,
            NullLogger<UserManagerEditAdminService>.Instance);

        _state = new UserManagerEditWorkState
        {
            UserId = _userId,
            UserName = "Ada Lovelace",
            UserEmail = "ada@example.com",
            Role = "Caseworker",
            AssignableRoles = ["User", "Caseworker"],
            SelectedTemplateIds = [Guid.NewGuid()]
        };
    }

    [Fact]
    public async Task LoadAsync_ShouldRedirect_WhenUserIsMissing()
    {
        _users.GetTenantUsersAsync(
                Arg.Any<int?>(),
                Arg.Any<int?>(),
                Arg.Any<Guid?>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>())
            .Returns(EmptyPage());

        var result = await _service.LoadAsync(_state);

        Assert.Equal(AdminPageOutcomeKind.RedirectToPage, result.Kind);
        Assert.Equal(UserManagerEditMessages.UserNotFound, result.ErrorMessage);
    }

    [Fact]
    public async Task UpdateAsync_ShouldStay_WhenRoleIsNotAssignable()
    {
        _state.Role = "Admin";

        var result = await _service.UpdateAsync(_state);

        Assert.Equal(AdminPageOutcomeKind.StayOnPage, result.Kind);
        Assert.Contains(result.Errors, e => e.Message == UserManagerEditMessages.InvalidRole);
        await _users.DidNotReceive().AssignUserRoleAsync(
            Arg.Any<AssignUserRoleRequest>(),
            Arg.Any<bool?>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_ShouldAssignRoleAndTemplates_WhenRoleChanged()
    {
        _users.GetTenantUsersAsync(
                Arg.Any<int?>(),
                Arg.Any<int?>(),
                Arg.Any<Guid?>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>())
            .Returns(Page(new TenantUserDto
            {
                UserId = _userId,
                Name = "Ada Lovelace",
                Email = "ada@example.com",
                Role = "User"
            }));

        var result = await _service.UpdateAsync(_state);

        Assert.Equal(AdminPageOutcomeKind.RedirectToPage, result.Kind);
        Assert.Equal(UserManagerEditMessages.Updated, result.SuccessMessage);
        await _users.Received(1).AssignUserRoleAsync(
            Arg.Is<AssignUserRoleRequest>(r =>
                r.Name == "Ada Lovelace"
                && r.Email == "ada@example.com"
                && r.Role == "Caseworker"),
            false,
            Arg.Any<CancellationToken>());
        await _users.Received(1).UpdateUserTemplateAccessAsync(
            _userId,
            Arg.Any<UpdateUserTemplateAccessRequest>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_ShouldUpdateTemplatesOnly_WhenRoleIsUnchanged()
    {
        _users.GetTenantUsersAsync(
                Arg.Any<int?>(),
                Arg.Any<int?>(),
                Arg.Any<Guid?>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>())
            .Returns(Page(new TenantUserDto
            {
                UserId = _userId,
                Name = "Ada Lovelace",
                Email = "ada@example.com",
                Role = "Caseworker"
            }));

        var result = await _service.UpdateAsync(_state);

        Assert.Equal(AdminPageOutcomeKind.RedirectToPage, result.Kind);
        Assert.Equal(UserManagerEditMessages.Updated, result.SuccessMessage);
        await _users.DidNotReceive().AssignUserRoleAsync(
            Arg.Any<AssignUserRoleRequest>(),
            Arg.Any<bool?>(),
            Arg.Any<CancellationToken>());
        await _users.Received(1).UpdateUserTemplateAccessAsync(
            _userId,
            Arg.Any<UpdateUserTemplateAccessRequest>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task LoadAsync_ShouldStayAndPopulateUser_WhenUserExists()
    {
        var templateId = Guid.NewGuid();
        _templates.GetAccessibleTemplatesAsync(Arg.Any<CancellationToken>()).Returns([
            new TemplateDto { TemplateId = templateId, Name = "Transfers", CreatedOn = DateTime.UtcNow }
        ]);
        _users.GetTenantUsersAsync(
                Arg.Any<int?>(),
                Arg.Any<int?>(),
                Arg.Any<Guid?>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>())
            .Returns(Page(new TenantUserDto
            {
                UserId = _userId,
                Name = "Ada Lovelace",
                Email = "ada@example.com",
                Role = "Caseworker",
                Templates = [new TenantUserTemplateDto { TemplateId = templateId, TemplateName = "Transfers" }]
            }));
        _state.SelectedTemplateIds = [];

        var result = await _service.LoadAsync(_state);

        Assert.Equal(AdminPageOutcomeKind.StayOnPage, result.Kind);
        Assert.Equal("Ada Lovelace", _state.UserName);
        Assert.Equal("Caseworker", _state.Role);
        Assert.Equal(templateId, _state.SelectedTemplateIds.Single());
    }

    [Fact]
    public async Task LoadAsync_ShouldAppendExistingRole_WhenRoleIsNotAssignable()
    {
        _users.GetTenantUsersAsync(
                Arg.Any<int?>(),
                Arg.Any<int?>(),
                Arg.Any<Guid?>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>())
            .Returns(Page(new TenantUserDto
            {
                UserId = _userId,
                Name = "Ada Lovelace",
                Email = "ada@example.com",
                Role = "LegacyRole"
            }));
        _state.AssignableRoles = ["User"];

        var result = await _service.LoadAsync(_state);

        Assert.Equal(AdminPageOutcomeKind.StayOnPage, result.Kind);
        Assert.Contains("LegacyRole", _state.AssignableRoles);
    }

    [Fact]
    public async Task LoadAsync_ShouldRedirectWithError_WhenUserLookupFails()
    {
        _users.GetTenantUsersAsync(
                Arg.Any<int?>(),
                Arg.Any<int?>(),
                Arg.Any<Guid?>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>())
            .Throws(new InvalidOperationException("user lookup failed"));

        var result = await _service.LoadAsync(_state);

        Assert.Equal(AdminPageOutcomeKind.RedirectToPage, result.Kind);
        Assert.Contains(UserManagerEditMessages.LoadFailed, result.ErrorMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LoadForUpdateAsync_ShouldStay_WhenUserExists()
    {
        _users.GetTenantUsersAsync(
                Arg.Any<int?>(),
                Arg.Any<int?>(),
                Arg.Any<Guid?>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>())
            .Returns(Page(new TenantUserDto
            {
                UserId = _userId,
                Name = "Ada Lovelace",
                Email = "ada@example.com",
                Role = "Caseworker"
            }));

        var result = await _service.LoadForUpdateAsync(_state);

        Assert.Equal(AdminPageOutcomeKind.StayOnPage, result.Kind);
        Assert.Equal("ada@example.com", _state.UserEmail);
    }

    [Fact]
    public async Task LoadForUpdateAsync_ShouldPreserveExistingCustomRoleWithoutError_WhenRolesApiReturns403()
    {
        _roles.ListAsync(Arg.Any<CancellationToken>())
            .Throws(new ExternalApplicationsException("Forbidden", 403, string.Empty, new Dictionary<string, IEnumerable<string>>(), null));
        _users.GetTenantUsersAsync(
                Arg.Any<int?>(),
                Arg.Any<int?>(),
                Arg.Any<Guid?>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>())
            .Returns(Page(new TenantUserDto
            {
                UserId = _userId,
                Name = "Ada Lovelace",
                Email = "ada@example.com",
                Role = "Caseworker"
            }));
        _state.AssignableRoles = [];

        var loadResult = await _service.LoadForUpdateAsync(_state);
        Assert.Equal(AdminPageOutcomeKind.StayOnPage, loadResult.Kind);
        Assert.Empty(_state.Errors);
        Assert.Contains("User", _state.AssignableRoles);
        Assert.Contains("Caseworker", _state.AssignableRoles);

        var updateResult = await _service.UpdateAsync(_state);
        Assert.Equal(AdminPageOutcomeKind.RedirectToPage, updateResult.Kind);
        Assert.Equal(UserManagerEditMessages.Updated, updateResult.SuccessMessage);
    }

    [Fact]
    public async Task LoadForUpdateAsync_ShouldRedirect_WhenUserIsMissing()
    {
        _users.GetTenantUsersAsync(
                Arg.Any<int?>(),
                Arg.Any<int?>(),
                Arg.Any<Guid?>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>())
            .Returns(EmptyPage());

        var result = await _service.LoadForUpdateAsync(_state);

        Assert.Equal(UserManagerEditMessages.UserNotFound, result.ErrorMessage);
    }

    [Fact]
    public async Task UpdateAsync_ShouldRedirect_WhenUserIsMissing()
    {
        _users.GetTenantUsersAsync(
                Arg.Any<int?>(),
                Arg.Any<int?>(),
                Arg.Any<Guid?>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>())
            .Returns(EmptyPage());

        var result = await _service.UpdateAsync(_state);

        Assert.Equal(UserManagerEditMessages.UserNotFound, result.ErrorMessage);
    }

    [Fact]
    public async Task UpdateAsync_ShouldStay_WhenUpdateFails()
    {
        _users.GetTenantUsersAsync(
                Arg.Any<int?>(),
                Arg.Any<int?>(),
                Arg.Any<Guid?>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>())
            .Returns(Page(new TenantUserDto
            {
                UserId = _userId,
                Name = "Ada Lovelace",
                Email = "ada@example.com",
                Role = "Caseworker"
            }));
        _users.UpdateUserTemplateAccessAsync(
                _userId,
                Arg.Any<UpdateUserTemplateAccessRequest>(),
                Arg.Any<CancellationToken>())
            .Throws(new InvalidOperationException("update failed"));

        var result = await _service.UpdateAsync(_state);

        Assert.Equal(AdminPageOutcomeKind.StayOnPage, result.Kind);
        Assert.Contains(result.Errors, e => e.Message.Contains(UserManagerEditMessages.UpdateFailed));
    }

    private static PagedResultOfTenantUserDto EmptyPage() => Page();

    private static PagedResultOfTenantUserDto Page(params TenantUserDto[] items) =>
        new()
        {
            Items = items,
            TotalCount = items.Length,
            PageNumber = 1,
            PageSize = 1,
            TotalPages = items.Length == 0 ? 0 : 1
        };
}
