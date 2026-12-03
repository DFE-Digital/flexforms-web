using GovUK.Dfe.CoreLibs.Contracts.ExternalApplications.Models.Response;
using GovUK.Dfe.FlexForms.Application.Admin;
using GovUK.Dfe.FlexForms.Web.Pages.Admin;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using NSubstitute;

namespace GovUK.Dfe.FlexForms.Web.UnitTests.Pages.Admin;

public class ContributorManagementModelTests
{
    private readonly IContributorManagementAdmin _admin = Substitute.For<IContributorManagementAdmin>();
    private readonly ContributorManagementModel _model;

    public ContributorManagementModelTests()
    {
        _model = new ContributorManagementModel(_admin);
        PageModelTestContext.Attach(_model, TestPrincipals.Admin());
    }

    [Fact]
    public async Task OnGet_ShouldDoNothing_WithoutAnEmail()
    {
        await _model.OnGetAsync(CancellationToken.None);

        Assert.False(_model.EmailLookupPerformed);
        await _admin.DidNotReceiveWithAnyArgs().LookupByEmailAsync(default!, default);
    }

    [Fact]
    public async Task OnGet_ShouldRefuseAnInvalidEmail_WithoutLookingItUp()
    {
        _model.Email = " not-an-email ";

        await _model.OnGetAsync(CancellationToken.None);

        Assert.True(_model.HasError);
        Assert.Equal(ContributorManagementMessages.InvalidEmail, _model.ErrorMessage);
        await _admin.DidNotReceiveWithAnyArgs().LookupByEmailAsync(default!, default);
    }

    [Fact]
    public async Task OnGet_ShouldLookUpTheTrimmedEmailOnTheRequestedPage_AndShowWhatItFound()
    {
        var applicationId = Guid.NewGuid();
        _admin.LookupByEmailAsync(Arg.Do<ContributorManagementWorkState>(state =>
        {
            state.EmailLookupPerformed = true;
            state.LookedUpUserEmail = state.Email;
            state.LookedUpUserName = "Ada Applicant";
            state.CreatedApplications = [new CreatedApplicationInviteSummary { ApplicationId = applicationId, ApplicationReference = "APP-1" }];
            state.TotalCount = 11;
            state.TotalPages = 2;
            state.CurrentPage = 2;
        }), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
        _model.Email = " lead@example.com ";
        _model.CurrentPage = 2;

        await _model.OnGetAsync(CancellationToken.None);

        await _admin.Received(1).LookupByEmailAsync(
            Arg.Is<ContributorManagementWorkState>(s => s.Email == "lead@example.com" && s.CurrentPage == 2),
            Arg.Any<CancellationToken>());
        Assert.True(_model.EmailLookupPerformed);
        Assert.Equal("Ada Applicant", _model.LookedUpUserName);
        Assert.Equal("lead@example.com", _model.LookedUpUserEmail);
        Assert.Equal(applicationId, Assert.Single(_model.CreatedApplications).ApplicationId);
        Assert.Equal(11, _model.TotalCount);
        Assert.Equal(2, _model.TotalPages);
        Assert.Equal(2, _model.CurrentPage);
        Assert.False(_model.HasError);
    }

    [Fact]
    public async Task OnGet_ShouldShowTheLookupsError()
    {
        _admin.LookupByEmailAsync(Arg.Do<ContributorManagementWorkState>(state =>
        {
            state.HasError = true;
            state.ErrorMessage = "Lookup failed";
        }), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
        _model.Email = "lead@example.com";

        await _model.OnGetAsync(CancellationToken.None);

        Assert.True(_model.HasError);
        Assert.Equal("Lookup failed", _model.ErrorMessage);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public async Task OnPostLookupByReference_ShouldAskForAReference_WhenNoneIsGiven(string? reference)
    {
        _model.ReferenceNumber = reference;

        var result = await _model.OnPostLookupByReferenceAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.Equal("Enter an application reference number", Assert.Single(_model.ModelState[nameof(ContributorManagementModel.ReferenceNumber)]!.Errors).ErrorMessage);
        await _admin.DidNotReceiveWithAnyArgs().LookupAsync(default!, default);
    }

    [Fact]
    public async Task OnPostLookupByReference_ShouldLookUpTheTrimmedReference_AndShowItsContributors()
    {
        var templateId = Guid.NewGuid();
        _admin.LookupAsync(Arg.Do<ContributorManagementWorkState>(state =>
        {
            state.LookupPerformed = true;
            state.ApplicationReference = state.ReferenceNumber;
            state.TemplateId = templateId;
            state.TemplateName = "Transfer";
            state.Contributors = [new UserDto { Email = "contributor@example.com", Name = "Casey" }];
        }), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
        _model.ReferenceNumber = " APP-1 ";

        var result = await _model.OnPostLookupByReferenceAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        await _admin.Received(1).LookupAsync(
            Arg.Is<ContributorManagementWorkState>(s => s.ReferenceNumber == "APP-1"), Arg.Any<CancellationToken>());
        Assert.True(_model.LookupPerformed);
        Assert.Equal("APP-1", _model.ApplicationReference);
        Assert.Equal("Transfer", _model.TemplateName);
        Assert.Equal("contributor@example.com", Assert.Single(_model.Contributors).Email);
        Assert.Equal($"/applications/APP-1/contributors?templateId={templateId}", _model.BuildContributorsPageUrl("APP-1", templateId));
    }

    [Fact]
    public async Task OnPostLookupByReference_ShouldForgetEarlierValidationErrors()
    {
        _model.ModelState.AddModelError(nameof(ContributorManagementModel.Email), "Enter an email address");
        _model.ReferenceNumber = "APP-1";

        await _model.OnPostLookupByReferenceAsync(CancellationToken.None);

        Assert.True(_model.ModelState.IsValid);
    }

    [Theory]
    [InlineData(null, "Enter an email address")]
    [InlineData("  ", "Enter an email address")]
    [InlineData("not-an-email", ContributorManagementMessages.InvalidEmail)]
    public void OnPostLookupByEmail_ShouldStayOnThePage_WhenTheEmailIsMissingOrInvalid(string? email, string expected)
    {
        _model.Email = email;

        var result = _model.OnPostLookupByEmail();

        Assert.IsType<PageResult>(result);
        Assert.Equal(expected, Assert.Single(_model.ModelState[nameof(ContributorManagementModel.Email)]!.Errors).ErrorMessage);
    }

    [Fact]
    public void OnPostLookupByEmail_ShouldRedirectToTheFirstPageOfResults_ForTheTrimmedEmail()
    {
        _model.Email = " lead+1@example.com ";

        var result = _model.OnPostLookupByEmail();

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Equal("/admin/contributor-management?email=lead%2B1%40example.com&currentPage=1", redirect.Url);
    }

    [Fact]
    public void BuildContributorsPageUrl_ShouldLeaveOutAnEmptyTemplateId_AndEscapeTheReference()
    {
        Assert.Equal("/applications/APP%201/contributors", _model.BuildContributorsPageUrl("APP 1", null));
        Assert.Equal("/applications/APP-1/contributors", _model.BuildContributorsPageUrl("APP-1", Guid.Empty));
    }
}
