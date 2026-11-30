using GovUK.Dfe.CoreLibs.Contracts.ExternalApplications.Models.Response;
using GovUK.Dfe.FlexForms.Application.Admin;
using GovUK.Dfe.FlexForms.Application.Validation;
using GovUK.Dfe.FlexForms.Web.Pages.Admin;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using NSubstitute;

namespace GovUK.Dfe.FlexForms.Web.UnitTests.Pages.Admin;

public class RoleManagerModelTests
{
    private readonly IRoleManagerAdmin _admin = Substitute.For<IRoleManagerAdmin>();
    private readonly RoleManagerModel _model;
    private readonly PageModelTestContext _context;

    public RoleManagerModelTests()
    {
        _model = new RoleManagerModel(_admin);
        _context = PageModelTestContext.Attach(_model, TestPrincipals.Admin());
    }

    [Fact]
    public async Task OnPostDelete_ShouldDeleteTheRole_AndCarryTheSuccessToTheNextPage()
    {
        var roleId = Guid.NewGuid();
        _admin.DeleteAsync(Arg.Any<RoleManagerWorkState>(), roleId, Arg.Any<CancellationToken>())
            .Returns(AdminPageOutcome.Redirect(successMessage: RoleManagerMessages.Deleted));

        var result = await _model.OnPostDeleteAsync(roleId, CancellationToken.None);

        Assert.IsType<RedirectToPageResult>(result);
        await _admin.Received(1).DeleteAsync(Arg.Any<RoleManagerWorkState>(), roleId, Arg.Any<CancellationToken>());
        Assert.Equal(RoleManagerMessages.Deleted, _context.TempData["RoleManagerSuccess"]);
        Assert.False(_context.TempData.ContainsKey("RoleManagerError"));
    }

    [Fact]
    public async Task OnPostDelete_ShouldCarryTheApisErrorToTheNextPage_WhenTheRoleCannotBeDeleted()
    {
        _admin.DeleteAsync(default!, default, default)
            .ReturnsForAnyArgs(AdminPageOutcome.Redirect(errorMessage: "Users must be unassigned first."));

        var result = await _model.OnPostDeleteAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.IsType<RedirectToPageResult>(result);
        Assert.Equal("Users must be unassigned first.", _context.TempData["RoleManagerError"]);
        Assert.False(_context.TempData.ContainsKey("RoleManagerSuccess"));
    }

    [Fact]
    public async Task OnGet_ShouldShowTheMessagesCarriedFromTheLastAction_AndTheRoles()
    {
        var role = new TenantRoleDto { RoleId = Guid.NewGuid(), Name = "Caseworker" };
        _admin.LoadAsync(Arg.Do<RoleManagerWorkState>(state => state.Roles = [role]), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);
        _context.TempData["RoleManagerSuccess"] = RoleManagerMessages.Deleted;
        _context.TempData["RoleManagerError"] = "Something else went wrong";

        await _model.OnGetAsync(CancellationToken.None);

        Assert.True(_model.ShowSuccess);
        Assert.Equal(RoleManagerMessages.Deleted, _model.SuccessMessage);
        Assert.True(_model.HasError);
        Assert.Equal("Something else went wrong", _model.ErrorMessage);
        Assert.Same(role, Assert.Single(_model.Roles));
    }

    [Fact]
    public async Task OnGet_ShouldShowTheLoadError()
    {
        _admin.LoadAsync(Arg.Do<RoleManagerWorkState>(state =>
        {
            state.HasError = true;
            state.ErrorMessage = "Failed to load roles";
        }), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);

        await _model.OnGetAsync(CancellationToken.None);

        Assert.False(_model.ShowSuccess);
        Assert.True(_model.HasError);
        Assert.Equal("Failed to load roles", _model.ErrorMessage);
    }

    [Fact]
    public async Task OnPostCreate_ShouldNotCreate_WhenTheNameIsInvalid()
    {
        _model.ModelState.AddModelError(nameof(RoleManagerModel.NewRoleName), "Enter a role name");

        var result = await _model.OnPostCreateAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        await _admin.DidNotReceiveWithAnyArgs().CreateAsync(default!, default);
    }

    [Fact]
    public async Task OnPostCreate_ShouldCreateTheNamedRole_AndShowTheApisFieldErrors()
    {
        _admin.CreateAsync(default!, default).ReturnsForAnyArgs(AdminPageOutcome.Stay(
            errors: [new FormValidationError(nameof(RoleManagerModel.NewRoleName), "A role with that name already exists")]));
        _model.NewRoleName = "Reviewer";

        var result = await _model.OnPostCreateAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        await _admin.Received(1).CreateAsync(Arg.Is<RoleManagerWorkState>(s => s.NewRoleName == "Reviewer"), Arg.Any<CancellationToken>());
        Assert.Equal(
            "A role with that name already exists",
            Assert.Single(_model.ModelState[nameof(RoleManagerModel.NewRoleName)]!.Errors).ErrorMessage);
    }

    [Fact]
    public async Task OnPostRename_ShouldRenameTheRole_AndRedirect()
    {
        var roleId = Guid.NewGuid();
        _admin.RenameAsync(default!, default, default!, default).ReturnsForAnyArgs(AdminPageOutcome.Redirect(successMessage: "Role renamed."));

        var result = await _model.OnPostRenameAsync(roleId, "Senior reviewer", CancellationToken.None);

        Assert.IsType<RedirectToPageResult>(result);
        await _admin.Received(1).RenameAsync(Arg.Any<RoleManagerWorkState>(), roleId, "Senior reviewer", Arg.Any<CancellationToken>());
        Assert.Equal("Role renamed.", _context.TempData["RoleManagerSuccess"]);
    }

    [Fact]
    public async Task OnPostCreateFromTemplate_ShouldCreateFromTheChosenTemplate()
    {
        _admin.CreateFromTemplateAsync(default!, default!, default).ReturnsForAnyArgs(AdminPageOutcome.Redirect());

        var result = await _model.OnPostCreateFromTemplateAsync("caseworker", CancellationToken.None);

        Assert.IsType<RedirectToPageResult>(result);
        await _admin.Received(1).CreateFromTemplateAsync(Arg.Any<RoleManagerWorkState>(), "caseworker", Arg.Any<CancellationToken>());
    }
}
