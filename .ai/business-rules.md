# Business rules (Web)

API enforces persistence rules. Web enforces **navigation and UX** rules.

## Navigation (`SaveFormPageService` / `NavigateStandardPageAsync`)

**Verified** in `SaveFormPageService`:

- Save-and-continue uses `SaveFormPageService`, **not** a simpler helper that ignores conditionals.
- `navigationAfterSave` (`summary`, `linear` or `branch`) decides where a save goes. When it isn't set, `returnToSummaryPage: true` means `summary` and `false` means `linear` (`PageNavigationPolicy`).
- `summary` goes to the task summary even when a show-page conditional reveals another page. The revealed page is listed on the summary and blocks completion until it is answered. To go straight to the revealed page, use `branch`.
- `branch` goes to a page this page's answers reveal; if none, to the summary. `linear` goes to the next visible page in the task.
- The last visible page in a task always returns to the summary, whatever these settings say.

## Task auto-completion

**Verified.** Effective setting: task `autocompleteTaskWhenAllRequiredFieldsAnswered` ?? template setting ?? false (`Task.IsAutoCompleteEnabled`, static null-safe overload for callers that may lack task/template). Criteria are shared with manual completion (`TaskCompletionCriteria`: visible required fields, collection minimums, required item fields; derived items must be signed). Transition rule is `TaskAutoCompletionPolicy.DecideStatus`: criteria met → Completed; Completed that no longer meets criteria → InProgress (or NotStarted when no data); otherwise no change.

Runs after a successful page save, a confirmed collection item removal and a confirmed file deletion (decorators in `AutoCompletingDecorators.cs`), plus linked derived tasks whose source field was saved and any auto-completing tasks when a saved field triggers an enabled conditional rule. Auto-completion never persists status on HTTP GET (avoiding overwriting newer session answers from another tab/contributor). When auto-completion is on, the summary hides the "mark as complete" checkbox, so manual completion paths check `FormEngineWorkState.IsAutoCompleteEnabled`: a posted-without-checkbox summary must not revert a completed task.

Auto-completion only applies when the task has at least one visible required question, or a required collection/derived flow matching `Summary.Mode` (`Task.IsAutoCompletionApplicable`, `FieldRequirementPolicy`). Hidden required questions are ignored; with none visible the normal "mark as complete" checkbox is shown instead. Template Studio warns on save (non-blocking confirm) when an auto-completing task has no required questions. On collection/derived item routes, item-local `state.Data` is never merged over root data. Unticking a completed task uses `TaskDataPresence` too, so a task with only empty collections (`[]`, `{}`) reverts to Not started, otherwise In progress. `TaskAutoCompletionRunner` short-circuits before evaluating conditional logic when neither the target tasks nor any linked derived task has auto-completion enabled.

## Live templates

Saving a template version in admin does not change in-flight applications. Users only see live templates they can access. Admins can preview non-live. Template managers see every template but can only choose the ones they have been given; the rest are greyed out (see `.ai/features/admin-and-studio.md`).

## Contributors

Shown when template JSON `contributorPattern` is true (`ContributorPatternService`). Invites go through the API.

Invite page (`Contributors-Invite`) lets the lead applicant choose direct Application / ApplicationFiles grants for that invite (**Verified**). **View this {singular}** is always on (singular from template display copy, else Organisation `ApplicationTerminology`). Defaults follow the template `contributorRoleId` (`ContributorInviteDefaultAccess`): User / omitted → Change and all file options selected; any other role → view-only (Change off; View uploaded files on when the form has uploads). Labels use `ITemplateDisplayCopy.Singular` after `ITemplateCopyContext.Use` on the loaded template. The contributors list (`Contributors`) loads those grants with `GetContributorsAsync(..., includePermissionDetails: true)` and shows each invitee as a GOV.UK summary card (`ContributorAccessLabels` maps Application Read/Write and ApplicationFiles Read/Write/Delete to the same labels). File options are shown only when the template has an upload field (`TemplateUploadFieldDetector`, including pages under `Summary.Flows` / `Summary.DerivedFlows`). Upload or delete without “view files” still sends files Read. The API treats these flags as the effective grants for that application (re-invite replaces prior Application / ApplicationFiles grants; inviting the owner’s own email is rejected; role `Any` file read does not fill unticked boxes). GetMyPermissions returns `InviteScopedApplicationKeys` so Web claim reconstruction re-emits `ContributorInvite:{key}:Scope` markers. Template `contributorRoleId` still sets tenant membership only.

