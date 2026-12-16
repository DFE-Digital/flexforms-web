# Feature: Form engine

## 1. Purpose

Render template tasks/pages/fields with GOV.UK components, conditional logic, collection and derived flows, save/complete/submit.

## 2. Entry points

- `Pages/FormEngine/RenderForm.cshtml.cs` (+ `RenderForm.Support.cs`)
- Application: `IPrepareFormEngineGet`, `ISaveFormPage`, `ICompleteFormTask`, `ISubmitFormApplication`, file use cases
- Infrastructure: `FormStateManager`, `ConditionalLogicEngine`, `ConditionalLogicOrchestrator`, `DerivedCollectionFlowService`
- Domain: `FormRouteParser`, `FormStepPolicy`
- Field partials: `Views/Shared/Fields/_*.cshtml` (including `_DynamicTextDisplayField.cshtml`)
- Dynamic text: `Pages/FormEngine/DynamicTextDisplayRenderer.cs`, wired in `FieldRendererService` and `ServiceCollectionExtensions`

## 3. Flow

GET prepare → render field partials. POST save → validate → merge into accumulated JSON → API add-response (full body) → navigate (standard / collection / derived). Complete task / submit call API.

## 4. State

Session accumulated data + `CurrentAccumulatedApplicationId`. API is source of truth; session is a working copy. **Never save session if it belongs to another application.**

## 5. Other repos

API applications/files endpoints. Prism flattens the JSON Web produces.

## 6. Rules

See [`../business-rules.md`](../business-rules.md). Conditional logic from template JSON. Collection items have their own pages; deleting an item must clean associated files.

## 7. Edge cases

