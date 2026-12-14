using GovUK.Dfe.FlexForms.Application.Interfaces;
using GovUK.Dfe.FlexForms.Domain.Models;
using GovUK.Dfe.FlexForms.Web.Pages.Shared;
using GovUK.Dfe.FlexForms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Task = System.Threading.Tasks.Task;

namespace GovUK.Dfe.FlexForms.Web.Pages.FormEngine
{
    /// <summary>
    /// Base class for form engine page models containing common functionality
    /// </summary>
    public abstract class BaseFormEngineModel(
        IFieldRendererService renderer,
        IApplicationResponseService applicationResponseService,
        IFieldFormattingService fieldFormattingService,
        ITemplateManagementService templateManagementService,
        IApplicationStateService applicationStateService,
        IFormStateManager formStateManager,
        IFormNavigationService formNavigationService,
        ILogger logger)
        : BaseFormPageModel(renderer, applicationResponseService, fieldFormattingService, templateManagementService,
            applicationStateService, logger)
    {
        protected readonly IFormStateManager _formStateManager = formStateManager;
        protected readonly IFormNavigationService _formNavigationService = formNavigationService;

        public FormState CurrentFormState { get; set; }
        public TaskGroup CurrentGroup { get; set; }
        public Domain.Models.Task CurrentTask { get; set; }
        public Domain.Models.Page CurrentPage { get; set; }

        public bool IsAutoCompleteEnabled => Domain.Models.Task.IsAutoCompletionApplicable(
            CurrentTask,
            Template,
            id => FormConditionalState.HidesField(CurrentConditionalState, id),
            id => FormConditionalState.HidesPage(CurrentConditionalState, id));

        /// <summary>Conditional state used to decide which required questions are visible.</summary>
        protected virtual FormConditionalState? CurrentConditionalState => null;

        [BindProperty(SupportsGet = true, Name = "taskId")] public string TaskId { get; set; } = string.Empty;
        [BindProperty(SupportsGet = true, Name = "pageId")] public string CurrentPageId { get; set; } = string.Empty;
        [BindProperty(SupportsGet = true, Name = "flowId")] public string? FlowId { get; set; }
        [BindProperty(SupportsGet = true, Name = "instanceId")] public string? InstanceId { get; set; }

        protected FormState GetCurrentFormState() =>
            _formStateManager.GetCurrentState(ReferenceNumber, TaskId, CurrentPageId);

        /// <summary>
        /// Ensures <see cref="CurrentFormState"/> is populated when returning <see cref="PageResult"/> from an exception filter.
        /// File upload validation should prefer FormErrorStore + ReturnUrl redirect instead.
        /// </summary>
        public void EnsureFormStateForErrorDisplay()
        {
            if (CurrentFormState == default)
                CurrentFormState = GetCurrentFormState();
        }

        /// <summary>
        /// True when the page model has enough state to render its partial view without throwing.
        /// If a failure occurred before template or page state was resolved, callers should redirect
        /// to an error page rather than returning <see cref="PageResult"/>.
        /// </summary>
        public bool CanRenderForErrorDisplay()
        {
            EnsureFormStateForErrorDisplay();
            if (Template is null)
                return false;

            return CurrentFormState switch
            {
                FormState.FormPage => CurrentPage is not null,
                FormState.TaskSummary => CurrentTask is not null,
                FormState.DerivedCollectionFlowSummary or FormState.ApplicationPreview => true,
                _ => false
            };
        }

        protected string GetBackLinkUrl() =>
            _formNavigationService.GetBackLinkUrl(CurrentPageId, TaskId, ReferenceNumber);

        /// <summary>
        /// Exposes the back link URL to Razor views that cannot call protected methods.
        /// </summary>
        public string BackLinkUrl => GetBackLinkUrl();

        protected async Task CommonFormEngineInitializationAsync()
        {
            try
            {
                await CommonInitializationAsync();
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "CommonFormEngineInitializationAsync - Error in CommonInitializationAsync");
                throw;
            }

            try
            {
                CurrentFormState = GetCurrentFormState();
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "CommonFormEngineInitializationAsync - Error getting current form state");
                throw;
            }
        }
    }
}
