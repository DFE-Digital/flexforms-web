using System.Diagnostics.CodeAnalysis;
using GovUK.Dfe.FlexForms.Application.Admin;
using GovUK.Dfe.FlexForms.Application.Applications;
using GovUK.Dfe.FlexForms.Application.Dashboard;
using GovUK.Dfe.FlexForms.Application.FormEngine;
using GovUK.Dfe.FlexForms.Application.Interfaces;
using GovUK.Dfe.FlexForms.Application.Services;
using GovUK.Dfe.FlexForms.Infrastructure;
using GovUK.Dfe.FlexForms.Web.Configuration;
using GovUK.Dfe.FlexForms.Web.Interfaces;
using GovUK.Dfe.FlexForms.Web.Services;
using GovUK.Dfe.FlexForms.Web.ViewModels.FormEngine;
using GovUK.Dfe.FlexForms.Api.Client;
using GovUK.Dfe.FlexForms.Api.Client.Contracts;
using GovUK.Dfe.FlexForms.Api.Client.Extensions;

namespace GovUK.Dfe.FlexForms.Web.Extensions
{
    [ExcludeFromCodeCoverage]
    public static class ServiceCollectionExtensions
    {
        public static IServiceCollection AddExternalApplicationsApiClients(
            this IServiceCollection services,
            IConfiguration configuration)
        {
            var platformEnabled = configuration
                .GetSection(PlatformBootstrapOptions.SectionName)
                .Get<PlatformBootstrapOptions>()?.Enabled ?? false;

            bool? enableTokenExchange = platformEnabled ? true : null;

            services.AddExternalApplicationsApiClient<ITokensClient, TokensClient>(
                configuration, enableTokenExchange: enableTokenExchange);
            services.AddExternalApplicationsApiClient<IUsersClient, UsersClient>(
                configuration, enableTokenExchange: enableTokenExchange);
            services.AddExternalApplicationsApiClient<IRolesClient, RolesClient>(
                configuration, enableTokenExchange: enableTokenExchange);
            services.AddExternalApplicationsApiClient<IApplicationsClient, ApplicationsClient>(
                configuration, enableTokenExchange: enableTokenExchange);
            services.AddExternalApplicationsApiClient<ITemplatesClient, TemplatesClient>(
                configuration, enableTokenExchange: enableTokenExchange);
            services.AddExternalApplicationsApiClient<IHubAuthClient, HubAuthClient>(
                configuration, enableTokenExchange: enableTokenExchange);
            services.AddExternalApplicationsApiClient<INotificationsClient, NotificationsClient>(
                configuration, enableTokenExchange: enableTokenExchange);
            services.AddExternalApplicationsApiClient<IUserFeedbackClient, UserFeedbackClient>(
                configuration, enableTokenExchange: enableTokenExchange);
            services.AddExternalApplicationsApiClient<ITenantAdminClient, TenantAdminClient>(
                configuration, enableTokenExchange: enableTokenExchange);
            services.AddExternalApplicationsApiClient<IReportingExportClient, ReportingExportClient>(
                configuration, enableTokenExchange: enableTokenExchange);
            services.AddExternalApplicationsApiClient<IApplicationOwnerClient, ApplicationOwnerClient>(
                configuration, enableTokenExchange: enableTokenExchange);
            services.AddExternalApplicationsApiClient<IPlatformLedgerClient, PlatformLedgerClient>(
                configuration, enableTokenExchange: enableTokenExchange);
            return services;
        }