- Two-tab contamination.
- Redis miss treated as empty session (must throw).
- `returnToSummaryPage` vs newly visible pages.
- Date display (**Verified**): plain `date` fields are stored as `yyyy-MM-dd` and entered as Day/Month/Year boxes. `DisplayHelpers.FormatStoredDate` turns that into `dd-MM-yyyy`. Used by the task summary (`_TaskSummary.cshtml`), regular preview rows, and collection-flow columns in both the task summary (`BuildCollectionFormattedValue`) and the application preview (`BuildPreviewCollectionFieldValue`), once the column's field type is `date`. `GetFormattedFieldValue` still returns the stored string.
- File validation status text (**Verified**): `_UploadComplexField.cshtml` resolves labels with `FileValidationUi.StatusText(status, complexField.validationStatusText)`, and renders the resolved labels as `data-status-text-*` attributes on the `data-file-validation-status` cell so `notifications.js` live (SignalR) updates use the same per-field text. Blank falls back to the defaults.
- Complex field name (**Verified**): `complexField.label` on a question replaces the tenant FormEngine Label in `{name}` and in `GetFieldItemLabel` (summary rows such as "Local authority 1"). Blank keeps the tenant Label. `confirmationTitle` replaces the confirmation heading. `{name}` is the sentence name. Blank keeps "Is this the right {name}?" (`ComplexFieldConfirmationTitle`).
- Task auto-completion (**Verified**): see [`../business-rules.md`](../business-rules.md#task-auto-completion). Wired as decorators (`AutoCompletingSaveFormPage`, `AutoCompletingRemoveCollectionItem`, `AutoCompletingDeleteFormFile`) registered in `ServiceCollectionExtensions`. Summary partials use `BaseFormEngineModel.IsAutoCompleteEnabled` to swap the checkbox for inset text; Template Studio preview uses `TemplateStudioPreviewModel.IsAutoCompleteEnabled`. `FormEngineOutcome` is a record; use `with` to tweak outcomes in decorators.
- Dynamic text display (**Verified**): type `dynamic-text-display`. `DynamicTextDisplayRenderer` resolves `{user.fullName}` / `{user.email}` from claims and `{field.fieldId}` from formatted accumulated answers (`IFieldFormattingService`). Whitespace inside the braces is allowed, as in `InterpolatedString`. An unanswered `field.*` / `user.*` placeholder renders as empty text, unless it has a `?? fallback`, which is kept (`InterpolatedString` would otherwise print the raw `{...}`). This is decided per occurrence by rewriting the text before interpolation (`DynamicTextDisplayRenderer.Interpolate`), not per key, so a bare `{field.x}` and `{field.x ?? text}` in the same block each behave correctly. Don't put an empty value in the data dictionary: it would stop every fallback for that key. Other braces are left as written. Output is `MarkdownSafe` HTML; `RenderPlainLabel` (preview row heading) HTML-decodes the result because formatted answers are encoded and the row key is encoded again by Razor. `_FormPage.cshtml` passes the saved answers (`FormData`) with the page's `Data` on top into field partials, because after a failed save `Data` holds only the posted fields. Template Studio preview passes its scoped answers (`Model.Data`, or `Model.Answers` on the all-pages view). `FieldRequirementService` and `FormValidationOrchestrator` skip display-only fields; `_TaskSummary` omits them. Preview rows: `FormEnginePresentationComposer.TryBuildTextBlockPreviewRow` only when `showInPreview == true` (regular, derived, and collection preview paths; each skips a block that a rule hides, via `IsFieldHidden` or `IsFieldHiddenForItem`); otherwise display-only fields do not appear as answer rows. Derived preview placeholder data merges application answers, declaration answers, then `DerivedCollectionItem.PrefilledData` via `TryAdd` (same precedence as `FormEngineDerivedItems.LoadItemData` / Template Studio preview).
- Derived flows vs multi-collection flows are different models — don’t share serializers casually.
- Hidden-answer clean-up on save (**Verified**): `SaveFormPageService` uses `HiddenAnswerPruner`. A collection item save (`AppendCollectionItemToSessionAsync` → `RemoveHiddenItemAnswersAsync`) drops answers the item now hides from the item and its flow progress (`ICollectionFlowProgressStore.RemoveFields`). A standard page save (`RemoveHiddenTopLevelAnswersAsync`) drops top-level answers that this save hid, across all task pages, via `IApplicationResponseService.RemoveFormData`. Passes repeat until nothing more is removed; uploads are kept; any rule error removes nothing. See [`../known-pitfalls.md`](../known-pitfalls.md) #38.
- Derived-flow answers for items no longer in the source list stay in the response body (#39). Read them through the current source items, without de-duplicating ids (the task page lists repeated items too).
- Infected upload filter / Redis infected-file store.
- Upload breadcrumbs and failures (**Verified**, `UploadFormFileService.LogUploadOutcome`): one `File upload {UploadOutcome}` log line per attempt (`Uploaded`, `Failed`, `RejectedNoFile`, `RejectedDuplicateName`, `RejectedTooManyFiles`) with field id, extension, size, content type and `FileNameNormalised`; never the file name. If something in front of the API (gateway firewall) refuses the upload, the user sees `ServiceErrorMessages.FileUploadFailed` with an error reference, not a permission message (`ExternalApiPageExceptionFilter`, see [`../known-pitfalls.md`](../known-pitfalls.md) #34).
- Upload file limit (**Verified**): `ComplexFieldConfiguration.MaxSelections` on the tenant's upload complex field is the maximum file count (0 = none). `UploadFieldFileLimit` finds the field in the current task/flow first (field ids may repeat across collection and derived flows), then the rest of the task, then the whole template. The current flow comes from `FlowId`, `DerivedFlowId`, or the page route (`{flowId}/derived/{itemId}/{pageId}`), because derived-flow uploads only carry it in the route (`UploadFieldFileLimit.CurrentFlowId`). Enforced in `UploadFormFileService` before the API upload (needs `state.Template`), backstopped in `FormValidationOrchestrator` on save (decided by the configured `FieldType`, not the id), and shown in `_UploadComplexField.cshtml`. The standalone `UploadFile` page saves files straight to the application, so it refuses the upload when the template can't be loaded. `RenderForm` keeps going without it, because its uploads only reach the session and the save-time check still applies.
- Derived-flow uploads share one file list across all items of the flow, so the file limit counts every item's files together. Design constraint, see [`../known-pitfalls.md`](../known-pitfalls.md) #14. **Historical:** `MaxSelections` was only read by autocomplete, so upload limits were silently ignored.

## 8. Tests

Application FormEngine tests, Infrastructure conditional-logic tests, Web RenderForm characterization tests, Playwright create-and-submit journeys.

## 9. Limits

Engine is template-driven; product-specific behaviour belongs in JSON + tenant FormEngine settings, not hardcoded Transfers logic. RenderForm was historically huge; keep new logic in services.
