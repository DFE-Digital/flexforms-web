# FlexForms JSON Template Designer Manual

A practical guide for designing application forms as JSON. Written for product/content designers and developers who are new to the FlexForms engine. Examples follow the Transfer Applications template patterns.

If you have never seen JSON before, start with [§1.1 JSON in plain English](#11-json-in-plain-english).

**Related guide:** [Tenant Admin User Manual](Tenant-Admin-User-Manual.md) — live forms, access, and Tenant Settings (including [autocomplete / FormEngine](Tenant-Admin-User-Manual.md#147-autocomplete-search-formengine-complex-fields)).

---

## 1. What you are building

A FlexForms template is a **JSON document** that describes:

1. The **structure** of an application (sections → tasks → pages → questions)
2. The **controls** users fill in (text, radios, dates, uploads, search, etc.)
3. **Rules** that show, hide, or skip questions based on answers
4. Optional **repeatable lists** (add many trusts, academies, members…)
5. Optional **derived lists** (e.g. one declaration per trust already entered)

Users see a **GOV.UK-style task list**. Completing tasks moves status from Not started → In progress → Completed. Answers are stored by **`fieldId`**.

Think of the JSON as a blueprint. The engine renders it; you do not write HTML for each question.

### 1.1 JSON in plain English

You do not need to be a programmer. JSON is just **structured text** — a way of writing labelled facts so a computer can read them reliably.

Think of a paper form. Each box has a **name** (Date of birth, School name) and a **value** (the answer). JSON is the same idea, typed out:

```json
{
  "schoolName": "Oakwood Academy",
  "numberOfPupils": 420,
  "isLive": true
}
```

Read that as: the school name is Oakwood Academy, there are 420 pupils, and the form is live. Curly braces `{ }` mean “this is one record”. Each line is a **key** (the label, always in double quotes) then a colon, then the **value**.

#### The five kinds of value

| What it looks like | What it is | Everyday example |
|--------------------|------------|------------------|
| `"Oakwood Academy"` | **Text** (a string). Always inside double quotes. | A name, a question label, an id |
| `420` | **Number**. No quotes. | A count, an order (`1`, `2`, `3`) |
| `true` or `false` | **Yes / no**. No quotes, lowercase. | Is this field required? |
| `{ ... }` | **Object**. A group of labelled facts. | One field, one page, one task |
| `[ ... ]` | **List** (an array). Several things of the same kind, in order. | Several tasks, several questions |

There is also `null`, which means “nothing here”. FlexForms templates almost never need it.

#### Nesting — boxes inside boxes

A template is one big object. Inside it you put lists of task groups; inside those, lists of tasks; inside those, pages and fields. Same punctuation at every level:

```json
{
  "templateName": "School transfer",
  "taskGroups": [
    {
      "title": "About the school",
      "tasks": [
        {
          "title": "School name",
          "pages": [
            {
              "title": "What is the school called?",
              "fields": [
                {
                  "fieldId": "schoolName",
                  "type": "text",
                  "label": { "value": "School name" }
                }
              ]
            }
          ]
        }
      ]
    }
  ]
}
```

That is the same hierarchy as [§2](#2-big-picture-hierarchy), just written as JSON. You do not invent HTML; you fill in these labelled boxes.

#### Punctuation that must be right

JSON is fussy. The computer cannot guess what you meant.

1. **Keys use double quotes** — `"title"` not `title` and not `'title'`.
2. **A colon sits between the key and the value** — `"type": "text"`.
3. **Commas go between items, not after the last one.**
   - Right: `{ "a": 1, "b": 2 }`
   - Wrong: `{ "a": 1, "b": 2, }` ← extra comma
4. **Brackets must pair.** Every `{` needs a `}`, every `[` needs a `]`. Use an editor that highlights matching pairs (VS Code, or paste into [jsonlint.com](https://jsonlint.com/) to check).
5. **Do not put a comma between `}` and `]` when the `}` already closed the last list item** — close the object, then close the list: `} ]`.

A common slip when copying an example is leaving a trailing comma after the last field, or using a curly brace `{` where a list `[` was needed (`taskGroups` is always a list).

#### How this shows up in Admin

In **Template Manager** you paste or edit this text in the **JSON Schema** box and save a version. If a quote or comma is wrong, save is rejected and you see **There is a problem** with the parse error — usually “missing comma” or “unexpected character”. Fix the punctuation and save again. The rest of this manual is the **meaning** of each key once the text is valid JSON.

You don't have to write the JSON by hand. **Template Studio** (Template Manager → **Open in Template Studio**, see the [Template Studio User Manual](Template-Studio-User-Manual.md)) builds sections, tasks, pages, questions, options and checks with forms and writes this JSON for you. Its **JSON (advanced)** tab shows the result, and anything it has no form for is kept as you wrote it.

Saving also rejects a version when:

- two sections or two tasks share an id, two pages in the same task or list share a `pageId`, or two questions whose answers are stored at the top level share a `fieldId`. Questions in different repeatable lists can share a `fieldId`;
- a field `type` can't be shown (anything other than those in [§8](#8-field-types-with-examples), including plain `autocomplete`);
- a `radios`, `checkboxes` or `select` question has no options, or an option without a `value`;
- a `complexField` question has no `complexField.id`;
- a conditional logic rule's `triggerField`, or a `field` or `page` it affects, isn't in the template.

---

## 2. Big picture hierarchy

```
FormTemplate
 └── taskGroups[]          ← major sections on the task list
      └── tasks[]          ← rows under each section
           ├── pages[]     ← normal question pages (linear task)
           └── summary     ← OR collection / declaration flows
                ├── flows[]          (multiCollectionFlow)
                └── derivedFlows[]   (derivedCollectionFlow)
```

| Layer | User sees | You define |
|--------|-----------|------------|
| **Template** | Whole service form | Name, description, global rules |
| **Task group** | Heading on task list | e.g. “About transferring academies” |
| **Task** | Clickable task row | e.g. “Risks”, “Members” |
| **Page** | One screen / question | Title, fields, save behaviour |
| **Field** | One input | Type, label, validation |

**Rule of thumb**

- Use **`pages`** for a fixed sequence of questions.
- Use **`summary.mode = multiCollectionFlow`** when users must **add 0..N items**, each with its own mini-wizard.
- Use **`summary.mode = derivedCollectionFlow`** when items come from **another collection** (e.g. declarations for each outgoing trust).

In Transfer: “Trust details” uses a collection; “Reason and benefits” uses plain pages; “Declaration” uses derived flows.

---

## 3. Root template object

```json
{
  "templateId": "form-001",
  "templateName": "Transfer Applications",
  "description": "A dynamic form for Transfer Applications",
  "taskGroups": [ ],
  "conditionalLogic": [ ],
  "defaultFieldRequirementPolicy": "required",
  "hideFieldLabelWhenOnlyOneField": true,
  "contributorPattern": true,
  "dashboard": {
    "columns": [ ]
  },
  "applicationMetaData": {
    "items": [ ]
  }
}
```

| Property | Purpose |
|----------|---------|
| `templateId` | Logical id in the JSON (not the DB GUID). Keep stable across versions when possible. |
| `templateName` | Human name. |
| `description` | Short summary. |
| `taskGroups` | Required. At least one group with one task. |
| `conditionalLogic` | Optional. Show/hide/skip rules. |
| `defaultFieldRequirementPolicy` | `"required"` or `"optional"`. If a field has no `required` validation and no `required` flag, this policy applies. Transfer uses `"required"`. |
| `hideFieldLabelWhenOnlyOneField` | When `true` (default), a page with **exactly one** normal field hides that field’s label so the **page title** is the question. Complex fields are excluded from this behaviour. |
| `contributorPattern` | When `true` (default), invite-contributor features are available. Set `false` to hide them. |
| `contributorRoleId` | Optional GUID of a custom tenant role used as **tenant membership** for new invitees who are not already in the tenant. What they can do on the application is chosen by the lead applicant on the invite page. Admin, SuperAdmin and Administrator are rejected. See §3.3. |
| `dashboard` | Optional. Configures applications-dashboard columns (see §3.1). |
| `applicationMetaData` | Optional. Configures the metadata block on the application task list (see §3.2). |
| `displayCopy` | Optional. Per-template headings and buttons. A blank field uses the wording from Organisation settings. If that is also blank, the FlexForms default wording is used. See §3.4. |
| `emailTemplates` | Optional. GOV.UK Notify template IDs for this form. Keys match tenant `EmailTemplates` (for example `ApplicationSubmitted`). A blank or missing key keeps the tenant setting. See §3.5. |

### 3.1 Dashboard columns (`dashboard`)

The applications dashboard always uses column **headings** from the **latest published** template. Cell values come from each application’s own answers, looked up by stable **`fieldId`**. Older applications on earlier versions show blank cells when a field is missing.

```json
"dashboard": {
  "columns": [
    { "type": "system", "id": "reference", "order": 10 },
    { "type": "field", "fieldId": "incomingTrustName", "header": "Trust name", "order": 20 },
    { "type": "system", "id": "dateStarted", "order": 30 },
    { "type": "system", "id": "dateSubmitted", "order": 40 },
    { "type": "field", "fieldId": "proposedTransferDate", "header": "Proposed date", "order": 45 },
    { "type": "system", "id": "status", "order": 50 },
    { "type": "system", "id": "action", "order": 60 }
  ]
}
```

| Property | Purpose |
|----------|---------|
| `columns` | Ordered list of columns. When omitted, the default system columns are used. |
| `type` | `"system"` or `"field"`. If omitted and `fieldId` is set, treated as `"field"`. |
| `id` | System column id: `reference`, `dateStarted`, `dateSubmitted`, `status`, `action`. Optional, and not in the default set: `leadApplicantName`, `leadApplicantEmail`. |
| `fieldId` | Stable answer key for a field column. **Do not rename casually** — it is the contract across versions. |
| `header` | Column heading. Required for field columns (falls back to `fieldId` if blank). Optional override for system columns. |
| `order` | Lower first. If omitted, array order is used (`10`, `20`, …). |

**Rules**

- Maximum **3** `field` columns (extras are ignored).
- If you only list field columns, default system columns are merged in automatically.
- An `action` column is always kept so users can open an application.
- `leadApplicantName` and `leadApplicantEmail` show the current lead applicant. They are allowed only when you list them. They are not part of the default columns. After the lead applicant is changed, the cell shows the new person.
- Prefer scalar fields (text, date, radios, select). Uploads are a poor fit for a table cell.

**Collection-flow fields**

Answers inside a `multiCollectionFlow` are stored under the **flow** `fieldId` as an array of items (e.g. `detailsOfIncomingTrust`), not as top-level keys. Dashboard lookup still accepts the **inner** field id:

| `fieldId` | Result |
|-----------|--------|
| `incomingTrustsSearch-field-flow` | Finds that field in each collection item; complex search JSON uses `.name` (or title/label) for display. Multiple items are joined with `, `. |
| `incomingTrustsSearch-field-flow.name` | Same, but forces a nested property (same pattern as `itemTitleBinding`). Use this for any child of a complex/autocomplete object (`ukprn`, `companiesHouseNumber`, etc.). |
| `detailsOfIncomingTrust.incomingTrustsSearch-field-flow` | Explicit path: collection → nested field. |

Example (trust search inside “Trust details” flow):

```json
{ "type": "field", "fieldId": "incomingTrustsSearch-field-flow", "header": "Trust name", "order": 20 }
```

**Minimal custom-columns-only example** (inserted among defaults by `order`):

```json
"dashboard": {
  "columns": [
    { "fieldId": "incomingTrustName", "header": "Trust name", "order": 15 },
    { "fieldId": "proposedTransferDate", "header": "Proposed date", "order": 25 }
  ]
}
```

### 3.2 Application task list metadata (`applicationMetaData`)

The block under **Your application** (grey left border) can list up to **10** label/value rows. When `applicationMetaData` is omitted or `null`, the platform shows the default rows: application reference, application version, and lead applicant. New starter templates include `"applicationMetaData": null` alongside `"dashboard": null`.

```json
"applicationMetaData": {
  "items": [
    { "label": "Application reference", "fieldId": "application.reference", "order": 10 },
    { "label": "Application version", "fieldId": "application.version", "order": 20 },
    { "label": "Lead applicant", "fieldId": "application.leadApplicant", "order": 30 }
  ]
}
```

| Property | Purpose |
|----------|---------|
| `items` | Ordered list of rows. Maximum **10** entries. |
| `label` | Text shown before the value (for example `Application reference`). |
| `fieldId` | Binding path resolved at runtime (see below). |
| `order` | Lower first. If omitted, array order is used (`10`, `20`, …). |

**Binding paths (`fieldId`)**

| Path | Resolved value |
|------|----------------|
| `application.reference` | Application reference number |
| `application.version` | Template version used by the application |
| `application.leadApplicant` or `application.leadApplicantName` | Lead applicant display name |
| `application.leadApplicantEmail` | Lead applicant email |
| `field.{fieldId}` | Plain-text answer for a top-level form field (same lookup rules as dashboard field columns) |
| `{fieldId}` | Shorthand for a top-level field answer |

**Collection-flow fields** (same rules as dashboard §3.1): answers inside a `multiCollectionFlow` are stored under the flow `fieldId` as an array of items. Use dotted paths and **`[index]`** (zero-based) to read a specific item instead of joining every item with `, `.

| `fieldId` | Result |
|-----------|--------|
| `incomingTrustsSearch-field-flow` | Each collection item; complex values use `.name` (or title/label). Multiple items joined with `, `. |
| `incomingTrustsSearch-field-flow.name` | Nested property on each item (UKPRN, code, etc.). |
| `detailsOfIncomingTrust.incomingTrustsSearch-field-flow` | Explicit path: collection → nested field. |
| `detailsOfIncomingTrust[0].incomingTrustsSearch-field-flow.name` | **Indexed:** only the first collection item (`[1]` is the second, and so on). |
| `trusts-field-flow[1].name` | Second item’s `name` only. |

Property names are **case-sensitive** in template JSON (`label` and `fieldId`, lowercase).

**Validation on save:** Template Manager won't save a version whose `applicationMetaData` paths don't match the template, because those rows would show blank on the task list. Each problem is listed with the item index, label and a suggested fix. A version is rejected when:

- an `application.*` value isn't one of those listed above;
- a field or collection ID isn't defined on any task page or flow page (the closest match is suggested);
- a collection path names a field that isn't on that collection's pages (the collection's fields are listed);
- a child property (`.name`) or index (`[0]`) is used on a plain-value field such as text, email, radios, select, checkboxes or date. Child properties of lookup (`autocomplete` / `complexField`) and upload fields come from external data, so only the field itself is checked;
- the path is malformed, for example `a..b` or `items[x]`.

### 3.3 Contributor role (`contributorRoleId`)

Optional. Used only when `contributorPattern` is true.

```json
"contributorRoleId": "8f1c2d3e-4a5b-6c7d-8e9f-0a1b2c3d4e5f"
```

This value sets the **tenant membership role** for a newly invited person who is not already in the tenant. It does **not** decide Application / ApplicationFiles access when the invite includes explicit permissions (the FlexForms Web invite page always sends those).

| Value | Membership for a newly invited contributor |
|-------|---------------------------------------------|
| Omitted, empty, the User role id, or the name User | Membership uses the system **User** role. |
| Any other custom role in this tenant | Membership uses that role (if they are not already in the tenant). Custom roles must not grant Application or ApplicationFiles Write or Delete. |

**Invite permissions (Web):** the lead applicant chooses, for that application only:

- Application Read (always)
- Application Write (optional)
- ApplicationFiles Read / Write / Delete (optional; file options appear only when the template has upload fields). Upload or Delete also grants files Read.

Checkbox defaults on the invite page follow `contributorRoleId`: User / omitted → all options selected; any other role → Application Read and ApplicationFiles Read only (when uploads exist).

If an API client omits `permissions` on `AddContributorRequest`, the API keeps the older fallback: User membership → full Application and ApplicationFiles access; any other allowed role → Application Read and ApplicationFiles Read only.

The API rejects a missing role (when one is configured), a role from another tenant, and Admin, SuperAdmin or Administrator. It does not fall back to User. An existing membership is not changed. Grants already on the user are not removed, so someone who already has Write keeps it.

### 3.4 Per-template wording (`displayCopy`)

Optional object. Each property is a string. An empty or missing property uses the wording from Organisation settings for that field. If that is also blank, the FlexForms default wording is used. Placeholders: `{singular}`, `{plural}`, `{template_name}`, `{contributor_email}`.

```json
"displayCopy": {
  "terminology": { "singular": "visit", "plural": "visits" },
  "dashboard": {
    "mainHeading": "Your {plural}",
    "inProgressHeading": "{plural} in progress",
    "startNewHeading": "Start a new {singular}",
    "startNewHint": "",
    "startNewButtonText": "Start new {singular}"
  },
  "preview": {
    "pageHeading": "Check your answers",
    "submitHeading": "Submit your {singular}",
    "submitHint": "",
    "submitButtonText": "Submit"
  },
  "contributors": {
    "sectionHeading": "Contributors",
    "sectionBody": "You can invite other people to complete or view parts of this {singular}.",
    "inviteButtonText": "Invite contributors",
    "pageHeading": "Invite contributors",
    "intro": "",
    "signInText": "",
    "onceJoinedText": "",
    "addLaterText": "",
    "addButtonText": "Add a contributor",
    "proceedButtonText": "Go to {singular}",
    "currentHeading": "Current contributors"
  },
  "taskList": {
    "reviewButtonText": "Review {singular}",
    "viewButtonText": "View {singular}"
  },
  "submittedPage": {
    "panelTitle": "{singular} submitted",
    "bodyMarkdown": "We've sent you a confirmation email with your reference number.\n\n## What happens next\n\nYour {singular} will be reviewed."
  }
}
```

Wording is stored on the template version. Pages for an application in progress use that application's version. Dashboard headings use the latest template, as column headings do.

The notification banner, dashboard page size, filters, and `hideSubmitSection` are not in `displayCopy`. They stay in organisation settings.

### 3.5 Email templates (`emailTemplates`)

Optional object. Keys are fixed and match tenant `EmailTemplates`. Values are GOV.UK Notify template GUIDs. A missing or blank key uses the tenant setting.

```json
"emailTemplates": {
  "ApplicationSubmitted": "a4188604-0053-4d77-9ad2-720f6fbbdf0a",
  "ContributorInvited": "3a0e2130-ceea-48c9-8e3d-906431acc86f",
  "BugReportInternal": "8b51948c-d7d1-4a26-8ea6-f4a78a27ce5a",
  "BugReportUser": "6b0c7eb1-ec0b-4e6e-91e0-92c602ede7d8",
  "FeedbackOrSuggestionInternal": "73f684f4-875c-4d4b-b88a-b73f5f1e7c5b",
  "SupportRequestInternal": "d6577f06-cedd-4bb1-8274-a5399c5e7056",
  "SupportRequestUser": "2abe75fc-b772-4a02-89c2-0069f56a49b7"
}
```

`TestAuthPasswordEmail` stays on the tenant setting. It is not set per form.

---

## 4. Task groups

```json
{
  "groupId": "transferring-academies-group",
  "groupName": "About transferring academies",
  "groupOrder": 2,
  "groupStatus": "Incomplete",
  "tasks": [ ]
}
```

| Property | Notes |
|----------|--------|
| `groupId` | Unique id. Use kebab-case. |
| `groupName` | Shown as a section heading. |
| `groupOrder` | Sort order (1, 2, 3…). |
| `groupStatus` | Initial status text; engine updates as users progress. |
| `tasks` | Tasks in this section. |

Transfer groups: joining trust → transferring academies → leaving trusts → declaration.

---

## 5. Tasks

Two shapes:

### A. Linear task (pages only)

```json
{
  "taskId": "reason-and-benefits-trust",
  "taskName": "Reason and benefits",
  "caption": "{detailsOfIncomingTrust.incomingTrustsSearch-field-flow.name ?? Reason and benefits}",
  "taskOrder": 3,
  "taskStatus": "Incomplete",
  "pages": [ ],
  "summary": null,
  "startAtFirstPageWhenNotStarted": null,
  "visibleInTaskList": null
}
```

### B. Collection / derived task (summary, pages usually null)

```json
{
  "taskId": "incoming-trust-details",
  "taskName": "Trust details",
  "caption": null,
  "taskOrder": 1,
  "taskStatus": "Incomplete",
  "pages": null,
  "summary": {
    "mode": "multiCollectionFlow",
    "flows": [ ]
  },
  "visibleInTaskList": true
}
```

| Property | Notes |
|----------|--------|
| `taskId` | Unique. |
| `taskName` | Task list label. |
| `caption` | Optional text above page titles. Supports **bindings** (see §12). |
| `taskOrder` | Order within the group. |
| `taskStatus` | `"NotStarted"`, `"InProgress"`, `"Completed"`, `"CannotStartYet"`, or legacy `"Incomplete"`. |
| `pages` | Linear pages, or `null` if the task is collection-driven. |
| `summary` | Collection / derived configuration, or `null`. |
| `startAtFirstPageWhenNotStarted` | If `true`, opens first page instead of summary when not started. |
| `visibleInTaskList` | Set `true` for collection tasks that should appear on the task list. |

---

## 6. Pages

```json
{
  "pageId": "proposedTransferDate-page",
  "slug": "proposed-transfer-date",
  "title": "What is the proposed transfer date?",
  "description": "",
  "pageOrder": 2,
  "fields": [ ],
  "returnToSummaryPage": false,
  "navigationAfterSave": "linear",
  "saveButtonLabel": null
}
```

| Property | Notes |
|----------|--------|
| `pageId` | Unique id. Conditional logic often targets this. |
| `slug` | URL-friendly segment. |
| `title` | Main question / heading. |
| `description` | Extra body text (Markdown-friendly). Can include links and `{displayName}` in derived flows. |
| `pageOrder` | Order in the task or collection wizard. |
| `fields` | One or more fields. |
| `returnToSummaryPage` | Legacy. After save: return to task/collection summary (`true`) or continue the wizard (`false`). Used only when `navigationAfterSave` is omitted. Default `true`. |
| `navigationAfterSave` | Optional. Overrides `returnToSummaryPage` when set. Values: `"summary"` (always task summary), `"linear"` (next visible page in the task, else summary), `"branch"` (next page only if revealed by conditional logic from this page’s answers; otherwise summary). Omit on existing templates to keep current behaviour. **Regardless of these flags, if there is no next visible page left in the same task, Save and Continue always returns to the task summary.** |
| `saveButtonLabel` | Override button text, e.g. `"Sign the declaration"`. |

**Design tip:** Prefer **one question per page** (GOV.UK pattern). Put related short fields (name / phone / email) on one page when they form one “contact details” block.

**Navigation tip:** Use `"linear"` for a full wizard through the task. Use `"branch"` on questions that open conditional follow-ups so the user returns to the summary when the branch ends, instead of walking into the next always-visible question. Use `"summary"` when editing a single page from the task summary.

---

## 7. Fields — common properties

Every field shares this shape:

```json
{
  "fieldId": "incomingTrustAccountingOfficerFullName",
  "type": "text",
  "label": {
    "value": "Full name",
    "isVisible": true,
    "validationLabelValue": null
  },
  "placeholder": "Full name",
  "tooltip": "",
  "required": null,
  "order": 1,
  "visibility": { "default": true },
  "validations": [ ],
  "options": null,
  "complexField": null,
  "Value": null
}
```

| Property | Notes |
|----------|--------|
| `fieldId` | **Answer key**. Must be unique in the template. Never reuse casually; changing it breaks existing answers. |
| `semanticKey` | Optional reporting key. Only needed when you rename a field: set it to the old field's reporting key so reports carry on as one column (see 15.1). |
| `type` | Control type (next section). |
| `label.value` | Label text. |
| `label.isVisible` | Show label (`true`) or hide it (`false`) when the page title is enough. |
| `label.validationLabelValue` | Name used in errors (useful for dates: “Proposed transfer date”). |
| `placeholder` | Grey hint inside empty inputs. |
| `tooltip` | Hint under the label. Supports Markdown (including `##` / `###` headings at the **start of a line**, `**bold**`, lists, and links). Mid-line `###` is shown as plain text. |
| `required` | Optional bool; usually prefer a `required` **validation** instead. |
| `order` | Display order on the page. |
| `visibility.default` | Starting visibility before conditional logic runs. |
| `validations` | Rules (required, regex, maxLength…). |
| `options` | For radios / checkboxes / select. |
| `content` | Only for `type: "dynamic-text-display"`. Markdown shown to the applicant, with `{placeholders}` filled in — see [8.11](#811-dynamic-text-display--text-with-dynamic-content). |
| `showInPreview` | Only for `type: "dynamic-text-display"`. `true` also shows the text on the application preview page. Defaults to `false`. |
| `previewLabel` | Optional. Template for the **left column** on the preview page (placeholders allowed), for example `Signed by: {user.fullName}`. When omitted, the preview uses `label.value`. |
| `previewContent` | Optional. Markdown for the **right column** on the preview page (placeholders allowed). When omitted, the preview reuses `content`. |
| `complexField` | Only for `type: "complexField"`. Must include `id`. Optional `dropdownDisplay` and `confirmationDisplay` — see [8.10](#810-complexfield--search-or-upload). |
| `Value` | Leave `null` in the template (runtime answers live elsewhere). |

---

## 8. Field types (with examples)

### 8.1 `text` — single line

```json
{
  "fieldId": "memberName",
  "type": "text",
  "label": { "value": "Name", "isVisible": true },
  "validations": [
    { "type": "required", "rule": "", "message": "Enter the full name of the member" },
    { "type": "maxLength", "rule": 100, "message": "Full name must be 100 characters or less" }
  ]
}
```

Use for names, roles, short free text. For phone numbers Transfer still uses `text` + a **regex** validation (UK numbers).

---

### 8.2 `email`

```json
{
  "fieldId": "incomingTrustMainContactEmailAddress",
  "type": "email",
  "label": { "value": "Email address", "isVisible": true },
  "tooltip": "We'll only use it to contact them about this application",
  "validations": [
    { "type": "required", "rule": true, "message": "Enter an email address" }
  ]
}
```

Engine also checks email format even without an extra regex.

---

### 8.3 `character-count` — long answers with a limit

```json
{
  "fieldId": "reasonAndBenefitsTrustStrategicNeeds",
  "type": "character-count",
  "label": {
    "value": "What are the strategic needs of the trust?",
    "isVisible": false
  },
  "validations": [
    { "type": "maxLength", "rule": 2000, "message": "You must enter 2000 characters or less" },
    { "type": "required", "rule": true, "message": "Enter the strategic needs of the trust." }
  ]
}
```

- Pair with `maxLength` (characters) or `maxWords`.
- Transfer often hides the field label (`isVisible: false`) because the **page title** is the question.

---

### 8.4 `text-area`

Multi-line without the character-count widget. Use `character-count` when you need a visible limit (GOV.UK pattern).

---

### 8.5 `radios` — pick one

```json
{
  "fieldId": "incomingTrustTypeOfTrust",
  "type": "radios",
  "label": { "value": "What is the type of trust?", "isVisible": true },
  "options": [
    { "value": "Single academy trust", "label": "Single academy trust" },
    { "value": "Multi-academy trust", "label": "Multi-academy trust" }
  ],
  "validations": [
    {
      "type": "required",
      "rule": "",
      "message": "Select if it is a single academy trust or a multi academy trust"
    }
  ]
}
```

**Critical:** Conditional logic compares against **`options[].value`**, not `label`.  
Yes/No in Transfer is usually `"yes"` / `"no"` (lowercase). Elsewhere you may see `"Yes"` / `"No"` — be consistent and match rules exactly.

---

### 8.6 `checkboxes` — pick many

Same `options` shape as radios. Values are multi-select. Useful for “select all that apply”.

---

### 8.7 `select` — dropdown

Same `options` shape. Prefer radios for short lists (GOV.UK); use select for long lists.

---

### 8.8 `date`

```json
{
  "fieldId": "proposedTransferDate",
  "type": "date",
  "label": {
    "value": "What is the proposed transfer date?",
    "isVisible": false,
    "validationLabelValue": "Proposed transfer date"
  },
  "tooltip": "For example, 27 3 2026",
  "validations": [
    { "type": "required", "rule": true, "message": "Enter the proposed transfer date" }
  ]
}
```

Renders day / month / year. Engine checks completeness and that the date is real. Use `validationLabelValue` so errors read well when the visible label is hidden.

---

### 8.9 `autocomplete` (not supported)

Plain `autocomplete` can't be shown to applicants, so saving rejects it. Use **`complexField`** with a search complex field instead, as Transfer does for trusts and academies.

---

### 8.10 `complexField` — search or upload

A **search** (`autocomplete`) or **file upload** question backed by tenant configuration.

You **do not** put the API URL, API key, or OAuth client secret in the template. Those live in Tenant Settings category **`FormEngine`** (Target **Web**), as a `ComplexFields` entry whose `Id` matches `complexField.id`.

**Admin setup (auth, endpoint, default labels):** [Tenant Admin User Manual — 14.7 Autocomplete search](Tenant-Admin-User-Manual.md#147-autocomplete-search-formengine-complex-fields).

**You cannot invent a new search id in JSON alone.** Ask a tenant Admin to add the `Id` under FormEngine first (API endpoint plus either an API key **or** OAuth2 client credentials). Then use that same id here.

#### What you put in the template

| JSON on `complexField` | Required | What it does |
|------------------------|----------|----------------|
| `id` | Yes | Must match a `ComplexFields` `Id` in FormEngine (e.g. `TrustComplexField`, `EstablishmentComplexField`, `MemberComplexField`). PascalCase. |
| `label` | No | Name that replaces `{name}` in the confirmation heading, for example `"local authority"`. Leave it out to use the FormEngine `Label`. |
| `confirmationTitle` | No | Whole confirmation heading, for example `"Is this the correct {name}?"`. Leave it out for "Is this the right {name}?". |
| `dropdownDisplay` | No | How each search result is labelled in the dropdown (and in the box after the user chooses). Overrides the same setting in FormEngine when both are set. |
| `confirmationDisplay` | No | How the chosen answer is shown on **check your answers** / preview, and which properties appear on “Is this the right …?”. Overrides FormEngine when set. |
| `validationStatusText` | No | Upload fields only. Object with `pending`, `passed` and `failed` text shown in the Status column of the uploaded files table. Each upload question has its own. Blank or missing keys keep the defaults: `Validation pending`, `Validated`, `Validation failed`. Example: `"validationStatusText": { "passed": "Checked" }`. |

If both display properties are omitted, FlexForms keeps the built-in Trusts/Academies layout:

| Surface | Default (no expressions) |
|---------|---------------------------|
| Dropdown | Result `name`, plus UKPRN, code, and/or Companies House number when those properties exist on the API object |
| Check your answers | Bold **name**, then postcode, UKPRN, Companies House number when present |
| “Is this the right …?” | Trusts/academies-style fields depending on the config id |

#### Trust search (built-in ids, no display override)

```json
{
  "fieldId": "incomingTrustsSearch-field-flow",
  "type": "complexField",
  "label": { "value": "Trusts", "isVisible": false },
  "placeholder": "Start typing to search for Trusts...",
  "tooltip": "Enter at least 3 characters to search by name, UKPRN, or Companies House number",
  "complexField": { "id": "TrustComplexField" },
  "validations": [
    { "type": "regex", "rule": ".{3,}", "message": "You must enter 3 characters or more to search for a trust" },
    { "type": "required", "rule": true, "message": "Enter 3 characters or more to search for a trust" }
  ]
}
```

Stored value is a rich JSON object. Bindings like  
`{detailsOfIncomingTrust.incomingTrustsSearch-field-flow.name}` read nested properties.

#### Academy search

```json
"complexField": { "id": "EstablishmentComplexField" }
```

#### Custom search (e.g. members) — dropdown and confirmation labels

Use this when the API returns different property names (not `name` / UKPRN). The **id** must already exist in FormEngine. Auth (API key vs client credentials) is **not** configured in the template.

Example API object:

```json
{
  "id": "123",
  "displayName": "Jane Smith MP",
  "firstName": "Jane",
  "lastName": "Smith",
  "constituencyName": "Example West",
  "email": "jane.smith@example.gov.uk"
}
```

Template field:

```json
{
  "fieldId": "memberSearch",
  "type": "complexField",
  "label": { "value": "Member of Parliament", "isVisible": true },
  "placeholder": "Start typing a name...",
  "tooltip": "Enter at least 3 characters to search",
  "complexField": {
    "id": "MemberComplexField",
    "dropdownDisplay": "displayName + \" - \" + constituencyName",
    "confirmationDisplay": "firstName + \" \" + lastName + \"\\n\\n**Constituency:** \" + constituencyName",
    "summaryDisplay": "displayName + \"\\n\" + constituencyName"
  },
  "validations": [
    { "type": "required", "rule": true, "message": "Search for and select a member" }
  ]
}
```

What the applicant sees:

| Surface | With the expressions above |
|---------|-----------------------------|
| Dropdown row | `Jane Smith MP - Example West` |
| After they choose | Same text in the search box |
| “Is this the right …?” | Full inset replaced by `confirmationDisplay` (Markdown: name, then bold Constituency line) |
| Check your answers / task summary | `summaryDisplay` (name and constituency on separate lines) |

The **saved answer** is still the full object (`email`, `constituencyName`, and so on). Use those names in collection captions, event mappings, and email `ComplexFieldProperty` paths.

If you omit `dropdownDisplay` / `confirmationDisplay` / `summaryDisplay` here, FormEngine’s `DropdownDisplay` / `ConfirmationDisplay` / `SummaryDisplay` apply. If those are also empty, the built-in name/UKPRN layout applies (often a poor fit for a members API).

`confirmationDisplay` only affects the “Is this the right …?” page. Use `summaryDisplay` for check-your-answers and collection summaries — they are independent.

#### How the search box behaves

You don't configure any of this in the template; it is the same for every search question.

- No search runs until the user has typed the FormEngine `MinLength` (usually 3 characters).
- The search waits for a short pause in typing (FormEngine `SearchDelayMs`, default 400 ms), so typing quickly sends one request for the whole text rather than one per character.
- If the user keeps typing, any search already running is cancelled. Only the latest search can fill the dropdown, so a slow response for an earlier, shorter query never replaces the current results.
- A spinner shows inside the search box while results load (announced as “Searching” to screen readers).

To change the pause for a particular search, ask a tenant Admin to set `SearchDelayMs` on its FormEngine entry ([Tenant Admin User Manual — How the search box behaves](Tenant-Admin-User-Manual.md#how-the-search-box-behaves)).

#### Display expression syntax

Two equivalent styles. Property names must match the JSON from the search API (case-insensitive).

**Concatenation** (quoted literals joined with `+`):

```text
displayName + " - " + constituencyName
firstName + " " + lastName
name + "\n\n**UKPRN:** " + ukprn
```

**Placeholders** (only when the expression has **no** `+`):

```text
{firstName} {lastName}
{displayName} — {constituencyName}
```

Rules:

- Empty properties are skipped. You do not get a trailing ` - ` if `constituencyName` is missing.
- Separator-only literals (` - `, `|`, `/`, `,`, `:`) are also dropped when there is nothing after them.
- Nested objects and arrays (for example `roles`) cannot be used in the expression; only strings, numbers, and booleans copied from the result.
- FlexForms still sets a fallback `name` from the first of: `name`, `title`, `label`, `value`, `displayName`, `groupName`, `text`. Use `dropdownDisplay` when you need more than that one field.
- All three displays support **Markdown** (bold, links, lists, line breaks) via the same `MarkdownSafe` renderer used for tooltips. Use `\n` in quoted literals for line breaks (for example `"\n\n**UKPRN:** "`). Prefer a space after a bold label that ends with a colon (`**Constituency:** Wycombe`); FlexForms also accepts the tight form (`**Constituency:**Wycombe`).

#### File upload

```json
{
  "fieldId": "incomingTrustUploadBoardResolution",
  "type": "complexField",
  "label": { "value": "Board resolution", "isVisible": false },
  "tooltip": "This is the minutes from the meeting where...",
  "complexField": { "id": "UploadDocumentsComplexField" },
  "validations": [
    { "type": "required", "rule": true, "message": "Select a file" }
  ]
}
```

`dropdownDisplay` / `confirmationDisplay` / `summaryDisplay` do not apply to uploads.

To limit how many files can be uploaded, ask your Admin to set `MaxSelections` on the upload field in Tenant Settings → `FormEngine`. You can't set it in the template JSON, and `maxLength` / `maxWords` rules are ignored on uploads.

#### Designer checklist for a new search question

1. Confirm the FormEngine `Id` exists (Admin → Tenant Settings → `FormEngine`, Target **Web**).
2. Confirm auth is already configured there (API key **or** client credentials) — not in this JSON.
3. Set `"type": "complexField"` and `"complexField": { "id": "…" }`.
4. If the API is not trusts/academies-shaped, add `dropdownDisplay` and `confirmationDisplay` (or ask Admin to set them on the FormEngine entry).
5. Add `required` (and usually a min-length regex matching the config `MinLength`).
6. Save a new template version, **preview**, type past the minimum length, pick a result, and check check your answers.

---

### 8.11 `dynamic-text-display` — text with dynamic content

Shows text to the applicant. It has no input box, never stores an answer, never counts as required, and is left out of summaries and reporting. Use it for things like a signatory section that names the signed-in user.

```json
{
  "fieldId": "signatory",
  "type": "dynamic-text-display",
  "content": "Signed by: {user.fullName}\n\nEmail: {user.email}",
  "label": { "value": "Signatory", "isVisible": false },
  "order": 2
}
```

`content` is Markdown, so a blank line starts a new paragraph. `label.value` is a name for finding the block in Template Studio; applicants don't see it unless the block is shown on the preview page (below). In Template Studio choose the question type **Text block with dynamic content**.

**Showing it on the preview page.** Add `"showInPreview": true` (in Template Studio, tick **Show on the preview page**). By default the preview row uses the block's **name** (`label.value`) on the left and the same `content` on the right. To show something different on the preview — for example **Signed by: Owen Lakin** on the left and only the email on the right — set optional `previewLabel` and `previewContent`:

```json
{
  "fieldId": "signatory",
  "type": "dynamic-text-display",
  "content": "Signed by: {user.fullName}\n\nEmail: {user.email}",
  "showInPreview": true,
  "previewLabel": "Signed by: {user.fullName}",
  "previewContent": "Email: {user.email}",
  "label": { "value": "Proposed Signatory", "isVisible": false }
}
```

On the **form page**, applicants still see `content`. On the **preview page**, the left column comes from `previewLabel` and the right from `previewContent`. `label.value` stays a Studio-only name when you use `previewLabel`. The default for `showInPreview` is `false`. For a signed declaration, `{user.fullName}` and `{user.email}` on the preview show who signed (or "Not recorded" if that was not saved), not whoever is viewing the preview. The preview does not add separate "Signed by" and "Email" rows when the declaration already includes a text block.

Placeholders go in curly brackets and are replaced each time the page is shown:

| Placeholder | Shows |
|-------------|--------|
| `{user.fullName}` | The signed-in user's full name (given name and surname) |
| `{user.email}` | The signed-in user's email address |

- **Fallbacks.** If a value isn't available, `{user.fullName ?? your name}` shows the text after `??`. With no fallback the placeholder is left out.
- **Typos are rejected.** Saving a template fails if `content` is blank or uses an unknown `user.` placeholder such as `{user.fullname}`. Other text in curly brackets is shown as written.
- **Values can't format the text.** A name containing `*` or `_` is shown as typed, not as Markdown.
- **More placeholders later.** New placeholders (for example application details) are added in code and appear in the Template Studio list automatically.
- **Replaces `signed-by`.** The earlier `signed-by` type was only ever used locally and is no longer supported. A local template that uses it must be edited by hand: change `type` to `dynamic-text-display` and add the `content` shown above.

When the declaration is signed, the application summary also records who signed it.

---

## 9. Validation rules

```json
{
  "type": "required",
  "rule": true,
  "message": "Enter the full name",
  "condition": null
}
```

| `type` | `rule` | Meaning |
|--------|--------|---------|
| `required` | often `true` or `""` | Must answer |
| `regex` | pattern string | Must match |
| `maxLength` | number | Max characters |
| `maxWords` | number | Max words |

`condition` can attach a rule only when another condition is true (advanced; Transfer mostly uses top-level `conditionalLogic` instead).

**UK phone pattern (from Transfer):**

```text
^(?:0|\+?44)\s?(\d\s?){9,10}$
```

(In JSON this is escaped as needed.)

---

## 10. Collection flows (`multiCollectionFlow`)

Use when users add **many similar items**.

### Summary shell

```json
"summary": {
  "mode": "multiCollectionFlow",
  "title": null,
  "description": null,
  "flows": [ ],
  "derivedFlows": null
}
```

One task can have **several flows** (Transfer “Members”: members after transfer + members leaving).

### One flow

```json
{
  "flowId": "detailsOfAcademies",
  "title": "",
  "description": "",
  "fieldId": "detailsOfAcademies",
  "addButtonLabel": "Add an academy",
  "minItems": 1,
  "maxItems": 50,
  "itemKind": "Academy",
  "itemKindPlural": "Academies",
  "itemTitleBinding": "academiesSearch.name",
  "summaryColumns": [
    { "label": "Academy name", "field": "academiesSearch" },
    { "label": "Proposed transfer date", "field": "proposedTransferDate" }
  ],
  "addItemMessage": "{academiesSearch.name} has been added",
  "updateItemMessage": "{academiesSearch.name} has been updated",
  "deleteItemMessage": "{academiesSearch.name} has been removed",
  "tableType": "card",
  "pages": [ ]
}
```

| Property | Meaning |
|----------|---------|
| `flowId` | Unique flow id. |
| `fieldId` | Where the **array of items** is stored in answers. |
| `addButtonLabel` | Button on the summary. |
| `minItems` / `maxItems` | Limits (e.g. trusts joining: max 1; members: min 3). |
| `itemKind` / `itemKindPlural` | Wording (“Trust”, “Academies”). |
| `itemTitleBinding` | Path for card title (`name`, `academiesSearch.name`, …). |
| `summaryColumns` | Rows shown on each card / list. `field` = fieldId inside the item. |
| `tableType` | `"card"` (Transfer) or `"list"`. |
| `pages` | Pages users walk when adding/editing **one** item. |
| Messages | Support `{fieldId}`, `{flowTitle}`, nested paths. |

**Incoming trust with max 1** still uses a collection so the UX is “add trust” + check-answers card, not a plain linear task.

---

## 11. Derived flows (`derivedCollectionFlow`)

Creates one item **per entry already captured** in another collection.

Transfer declarations:

- Source: `detailsOfIncomingTrust` → one declaration for the joining trust
- Source: `detailsOfOutgoingTrusts` → one declaration per leaving trust

```json
"summary": {
  "mode": "derivedCollectionFlow",
  "title": "Declaration from all chairs of trustees",
  "description": "The chair of trustees from each trust involved...",
  "flows": null,
  "derivedFlows": [
    {
      "flowId": "trust-declarations-joining",
      "title": "Declaration for the trust that academies are joining",
      "sourceFieldId": "detailsOfIncomingTrust",
      "sourceType": "collection",
      "fieldId": "trustDeclarations",
      "itemTitleBinding": "name",
      "sectionOrder": 1,
      "signedMessage": "Declaration for {displayName} has been signed",
      "statusField": "status",
      "pages": [
        {
          "pageId": "declaration-form-joining",
          "slug": "declaration-form",
          "title": "Declaration form",
          "description": "I hereby certify...\n\n## Name of trust\n\n{displayName}",
          "saveButtonLabel": "Sign the declaration",
          "fields": [ ]
        }
      ]
    }
  ]
}
```

| Property | Meaning |
|----------|---------|
| `sourceFieldId` | Collection `fieldId` to expand. |
| `sourceType` | How to read source: `"collection"`, `"autocomplete"`, `"checkboxes"`, `"select"`. |
| `fieldId` | Storage for derived answers / status. |
| `itemTitleBinding` | Display name property. |
| `signedMessage` | Banner after signing; `{displayName}` / `{name}`. |
| `pages` | Form each derived item must complete. |

Page `description` can include Markdown and `{displayName}` for the current trust/academy name.

---

## 12. Binding and captions

### Syntax

| Pattern | Meaning |
|---------|---------|
| `{fieldId}` | Insert answer |
| `{fieldId.property}` | Nested property (e.g. trust `.name`) |
| `{path ?? Fallback text}` | Use fallback if empty |

### Examples from Transfer

**Task caption showing trust name:**

```json
"caption": "{detailsOfIncomingTrust.incomingTrustsSearch-field-flow.name ?? Reason and benefits}"
```

**Collection success message:**

```json
"addItemMessage": "{memberName} has been added to {flowTitle}"
```

**Item title on cards:**

```json
"itemTitleBinding": "incomingTrustsSearch-field-flow.name"
```

Use captions sparingly — they personalise later tasks once the joining trust exists.

---

## 13. Conditional logic

Rules live at the **template root**, not on each field.

### Anatomy

```json
{
  "id": "hide-pupil-forecast-for-no-risk",
  "name": "Hide pupil forecast page when no pupil number risk",
  "priority": 60,
  "enabled": true,
  "conditionGroup": {
    "logicalOperator": "AND",
    "conditions": [
      {
        "triggerField": "risksPupilNumbers",
        "operator": "equals",
        "value": "no",
        "dataType": "string"
      }
    ]
  },
  "affectedElements": [
    {
      "elementId": "risks-upload-pupil-numbers",
      "elementType": "page",
      "action": "skip"
    },
    {
      "elementId": "risksUploadPupilNumbers",
      "elementType": "field",
      "action": "hide"
    }
  ],
  "executeOn": ["change", "load"],
  "debounce": 300
}
```

### How to think about it

1. **Trigger** — which field’s answer changes the form (`triggerField`).
2. **Condition** — e.g. equals `"no"`.
3. **Effects** — usually **both**:
   - `page` + `skip` / `show` (navigation)
   - `field` + `hide` / `show` (answers / validation)

Transfer always pairs page skip with field hide (and show with show).

### Useful operators

`equals`, `notEquals`, `in`, `notIn`, `contains`, `isEmpty`, `isNotEmpty`, `greaterThan`, `lessThan`, …

### Actions you will use most

| Action | On | Effect |
|--------|-----|--------|
| `show` / `hide` | field, page | Visibility |
| `skip` | page | Skip in navigation when condition true |
| `require` / `makeOptional` | field | Requirement |
| `enable` / `disable` | field | Interaction |

### Priority

Lower `priority` runs first. Transfer often uses **60 = hide/skip** and **61 = show** for the opposite rule.

### AND / OR groups

Example: hide a page if **either** “no SAP academies” **or** “no LA agreements”:

```json
"conditionGroup": {
  "logicalOperator": "OR",
  "conditions": [
    {
      "triggerField": "financeAndOperationsLocalAuthorityAgreements",
      "operator": "equals",
      "value": "no",
      "dataType": "string"
    },
    {
      "triggerField": "financeAndOperationsHaveSAPAcademies",
      "operator": "equals",
      "value": "no",
      "dataType": "string"
    }
  ]
}
```

### Classic follow-up pattern

1. Radios: “Does X apply?” → `yes` / `no`
2. Next page: details / upload
3. Rules: if `no` → skip + hide follow-up; if `yes` → show both

Used throughout Transfer (growth plan, diocesan consent, pupil forecast, etc.).

**Gotcha:** Option `value` strings must match conditional logic `value` strings **exactly**, or rules will not fire. Prefer aligning option values with rule values (e.g. always `"yes"` / `"no"`).

---

## 14. Minimal starter template

```json
{
  "templateId": "my-first-form",
  "templateName": "My first form",
  "description": "A simple starter application",
  "defaultFieldRequirementPolicy": "optional",
  "hideFieldLabelWhenOnlyOneField": true,
  "contributorPattern": false,
  "taskGroups": [
    {
      "groupId": "about-you-group",
      "groupName": "About you",
      "groupOrder": 1,
      "groupStatus": "NotStarted",
      "tasks": [
        {
          "taskId": "your-details",
          "taskName": "Your details",
          "taskOrder": 1,
          "taskStatus": "NotStarted",
          "pages": [
            {
              "pageId": "full-name-page",
              "slug": "full-name",
              "title": "What is your full name?",
              "description": "",
              "pageOrder": 1,
              "fields": [
                {
                  "fieldId": "fullName",
                  "type": "text",
                  "label": { "value": "Full name", "isVisible": false },
                  "order": 1,
                  "validations": [
                    { "type": "required", "rule": true, "message": "Enter your full name" }
                  ]
                }
              ],
              "returnToSummaryPage": true
            }
          ]
        }
      ]
    }
  ],
  "conditionalLogic": []
}
```

Grow by adding pages, then radios + follow-up logic, then a small collection flow.

---

## 15. Naming conventions (recommended)

| Thing | Convention | Example |
|-------|------------|---------|
| Ids | kebab-case or camelCase, unique | `risks-pupil-numbers`, `risksPupilNumbers` |
| `pageId` | often ends with `-page` | `proposedTransferDate-page` |
| `slug` | kebab-case URL | `proposed-transfer-date` |
| `fieldId` | camelCase, descriptive | `proposedTransferDate` |
| Collection `fieldId` | plural / flow name | `detailsOfAcademies` |
| Complex field config ids | PascalCase, shared | `TrustComplexField` |

Keep **pageId** and **fieldId** distinct: conditional logic targets both.

### 15.1 Changing fields once a template is in use

Reports line answers up across template versions by each field's **reporting key**. You own that mapping: when you
change a field, the template says how the old answers relate to the new ones, and reporting reads it as written. The
data team doesn't have to work it out.

A field's reporting key is its `semanticKey` if it has one, otherwise its `fieldId`. A field inside a collection is
reported as `collectionKey/fieldKey`, where the collection's key is the `semanticKey` on its flow (or the flow's
`fieldId`). Most fields never need a `semanticKey`; you add one when you rename a field.

Once any application uses the template, Template Manager refuses a new version that would break reporting, and
lists each problem with the fix:

| Change | Allowed? |
|---|---|
| Change a label, hint, validation message, page or order | Yes |
| Add a field | Yes |
| Switch between types that store the same answer (`text` ↔ `text-area` ↔ `email` ↔ `character-count`, `radios` ↔ `select`, `date` ↔ `datetime`) | Yes |
| Remove a `fieldId` (including a collection's `fieldId`) | Only if you retire it (below) |
| Rename a `fieldId` | Only if you retire the old ID, name the new one in `replacedBy`, and give the new field the old reporting key as its `semanticKey` |
| Split or merge fields (for example `name` into `firstName` and `lastName`) | Retire the old field with `replacedBy` naming the new ones. The new fields get new reporting keys |
| Change what a field stores (text to number, one choice to many, a lookup of trusts to a lookup of academies, a field to a collection) | No: give the new field a new `fieldId` and retire the old one |
| Change a field's `semanticKey` | No: a field keeps its reporting key |
| Reuse a `fieldId` or reporting key that an earlier version used and later dropped | No: pick a new one |
| Give two fields the same reporting key | No |

`semanticKey` can't contain `/`.

#### Retiring and replacing fields

List removed fields in `retiredFields` at the top level of the template. Name the fields that replace each one in
`replacedBy`. For a field inside a collection, add its collection's `fieldId` as `parentFieldId`. Retiring a
collection retires every field in it.

```json
"retiredFields": [
  { "fieldId": "name", "replacedBy": ["firstName", "lastName"] },
  { "fieldId": "attendeeRole", "parentFieldId": "attendees" }
]
```

#### Renaming a field

Version 1 has `{ "fieldId": "trustName", ... }`. To rename it to `incomingTrustName` in version 2 and keep the
reports as one column:

```json
"retiredFields": [
  { "fieldId": "trustName", "replacedBy": ["incomingTrustName"] }
],
...
{ "fieldId": "incomingTrustName", "semanticKey": "trustName", "type": "text", ... }
```

The new field must store the same kind of answer as the old one. Keep the `semanticKey` on the field in every later
version. Renaming a collection works the same way, with the `semanticKey` on the flow; its fields keep their
reporting keys automatically as long as their own `fieldId`s don't change.

You can leave `retiredFields` entries in later versions. Until a template has its first application, you can
change fields freely.

---

## 16. Design checklist

1. Sketch the **task list** (groups → tasks) before JSON.
2. Decide per task: **linear pages** vs **collection** vs **derived**.
3. One clear **question per page** where possible.
4. Give every field a stable **`fieldId`**. Once applications exist, renaming a field needs `retiredFields` and a `semanticKey`, and IDs can't be reused (see 15.1).
5. Add **required** messages that sound like GOV.UK (“Enter…”, “Select…”).
6. For Yes/No follow-ups, add **paired** show/hide rules.
7. For collections, set **min/max**, **columns**, and **itemTitleBinding**.
8. Validate JSON (commas, quotes).
9. Upload via **Template Manager** as a new version; test Live vs Not live.
10. Remember: **complexField** ids must exist in tenant FormEngine settings. For a new API, confirm Admin has registered the id (endpoint + API key or client credentials). Add `dropdownDisplay` / `confirmationDisplay` if the results are not trust/academy-shaped.

---

## 17. How Transfer maps to features

| Feature | Where in Transfer |
|---------|-------------------|
| Linear pages | Reason and benefits, Risks, Finance… |
| Radios + character-count | Almost every section |
| Dates | Proposed transfer date, declaration signed date |
| Complex search | Trust / academy finders |
| Uploads | Board resolutions, growth plans, forecasts |
| Collection max 1 | Incoming trust details |
| Collection many | Academies, outgoing trusts, members, trustees |
| Multiple flows in one task | Members after / leaving; Trustees after / leaving |
| Derived declarations | Chairs of trustees |
| Captions with bindings | Tasks under joining trust |
| Conditional skip/show | Growth plan, diocesan consent, deficits, “worked together”, etc. |
| Custom save label | “Sign the declaration” |
| Markdown tooltips / descriptions | Guidance links and multi-line hints |

---

## 18. What this JSON does *not* include

- Database template GUID / tenant ownership
- FormEngine search API URLs, API keys, and OAuth client credentials (tenant settings — see [Admin 14.7](Tenant-Admin-User-Manual.md#147-autocomplete-search-formengine-complex-fields)). The template may only name the id and optional display expressions.
- Email templates, auth, hostnames
- HTML/CSS — the engine renders GOV.UK components

---