Changing a contributor's permissions (**Verified**, web only): each contributor card on `Contributors` has a grey (secondary) **Edit permissions** button, rendered as a link, to `Contributors-Invite?contributorId={userId}`. That page (`ContributorsInviteModel.IsEditing`) shows name and email read-only, prefills the checkboxes from the contributor's current grants (`ContributorPermissionSelection.FromContributor`, same source as `ContributorAccessLabels`), and **Save changes** posts the same `AddContributorRequest` as an invite. No API change: the API treats a re-invite of an existing email as "replace this application's Application / ApplicationFiles grants". Name and email always come from the API contributor list for that `contributorId`, never from the posted form. The lookup uses `IContributorService.TryGetApplicationContributorsAsync` (returns `null` on API failure), so a failed lookup is not mistaken for a missing contributor: on load the form is hidden behind an error with Try again / Back to contributors, and on save the form is shown again with the chosen ticks and an error (nothing is saved or redirected as if it worked; see `.ai/known-pitfalls.md` 30). If the saved ticks equal the contributor's current ones, **Save changes** does not call the API and just returns to the list (no re-invite, so no repeat "access granted" email). The comparison uses `ContributorPermissionSelection.Normalised(ShowFilePermissions)` on both sides: upload or delete implies view uploaded files, and on a form with no upload fields the file options count as off, so existing file grants are left alone rather than cleared. Only a successful lookup that does not contain the contributor (for example removed in another tab) redirects back to the list. Side effect: the API raises `ContributorPermissionsGrantedEvent` on every re-invite, so the contributor gets the "access granted" email again on each save. Suppressing that would need an API change.

## File summary display

Task summary filenames for complex uploads require tenant FormEngine `ComplexFields` `AllowMultiple: true`. Missing config → blank names though upload succeeded. Refresh tenant settings after changing FormEngine JSON.

## Who can change an application

**Verified** (`BaseFormPageModel.IsApplicationEditable`, `BaseFormPageModelTests`). Admins and SuperAdmins can change an application in any status; an admin save to a deleted application moves it back to In progress. Everyone else needs Write (or to be the lead applicant) and only while it is Created or In progress. A service-authenticated caller with an Admin role is not an admin. The API enforces the same rule (`ApplicationAmendmentPolicy`), so a stale page that posts anyway gets a 403, which `ExternalApiExceptionFilter` shows as the form with "You do not have permission to make changes to this application." (or the upload/delete equivalent), never a logout. On the standalone upload page (`/applications/{ref}/…/upload-file`) the filter instead sends the user back to the page's local return URL with the upload error saved in `IFormErrorStore`, and does so even when the 403 message mentions a token (`ExternalApiExceptionFilterTests`).

## Submit

Web calls API submit. File-validation banners update via SignalR; preview/submit pages may need reload if the gate still sees `Pending`.

## Custom statuses

Labels from API; Web dashboard columns are template-driven (`DashboardColumnResolver`, `DashboardAnswerReader`, `Dashboard.cshtml`). A field column can map a single `fieldId` or an optional list of `fieldIds` (e.g. conditional or independent questions inside a repeatable list or derived collection flow; when all paths share a collection prefix, each item contributes all of its non-empty matches in `fieldIds` order). `DashboardAnswerReader` also reads derived collection flow (repeated pages) answers stored under `{flowFieldId}_data_{itemId}` keys (both prefixed `flowFieldId.fieldId` and unprefixed `fieldId`). `DashboardApplicationsService` works out each row's current items per derived flow from the latest template (`DashboardDerivedItems`, via `IDerivedCollectionFlowService.GenerateItemsFromSourceField`), so those answers come out in source-list order, item-number paths (`flowFieldId[0]`) mean the source item in that position, and answers kept for items that left the source list are not shown (**Verified**). If the template cannot be loaded the reader falls back to every stored entry in storage order. Multiple resolved values render as a GOV.UK bullet list in `Dashboard.cshtml`; a single value renders as plain text.

## Hidden answers are removed on save

When a save hides questions (a `show` rule stops firing, or a `hide`/`skip` rule fires), their saved answers are removed: inside a list item, every answer the item hides; outside lists, answers that this save hid (already-hidden answers such as prefilled data are kept). Dependent answers go too. Uploads are kept. See `known-pitfalls.md` #38 (**Verified**).

## Complex field name

A search question can set `complexField.label`. That replaces the tenant `FormEngine:ComplexFields` Label in summary item labels and in the `{name}` part of the confirmation heading. Blank keeps the tenant Label. Template Studio edits it as **Name in a sentence**. `confirmationTitle` replaces the whole heading. Blank keeps "Is this the right {name}?".

## Display-only text blocks

Type `dynamic-text-display` is never required (`FieldRequirementService` + `FormFieldTypes.IsDisplayOnly`). Page save validation skips it (`FormValidationOrchestrator`). Task summary lists questions only (`_TaskSummary`). Check-your-answers preview shows optional markdown rows only when `showInPreview` is true (`FormEnginePresentationComposer`). New field types must be added to `TemplateValidationService.SupportedFieldTypes` or template save fails in admin.
