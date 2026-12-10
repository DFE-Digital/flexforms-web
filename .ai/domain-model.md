# Domain model (form engine)

This Domain layer models **templates**, not EA aggregates (those live in the API).

## Types

Under `Domain/Models/`: `FormTemplate`, `Task`, `Page`, `Field`, conditional-logic types, collection/derived flow configuration (`MultiCollectionFlowConfiguration`, `DerivedCollectionFlowConfiguration`).

**Display-only text blocks** (**Verified**): field type `dynamic-text-display` (`FormFieldTypes.DynamicTextDisplay`, `FormFieldTypes.IsDisplayOnly()`). JSON: `content` (markdown on the page), optional `showInPreview`, `previewLabel`, `previewContent` (check-your-answers when preview is on). No answer is stored; visibility rules still apply like other fields. flexforms-prism treats the type as display-only in catalogue building.

`ComplexField.ValidationStatusText` (**Verified**) is an optional `validationStatusText` object (`pending`/`passed`/`failed`, type `FileValidationStatusText`) for upload questions; blank or missing keys keep the `FileValidationUi` defaults. flexforms-prism flattening may need to ignore the new property.

`ComplexField.Label` (**Verified**) is an optional sentence name for one search question, stored as `complexField.label`. Blank keeps the tenant `FormEngine:ComplexFields` Label. Summary item labels use it as written. `ComplexField.ConfirmationTitle` (**Verified**) is an optional confirmation heading, stored as `confirmationTitle`. `{name}` is replaced with that sentence name. Blank keeps "Is this the right {name}?".

`Option.Tooltip` (**Verified**) is an optional per-option hint, stored as `options[].tooltip` (Markdown, same handling as the question `tooltip`). It is rendered only for `radios` (`Views/Shared/Fields/_RadiosField.cshtml`, `govuk-radios-item-hint`, via `MarkdownSafe.RenderHintWithClass`); checkboxes, dropdowns and search ignore it. Template Studio edits it only for radios. flexforms-prism reads only `options[].value` and `label` (`TemplateCatalogueBuilder`, `FieldCatalogWriter`), so it needs no change for this property.

`Field.ReadOnly` / `Field.PrefillValue` (**Verified**): optional `readOnly` (`bool?`) and `prefillValue` (`string?`) on `text` and `email` fields. When `readOnly` is `true`, `_TextInputField.cshtml` renders the input read-only and fills it from `prefillValue` (resolved via `DynamicTextDisplayRenderer.RenderPlainLabel`) if no saved value exists yet; the value is still submitted and stored normally.

`ValidationRule` `compareToField` (**Verified**): `type: "compareToField"` with `rule: { fieldId, operator }` (`notEquals` default, or `equals`), comparing a text answer against another text question anywhere in the template.

`Domain/FormEngine/`: `FormRouteParser`, `FormStepPolicy`, `CheckboxValueNormalizer`.

Session keys: `Domain/Caching/FormSessionKeys.cs` — includes `CurrentAccumulatedApplicationId`. Accumulated answers historically used a **single session key** for the browser session, not per application.

## Response envelope

Web transforms UI state to API JSON (`question`, `dataType`, `value`, `completed`). Collection-flow values are nested JSON. Prism flattening comments in `flexforms-prism` `ResponseParser` claim alignment with Web `TransformToResponseJson`.

Transport: saves (`ApplicationResponseService`) send Base64 and the API stores decoded JSON. Create sends raw `"{}"` and the API stores `InitialResponseBody` verbatim, so a caller that Base64-encodes on create (the Playwright `ApplicationBuilder` used to, `e30=`) leaves an encoded body until the first save. Every reader must accept both: `DashboardAnswerReader.DecodeResponseBody`, `ApplicationStatusService`, and `ApplicationStateService.LoadResponseDataIntoSessionAsync`. The last one used to parse raw only and logged `JsonReaderException: 'e' is an invalid start of a value` for those applications (**Verified**). Other load errors on a row are usually **bad payload** (**Historical** GitHub #59).

## Template Studio

Client-side editor in `wwwroot/js/template-studio/` mutates the same JSON the engine consumes. Raw JSON tab is advanced mode. Text blocks are normal `fields[]` entries with type `dynamic-text-display`, edited separately from questions (`newTextBlock()`, `isDisplayOnlyType()` in `template-document.js`).