        public static IServiceCollection AddWebLayerServices(this IServiceCollection services)
        {
            services.AddInfrastructureDependencyGroup();

            services.AddScoped<IFieldRendererService, FieldRendererService>();
            services.AddScoped<Pages.FormEngine.DynamicTextDisplayRenderer>();
            services.AddScoped<IFormErrorStore, FormErrorStore>();
            services.AddSingleton<IAutocompleteAccessTokenProvider, AutocompleteAccessTokenProvider>();
            services.AddScoped<IAutocompleteService, AutocompleteService>();
            services.AddScoped<IApplicationStatusService, ApplicationStatusService>();
            services.AddScoped<ITemplateSelectionService, TemplateSelectionService>();
            services.AddScoped<ITemplateCacheInvalidator, TemplateCacheInvalidator>();

            services.AddScoped<ICollectionFlowProgressStore, CollectionFlowProgressStore>();
            services.AddScoped<IInfectedUploadFilter, InfectedUploadFilter>();
            services.AddScoped<IFormFileFieldService, FormFileFieldService>();
            services.AddSingleton<IPostedFormDataBinder, PostedFormDataBinder>();
            services.AddScoped<ICompleteFormTask, CompleteFormTaskService>();
            services.AddScoped<ISubmitFormApplication, SubmitFormApplicationService>();
            services.AddScoped<IPrepareFormEngineGet, PrepareFormEngineGetService>();
            services.AddScoped<SaveFormPageService>();
            services.AddScoped<ISaveFormPage>(sp => new AutoCompletingSaveFormPage(
                sp.GetRequiredService<SaveFormPageService>(), sp.GetRequiredService<TaskAutoCompletionRunner>()));
            services.AddScoped<ITaskAutoCompletionService, TaskAutoCompletionService>();
            services.AddScoped<TaskAutoCompletionRunner>();
            services.AddScoped<IDraftFormPreview, DraftFormPreviewService>();
            services.AddScoped<RemoveCollectionItemService>();
            services.AddScoped<IRemoveCollectionItem>(sp => new AutoCompletingRemoveCollectionItem(
                sp.GetRequiredService<RemoveCollectionItemService>(), sp.GetRequiredService<TaskAutoCompletionRunner>()));
            services.AddScoped<IUploadFormFile, UploadFormFileService>();
            services.AddScoped<DeleteFormFileService>();
            services.AddScoped<IDeleteFormFile>(sp => new AutoCompletingDeleteFormFile(
                sp.GetRequiredService<DeleteFormFileService>(), sp.GetRequiredService<TaskAutoCompletionRunner>()));
            services.AddScoped<IDownloadFormFile, DownloadFormFileService>();
            services.AddScoped<ITenantSettingsAdmin, TenantSettingsAdminService>();
            services.AddScoped<IReportingExportAdmin, ReportingExportAdminService>();
            services.AddScoped<ILedgerAdmin, LedgerAdminService>();
            services.AddScoped<IPlatformHandoff, PlatformHandoffService>();
            services.AddScoped<IEventMappingsAdmin, EventMappingsAdminService>();
            services.AddScoped<ITemplateManagerAdmin, TemplateManagerAdminService>();
            services.AddScoped<INewTenantAdmin, NewTenantAdminService>();
            services.AddScoped<IAdminHome, AdminHomeService>();
            services.AddScoped<IOrganisationSettingsAdmin, OrganisationSettingsAdminService>();
            services.AddScoped<IPrepareApplicationSubmittedPage, PrepareApplicationSubmittedPageService>();
            services.AddScoped<ICustomStatusLabelOverridesAdmin, CustomStatusLabelOverridesAdminService>();
            services.AddScoped<IContributorManagementAdmin, ContributorManagementAdminService>();
            services.AddScoped<IDashboardApplications, DashboardApplicationsService>();
            services.AddScoped<IUserManagerAdmin, UserManagerAdminService>();
            services.AddScoped<IUserManagerAddAdmin, UserManagerAddAdminService>();
            services.AddScoped<IUserManagerEditAdmin, UserManagerEditAdminService>();
            services.AddScoped<IUserManagerPermissionsAdmin, UserManagerPermissionsAdminService>();
            services.AddScoped<ITestAuthAuthenticatorCodeAdmin, TestAuthAuthenticatorCodeAdminService>();
            services.AddScoped<ITestAuthSignInLockAdmin, TestAuthSignInLockAdminService>();
            services.AddScoped<IRoleManagerAdmin, RoleManagerAdminService>();
            services.AddScoped<IRoleManagerPermissionsAdmin, RoleManagerPermissionsAdminService>();
            services.AddScoped<IFormEnginePresentationComposer, FormEnginePresentationComposer>();
            services.AddScoped<IApplicationMetadataResolver, ApplicationMetadataResolver>();

            return services;
        }
    }
}
