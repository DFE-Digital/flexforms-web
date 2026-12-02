# Feature: Form engine

## 1. Purpose

Render template tasks/pages/fields with GOV.UK components, conditional logic, collection and derived flows, save/complete/submit.

## 2. Entry points

- `Pages/FormEngine/RenderForm.cshtml.cs` (+ `RenderForm.Support.cs`)
- Application: `IPrepareFormEngineGet`, `ISaveFormPage`, `ICompleteFormTask`, `ISubmitFormApplication`, file use cases
- Infrastructure: `FormStateManager`, `ConditionalLogicEngine`, `ConditionalLogicOrchestrator`, `DerivedCollectionFlowService`
- Domain: `FormRouteParser`, `FormStepPolicy`
- Field partials: `Views/Shared/Fields/_*.cshtml`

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
- Dynamic text blocks (`dynamic-text-display`) (**Verified**): display-only — no answer stored, no `required` validation (`FormValidationOrchestrator` / template validation). Markdown `content` resolves `{user.*}` via registered `IDynamicContentSource` implementations (e.g. `CurrentUserContentSource`) and `{field.fieldId}` via `TemplateFieldPlaceholderBuilder` + `DynamicContentResolver`. Field answers use top-level `formData` first (including an explicit empty value at the root); answers only stored inside multi-collection item JSON or derived `{fieldId}_data_{itemId}` blobs are aggregated (comma-separated, item order) when the id is not on the root dictionary. `TemplateFieldPlaceholderBuilder` copies `formData` before enriching it so rendering cannot mutate session answers. Preview text blocks merge per-item declaration data over application `formData` before building placeholders. The domain whitelists only `field.*` placeholder keys against the template (`DynamicContentPlaceholders`, `FormTemplateAnswerFields`; collection tasks may have `Pages: null`). Rendered markup is in `_DynamicTextDisplayField.cshtml` with `data-field-id` so `conditionalLogic.js` can show/hide blocks. Application preview (`FormEnginePresentationComposer`) shows blocks when `showInPreview` is true on regular tasks, each collection item, and derived-flow item rows — not as summary columns. Task summary (`_TaskSummary.cshtml`) excludes display-only fields from answer rows.
- Date display (**Verified**): plain `date` fields are stored as `yyyy-MM-dd` and entered as Day/Month/Year boxes. `DisplayHelpers.FormatStoredDate` turns that into `dd-MM-yyyy`. Used by the task summary (`_TaskSummary.cshtml`), regular preview rows, and collection-flow columns in both the task summary (`BuildCollectionFormattedValue`) and the application preview (`BuildPreviewCollectionFieldValue`), once the column's field type is `date`. `GetFormattedFieldValue` still returns the stored string.
- File validation status text (**Verified**): `_UploadComplexField.cshtml` resolves labels with `FileValidationUi.StatusText(status, complexField.validationStatusText)`, and renders the resolved labels as `data-status-text-*` attributes on the `data-file-validation-status` cell so `notifications.js` live (SignalR) updates use the same per-field text. Blank falls back to the defaults.
- Complex field name (**Verified**): `complexField.label` on a question replaces the tenant FormEngine Label in `{name}` and in `GetFieldItemLabel` (summary rows such as "Local authority 1"). Blank keeps the tenant Label. `confirmationTitle` replaces the confirmation heading. `{name}` is the sentence name. Blank keeps "Is this the right {name}?" (`ComplexFieldConfirmationTitle`).
- Derived flows vs multi-collection flows are different models — don’t share serializers casually.
- Infected upload filter / Redis infected-file store.
- Upload file limit (**Verified**): `ComplexFieldConfiguration.MaxSelections` on the tenant's upload complex field is the maximum file count (0 = none). `UploadFieldFileLimit` finds the field in the current task/flow first (field ids may repeat across collection and derived flows), then the rest of the task, then the whole template. The current flow comes from `FlowId`, `DerivedFlowId`, or the page route (`{flowId}/derived/{itemId}/{pageId}`), because derived-flow uploads only carry it in the route (`UploadFieldFileLimit.CurrentFlowId`). Enforced in `UploadFormFileService` before the API upload (needs `state.Template`), backstopped in `FormValidationOrchestrator` on save (decided by the configured `FieldType`, not the id), and shown in `_UploadComplexField.cshtml`. The standalone `UploadFile` page saves files straight to the application, so it refuses the upload when the template can't be loaded. `RenderForm` keeps going without it, because its uploads only reach the session and the save-time check still applies.
- Derived-flow uploads share one file list across all items of the flow, so the file limit counts every item's files together. Design constraint, see [`../known-pitfalls.md`](../known-pitfalls.md) #14. **Historical:** `MaxSelections` was only read by autocomplete, so upload limits were silently ignored.

## 8. Tests

Application FormEngine tests, Infrastructure conditional-logic tests, Web RenderForm characterization tests, Playwright create-and-submit journeys.

## 9. Limits

Engine is template-driven; product-specific behaviour belongs in JSON + tenant FormEngine settings, not hardcoded Transfers logic. RenderForm was historically huge; keep new logic in services.
