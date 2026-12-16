# FlexForms tenant admin user manual

A practical guide to the Admin area. Written for **tenant administrators** who run a FlexForms service for their organisation (for example Local SEND Reform Plans, Transfers, or Visits).

You do not need to be a developer to use this manual. Where a change is made in JSON (templates, some tenant settings), the steps still start from the screens you see. If you have never seen JSON, read [JSON in plain English](Form-Template-Designer-Manual.md#11-json-in-plain-english) first (about five minutes).

**Related guide:** [Form Template Designer Manual](Form-Template-Designer-Manual.md) — how to design the JSON schema for a form.

---

## Contents

1. [Who this is for](#1-who-this-is-for)
2. [How FlexForms is organised](#2-how-flexforms-is-organised)
3. [Open Admin](#3-open-admin)
4. [Suggested first-week workflow](#4-suggested-first-week-workflow)
5. [Templates: create, version, preview, go live](#5-templates-create-version-preview-go-live)
6. [Custom status labels](#6-custom-status-labels)
7. [Dashboard columns (via the template)](#7-dashboard-columns-via-the-template)
8. [Users and form access](#8-users-and-form-access)
9. [Roles](#9-roles)
10. [Permissions — how they work](#10-permissions--how-they-work)
11. [Organisation settings](#11-organisation-settings)
    - [11.4 Application submitted page](#114-application-submitted-page)
    - [11.5 Check your answers](#115-check-your-answers)
    - [11.6 Contributors](#116-contributors)
    - [11.7 Task list buttons](#117-task-list-buttons)
12. [Event mappings](#12-event-mappings)
    - [12.1 What this page is for](#121-what-this-page-is-for)
    - [12.2 Events in plain English](#122-events-in-plain-english)
    - [12.3 Azure Service Bus for people who have never used it](#123-azure-service-bus-for-people-who-have-never-used-it)
    - [12.4 The three layers you must configure](#124-the-three-layers-you-must-configure)
    - [12.5 Typed events vs schema events](#125-typed-events-vs-schema-events)
    - [12.6 Recommended order of work](#126-recommended-order-of-work)
    - [12.7 Schema events — what to type on the page](#127-schema-events--what-to-type-on-the-page)
    - [12.8 Create the Service Bus topic and subscription](#128-create-the-service-bus-topic-and-subscription)
    - [12.9 Field mappings — how answers become a message](#129-field-mappings--how-answers-become-a-message)
    - [12.10 Mapping JSON reference](#1210-mapping-json-reference)
    - [12.11 Worked examples](#1211-worked-examples)
    - [12.12 Triggers — when the API actually publishes](#1212-triggers--when-the-api-actually-publishes)
    - [12.13 What the published message looks like](#1213-what-the-published-message-looks-like)
    - [12.14 How a downstream system should consume it](#1214-how-a-downstream-system-should-consume-it)
    - [12.15 Virus scanning (always on)](#1215-virus-scanning-always-on)
    - [12.16 Who can change this](#1216-who-can-change-this)
    - [12.17 Event mappings checklist](#1217-event-mappings-checklist)
    - [12.18 Troubleshooting event mappings](#1218-troubleshooting-event-mappings)
    - [12.19 Delivery guarantees (transactional outbox)](#1219-delivery-guarantees-transactional-outbox)
13. [Email placeholder mappings](#13-email-placeholder-mappings)
    - [13.1 What this is for](#131-what-this-is-for)
    - [13.2 How confirmation emails work](#132-how-confirmation-emails-work)
    - [13.3 Baseline placeholders (always sent)](#133-baseline-placeholders-always-sent)
    - [13.4 Recommended order of work](#134-recommended-order-of-work)
    - [13.5 Step by step — add a custom placeholder](#135-step-by-step--add-a-custom-placeholder)
    - [13.6 Mapping JSON shape](#136-mapping-json-shape)
    - [13.7 How to link a placeholder to a form field](#137-how-to-link-a-placeholder-to-a-form-field)
    - [13.8 Metadata keys you can use](#138-metadata-keys-you-can-use)
    - [13.9 Worked examples](#139-worked-examples)
    - [13.10 Who can change this](#1310-who-can-change-this)
    - [13.11 Email placeholders checklist](#1311-email-placeholders-checklist)
    - [13.12 Troubleshooting email placeholders](#1312-troubleshooting-email-placeholders)
14. [Tenant settings](#14-tenant-settings)
    - [14.1 Tenant health](#141-tenant-health)
    - [14.2 What a tenant Admin should usually change here](#142-what-a-tenant-admin-should-usually-change-here)
    - [14.3 What to leave for SuperAdmin / platform](#143-what-to-leave-for-superadmin--platform)
    - [14.4 How secrets are shown and saved](#144-how-secrets-are-shown-and-saved)
    - [14.5 How to add or update a setting](#145-how-to-add-or-update-a-setting)
    - [14.6 Audit log](#146-audit-log)
    - [14.7 File validation (tenant function)](#147-file-validation-tenant-function)
    - [14.8 Autocomplete search (FormEngine complex fields)](#148-autocomplete-search-formengine-complex-fields)
    - [14.9 Reporting export (what is sent to reporting)](#149-reporting-export-what-is-sent-to-reporting)
15. [Applications (admin list)](#15-applications-admin-list)
16. [What end users see](#16-what-end-users-see)
17. [System tools and caches](#17-system-tools-and-caches)
18. [Things only a SuperAdmin can do](#18-things-only-a-superadmin-can-do)
19. [Troubleshooting](#19-troubleshooting)
20. [Glossary](#20-glossary)

---

## 1. Who this is for

This manual is for people with the **Admin** role in a tenant (sometimes called tenant admin).

You can:

- Create and version forms (templates)
- Decide which forms are live for end users
- Give people access to forms
- Create custom roles (for example Caseworker or Template Manager)
- Change wording, banners, and dashboard listing options
- Configure how submissions are published (event mappings)
- Inspect tenant configuration and health

You should **not** normally change secrets, login providers, or database connection strings. Those belong to the platform team (**SuperAdmin**). They are listed in [Tenant settings](#14-tenant-settings) so you can recognise them and leave them alone.

### Other Admin-area roles

| Who | What they can do in Admin |
|-----|---------------------------|
| **Admin** (this manual) | Almost everything for *this* tenant, except creating other tenants and listing all platform tenants |
| **SuperAdmin** | Everything a tenant Admin can do, plus New tenant, Platform tenants, and assigning the Admin role |
| **Template Manager** (custom role) | Template tools on the Admin hub (create, version, go live, custom status labels). Not users, roles, or tenant settings |
| **User Manager** (custom role) | User Manager only. Not Role Manager, Contributor management, or templates |

If you only see some of the cards described below, your account may be a custom role rather than full Admin.

---

## 2. How FlexForms is organised

A few words you will see everywhere:

| Term | Meaning |
|------|---------|
| **Tenant** | Your organisation’s isolated copy of the service (hostname, users, forms, settings). Changes you make apply to this tenant only. |
| **Template** (also **form**) | The blueprint of a form: questions, task list, validation, dashboard columns. |
| **Version** | A saved snapshot of that blueprint. Users keep filling the version they started; new applications use the latest schema. |
| **Live / Not live** | Live forms appear for end users who have access. Not-live forms are drafts you can preview. |
| **Application** | One person’s (or team’s) filled-in form. Organisation settings can rename this word (for example “reform plan”). |
| **Role** | A named set of permissions (User, Admin, Caseworker, …). |
| **Form access** | Which templates a person can open and start. |

**Live is not the same as “saved”.** Saving a new template version does not publish it to end users. You still **Make live** on the Admin hub.

---

## 3. Open Admin

1. Sign in on your tenant hostname.
2. In the service navigation, select **Admin**.
3. You land on the **Admin** hub (`/admin`).

![Admin hub with the cards listed below](images/01-admin-hub.png)

### Cards on the Admin hub

What you see depends on your role. A full tenant Admin typically sees:

| Card | What it is for |
|------|----------------|
| **Tenant templates** | List of forms, Live / Not live, Open / Preview, Make live / Make not live |
| **Template Management** | Create a new template, Template Manager, Choose / preview templates, Custom Status Labels |
| **Users & Roles** | User Manager (and Role Manager / Contributor management for Admin). Where the tenant uses Test Authentication, also **Authenticator app**, to set up your own authenticator app for signing in (see 8.8) |
| **Applications** | Browse every application for a chosen template |
| **Tenant Admin** | Organisation settings, Event mappings, Tenant Settings (including email placeholder mappings) |
| **System** | Clear All Sessions & Caches, plus optional diagnostics |

Tenant Admins (not SuperAdmins) also see a read-only summary: **This tenant’s configuration** (auth scheme, providers, hostnames).

---

## 4. Suggested first-week workflow

Use this if you are standing up a new form.

1. **Create a new template** (starts as not live, with a starter schema).
2. Open **Template Manager**, edit the JSON (or paste a designed schema), save a new version.
3. Optionally add **dashboard columns** and **contributor** settings in that JSON.
4. Set **custom status labels** if you want “In progress” to read as something else.
5. **Grant to all users** *or* add people individually in User Manager.
6. **Preview** the form from the Admin hub (Not live).
7. When ready, **Make live**.
8. Set **Organisation settings** (wording, banner, filters).
9. Create **Caseworker** / **Template Manager** roles if colleagues need limited Admin access.
10. If another system must receive submit or file-upload data, follow [Event mappings](#12-event-mappings) (schema, mapping, trigger, then Azure Service Bus topic and subscription).
11. If confirmation emails need form answers (for example academy name), follow [Email placeholder mappings](#13-email-placeholder-mappings) after the GOV.UK Notify template is ready.

---

## 5. Templates: create, version, preview, go live

### 5.1 Create a template

**Admin → Template Management → Create a new template**  
Page: `/admin/create-template`  
Title: **Create a template**

![Name field and Create template button](images/02-create-template.png)

The page explains:

> The new template will belong to this tenant and will not be live until an administrator publishes it.

1. Enter a **Template name** (required, up to 100 characters). Hint example: “School transfer application”.
2. Select **Create template**.

What happens behind the button:

- The template is created for this tenant.
- Version **1.0.0** is added with a small starter form (one task group, one task, one page, one text field).
- You are taken to Template Manager with a success banner **Template created**, and the add-version form open with a suggested next version **1.0.1**.

The starter form is a scaffold. Replace it with your real schema before going live. Contributors are **off** on the starter (`contributorPattern` is false) until you enable them in JSON.

### 5.2 Make a form live or not live

This is only on the **Admin hub**, card **Tenant templates**. Template Manager does not publish.

![Table with Live / Not live tags and Make live / Make not live](images/03-tenant-templates-live.png)

For each template you see:

- Name and latest version number
- Status tag: **Live** (green) or **Not live** (grey)
- **Open** (if live) or **Preview** (if not live)
- **Make live** or **Make not live**

Template managers see every template here, but the buttons are greyed out with **You do not have access to this template** on templates they have not been given access to in User Manager.

**Open / Preview** selects that template in your session and takes you into the service as that form.

End users only see **live** forms they have been granted. Admins and Template Managers can still open not-live forms to preview them (an orange preview banner appears).

### 5.3 Template Manager

**Admin → Template Management → Template Manager**  
Page: `/admin/template-manager`

![Template picker, version picker, schema, Add New Template Version and Grant to all users](images/04-template-manager.png)

#### Choose a template

- **Choose a template to manage** — options show `(Live)` or `(Not live)`.
- Select **Open template**.

If the tenant has no templates, you see “There are no templates for this tenant” and a button to create one.

#### Choose a version

- Summary: Template ID, Template Name, Latest Version.
- **Choose a version to view or edit** — the latest is marked `(latest)`.
- Select **Open version**.
- A read-only **Schema for version …** textarea shows the JSON for that version.

Adding a new version **starts from the version you currently have open**, not necessarily the latest. The suggested version number still increments from the **latest**.

#### Template Studio

Select **Open in Template Studio** (or **Template Studio** on the Admin hub). Page: `/admin/template-studio`. It opens a copy of the version you have open, or the starter template if there are no versions yet.

For a full step-by-step guide with screenshots, see the [Template Studio User Manual](Template-Studio-User-Manual.md). In short:

- **Design** — the left side shows the template's structure: sections, tasks, repeatable lists and pages that open and close, with the questions on each page. Select **Edit** (or a question) to change it on the right, where you can also move, duplicate or delete it. **Move to another page** (or task, section or list) moves a question, page, task or list anywhere it can go. With a mouse you can also drag items in the structure: drop one on another of the same kind to put it before or after, or drop a question on a page (a page on a task, a task on a section) to add it at the end.
- **Undo** and **Redo** step back and forward through your changes, including moves, deletes and JSON edits. Typing in one box counts as one change. Outside text boxes you can also press Ctrl+Z and Ctrl+Y (Cmd on a Mac). Undoing back to where you started clears **Unsaved changes**. The breadcrumbs above the heading take you back up the structure. Each item lists what's inside it, with a **Change** link for each, and has an **Add …** form for adding more. Ids are made from names as you type, until you change an id yourself.
- **Questions** — choose the question type, wording, hint, whether it must be answered and the error message, options for radios, checkboxes and dropdowns, a length limit, and format checks such as a UK telephone number. Search and upload questions list the complex fields set up for the tenant. Changing the text of an existing option keeps its saved value, because saved answers and rules use it.
- **Rules** — **Add a rule** to show pages and questions only when an answer is, isn't, or is one of the values you choose, or has or hasn't been given. Template Studio saves each rule as the pair the form needs: one rule that skips and hides them, and one that shows them. You can also start a rule from a page or question (**Add a rule that shows this page**). Rules made this way can be changed later; rules written in JSON can be turned on and off or deleted, and changed in the JSON tab. Pages and questions that a rule shows are marked **Shown by a rule** in the structure. Pages set to "Go to the next page a rule shows" only follow rules that use "is".
- **Template settings** — also set the dashboard columns under **Dashboard**, which apply template-wide from the latest version (up to 3 answers alongside built-in columns, plus optional lead applicant name or email), the **Details on the task list** (up to 10 rows, from application details or answers), the **membership role invited contributors get** (what they can do on the application is chosen by the lead applicant at invite time), wording grouped by area (dashboard, application page, preview, submitted page, contributor sidebar and invitation page), and **Email templates** (Notify IDs for this form; blank keeps the tenant setting). These are split into four groups: **Dashboard**, **Wording**, **Form structure** and **Emails**. **Use the default columns** or **Use the default details** goes back to the platform defaults. Blank wording keeps the organisation setting.
- **Tasks and lists** — a task can be questions on pages, a repeatable list, or pages repeated for each item in another list (for example a declaration for each trust). You can change the type while the task has no pages. Repeatable lists also have the columns shown for each added item and the added, changed and removed messages.
- **Checks only when another answer matches** — a length limit or format check can apply only when another answer is, or isn't, a value. Whether a question must be answered can't depend on another answer; use a rule to show the question instead.
- **Once applications use the template** — Template Studio checks how many applications use the template. If there are any, or it can't check:
  - deleting a question, list or anything containing them **retires** the questions applications have answered (adds them to `retiredFields`), and you can say which question replaces it;
  - changing an answer id retires the old id, names the new one as its replacement, and keeps the old reporting key (`semanticKey`), so reports keep one column;
  - changing what a question stores (for example text to radios) shows a warning with **Give it a new answer id**;
  - **Check for problems** and **Save new version** list anything the API would reject for reporting, before you save. These checks compare with the version you opened; saving still checks every earlier version.
- **JSON (advanced)** — the JSON Template Studio generates. You can edit it directly; your edits are applied when you leave the tab, and you can't leave while the JSON is invalid. Anything Template Studio doesn't show, such as `semanticKey` and `retiredFields`, is kept as it is.
- **Check for problems** runs the same checks as saving, without saving. Each problem links to the item it is about.
- **Preview task** opens the task you are working on in a new tab, using your unsaved changes. Nothing is saved, rules aren't run, and search and upload questions are shown as placeholders.
- **Save new version** works like the JSON route below: version number, reporting confirmation, then save. If the save is rejected, Template Studio keeps your changes and lists the problems.

Template Studio warns you before you leave the page with unsaved changes. Unsaved changes are not kept if your session ends, so save versions as you go.

#### Add a new version

1. Select **Add New Template Version (JSON)**.
2. **New Version Number** — three numbers separated by full stops, for example `1.2.1`.
3. **JSON Schema** — prefilled from the version you opened. Edit it, or paste a schema produced with the [designer manual](Form-Template-Designer-Manual.md). If the curly braces and quotes are unfamiliar, start with [JSON in plain English](Form-Template-Designer-Manual.md#11-json-in-plain-english).
4. Read the reporting warning (shown in red). Tick:

   > I agree and confirm I have discussed any changes with the relevant data team

5. Select **Save New Version**.

If the JSON is invalid, the save is rejected and you should see **There is a problem** plus the specific messages (missing `taskGroups`, JSON parse error, and so on). Fix the schema and save again.

![Error summary and messages under JSON Schema](images/05-template-validation-errors.png)

After a successful save: **Template version created successfully**. Every server picks up the new version straight away; **Clear all caches** is only needed if someone still sees the old one.

#### Grant to all users

Select **Grant to all users** and confirm.

This gives every **active** user in the tenant **read and write** access to *this* template. People who already had access are skipped.

Success banner example:

> Granted to 12 user(s). 3 already had access. Total tenant users checked: 15.

Use this for a service where everyone in the tenant should be able to start the form. For selective access, use User Manager instead.

### 5.4 Choose / preview templates (Forms)

**Admin → Template Management → Choose / preview templates**  
Also in the header as **Forms** when you have more than one form.  
Page: `/templates`  
Title: **Choose a form**

![Radio list of forms with Live / Not live for admins](images/06-choose-a-form.png)

Admins see live and not-live forms (not-live labelled for preview). End users only see live forms they can access.

Template managers see every form, but can only choose the ones they have been given access to. The others are greyed out with **You do not have access to this template**. To give access, edit the user in **User Manager** and tick the form.

Select a form, then **Go to dashboard**.

---

## 6. Custom status labels

**Admin → Template Management → Custom Status Labels**  
Page: `/admin/custom-status-label-overrides`  
Title: **Admin - Custom Status Overrides**

![Template selector, Base Status, Custom Status Value](images/07-custom-status-labels.png)

The underlying statuses stay the same (**Created**, **In progress**, **Submitted**, **Deleted**). You only change the **words people see** on dashboards, listings, and filters.

1. Choose a **Template**. Template managers can only choose templates they have been given access to; the others are greyed out.
2. Choose a **Base Status**.
3. Enter the **Custom Status Value** (the label to show).
4. Select **Save Overrides**.

The cache refreshes immediately on every server. Repeat for each base status you want to rename (for example “In progress” → “Draft”).

---

## 7. Dashboard columns (via the template)

Set dashboard columns in **Template Studio**, under the template settings. You can still add them in the template JSON, then save a new version in Template Manager.

The applications dashboard (`/applications/dashboard`) heading defaults to **Your {plural}** and can be overridden in [Organisation settings](#11-organisation-settings), including a `{template_name}` placeholder that names the form the user is in. The table columns come from the template’s `"dashboard"` section.

![Dashboard table with a mix of system and field columns](images/08-dashboard-custom-columns.png)

### Default columns

If you omit `"dashboard"`, users see:

- Reference number
- Date started
- Date submitted
- Status
- Action (always kept so people can open a row)

### Add your own columns

In the root of the template JSON:

```json
"dashboard": {
  "columns": [
    { "type": "system", "id": "reference", "order": 10 },
    { "type": "field", "fieldId": "incomingTrustName", "header": "Trust name", "order": 20 },
    { "type": "system", "id": "dateStarted", "order": 30 },
    { "type": "system", "id": "dateSubmitted", "order": 40 },
    { "type": "system", "id": "status", "order": 50 },
    { "type": "system", "id": "action", "order": 60 }
  ]
}
```

| You set | Meaning |
|---------|---------|
| `"type": "system"` | Built-in column. `id` is one of `reference`, `dateStarted`, `dateSubmitted`, `status`, `action`, `leadApplicantName`, `leadApplicantEmail`. |
| `"type": "field"` | Answer from the form. `fieldId` must match the question’s id. `header` is the column title. |
| `order` | Lower numbers appear first. |

**Rules you will feel in the UI:**

- At most **three** field columns (any extras are ignored).
- If you only list field columns, the default system columns are still added.
- Column **headings** come from the **latest** template version. Cell **values** come from each application’s own answers. Older applications show a blank cell if that field did not exist yet.
- Prefer simple answers (text, date, radios). File uploads do not work well in a table cell.
- **Lead applicant name** (`leadApplicantName`) and **Lead applicant email** (`leadApplicantEmail`) are optional. They are not part of the default columns. After a lead applicant is changed, these columns show the new person.

You can also point `fieldId` at a field inside a repeatable collection; several items are shown joined with commas. Full path rules are in the [designer manual, §3.1](Form-Template-Designer-Manual.md#31-dashboard-columns-dashboard).

After you save the version, **Make live** (if needed) and clear caches so the dashboard picks up the new headings.

### Filters on the dashboard

Whether filters appear is **not** in the template. Turn them on in Organisation settings (**Enable application filters**).

When enabled, **Filter {plural}** includes:

- Reference number (all or part)
- Status (uses your custom labels)
- Date started (from / to)
- Date submitted (from / to)

**Apply filters** / **Clear filters**. Page size is also set in Organisation settings.

---

## 8. Users and form access

**Admin → Users & Roles → User Manager**  
Page: `/admin/user-manager`

![User cards with role, forms, Edit / Permissions / Remove, and the access audit trail](images/09-user-manager.png)

Lead copy: “Manage who can access forms in this tenant.”

Removing someone **does not delete their account**. It only clears their access in **this** tenant.

If someone who is not a user in this tenant signs in (and the service does not register new users automatically), they see **You do not have permission** with the message “You are not authorised to access this service. If you think you should have access, contact your administrator.” They are signed out of the service. Add them in User Manager to give them access.

### 8.1 The user list

Each person is a card showing:

- Name, **Edit**, **Permissions**
- Email
- Role tag (User, Admin, Caseworker, custom roles, …)
- Forms they can access, with Live / Not live (and “Show all forms” if there are more than three)
- **Remove from tenant** (with a confirmation)

**Add new user** opens the add screen.

### 8.2 Add a user

Page: `/admin/user-manager/add`  
Title: **Add user**

![Name, email, role, and form checkboxes](images/10-user-manager-add.png)

1. **Name** and **Email address**.
2. **Role** — the system **User** role plus any custom roles from Role Manager.  
   Only a **SuperAdmin** can assign the tenant **Admin** role. Tenant Admins do not see Admin in the list.
3. **Forms** — tick the templates this person should use.  
   Required for the **User** role. Optional for custom roles that already get application access from Role Manager (for example Caseworker).
4. Select **Add user**.

If the email already exists in this tenant, you will be told so.

### 8.3 Edit a user

Page: `/admin/user-manager/edit`  
Title: **Edit user**

Name and email are read-only. You can change **Role** and **Forms this user can access**, then **Save**.

Where the tenant uses Test Authentication, the page also has a **Sign-in lock** section above the role, with its own save button (see 8.9).

Changing only form access does **not** change the person’s role. The access audit trail records that as form access updated, not as a new role assignment.

### 8.4 User-level permissions

From a user card, select **Permissions**.  
Page title: **Manage permissions**

![Add a permission (resource type, key, access type) and the grants table](images/11-user-permissions.png)

Use this for extra grants on top of the role (for example a one-off template). Each grant is:

- **Resource type** (Template, Application, ApplicationFiles, …)
- **Resource key** (usually a GUID, an email, or `Any` where allowed)
- **Access type** (Read, Write, Delete — **not** Manage)

**Manage** cannot be given to an individual. Create or assign a **role** that includes Manage instead (Role Manager).

Empty state: “No user-level permissions added yet.”

### 8.5 Access audit trail

At the bottom of User Manager: **Access audit trail**.

“Recent role assignment and access changes in this tenant (last 50).”

Columns: When (UTC), Subject email, Action, Role, Actor email, Details.

Typical actions:

| Action | When you see it |
|--------|-----------------|
| **RoleAssigned** | A user was created or their role changed |
| **FormAccessUpdated** | Their form (template) list was changed without a role change |
| **MembershipDeactivated** | They were removed from the tenant |
| **TestAuthAuthenticatorSetupCodeCreated** | An admin created an authenticator app setup code for them (test environments only, see 8.8) |
| **TestAuthSignInLocked** | An admin locked them out of sign-in (test environments only, see 8.9) |
| **TestAuthSignInUnlocked** | An admin unlocked their sign-in (see 8.9) |
| **TestAuthTemporaryLockoutCleared** | An admin used **Unlock now** after they entered too many wrong authenticator app codes (see 8.9) |

### 8.6 Grant to all vs User Manager

People who **auto-register** (first sign-in) do **not** get every live form:

| Live templates on the tenant | What the new user can open |
|------------------------------|----------------------------|
| None | Nothing — they stay signed in and see a message to ask an admin for form access |
| Exactly one | That form, automatically (any default list is ignored) |
| More than one | Every form in the tenant's **default templates list** that is live. If no list is set, or none of the listed forms are live: nothing (same message) |

They must still be able to sign in without a form. After you grant forms in User Manager, they should get access on the next page load (or after signing out and back in).

#### Set the default templates for new users

Use this when several forms are live and you want new users to start with some of them automatically, for example "everyone gets the main application form and the enquiry form, but not the pilot form".

You can do this as a tenant **Admin** or **SuperAdmin**.

1. Find the **Template ID** of each form you want new users to get. Open **Admin → Template Management → Template Manager**, choose the template and select **Open template**. The ID is shown in the summary (see [5.3 Template Manager](#53-template-manager)). It looks like `3f2b8c1e-5a4d-4e7b-9c0a-1d2e3f4a5b6c`.
2. Check each form is **live** (`(Live)` in the template picker). Forms that are not live are skipped, even if they are on the list.
3. Open **Admin → Tenant settings**.
4. If a **SelfRegistration** setting with Target **Shared** already exists, edit it in **Existing settings**. Otherwise use **Add a setting** with:
   - **Category:** `SelfRegistration`
   - **Target:** `Shared`
   - **Secret:** leave unticked
   - **Settings JSON:** the list of template IDs, in quotes, separated by commas:

   ```json
   {
     "DefaultTemplateIds": [
       "3f2b8c1e-5a4d-4e7b-9c0a-1d2e3f4a5b6c",
       "8a7d6c5b-4e3f-4a2b-9c1d-0e9f8a7b6c5d"
     ]
   }
   ```

5. Select **Validate / diff**. If an ID is mistyped you see an error naming its position, for example `DefaultTemplateIds[1] must be a non-empty GUID` (positions start at 0, so `[1]` is the second ID).
6. Select **Apply add** or **Apply update**. The config cache refreshes automatically.

The list applies to people who **sign in for the first time after you save it**. Existing users are not changed. Use User Manager or **Grant to all users** for them. The one exception is an existing user with the **User** role and no forms at all, who picks up the defaults the next time they sign in.

**Things to know**

- Order does not matter, and listing the same ID twice is harmless.
- Making a listed form **not live** stops it being granted to new users. Making it live again starts granting it again. You do not need to edit the list.
- To stop auto-granting forms, delete the `SelfRegistration` setting or set `"DefaultTemplateIds": []`.
- The list only grants **read and write** access to those forms. It does not change the user's role.

**Older single-form setting**

Tenants set up before the list existed may have:

```json
{ "DefaultTemplateId": "3f2b8c1e-5a4d-4e7b-9c0a-1d2e3f4a5b6c" }
```

This still works and is combined with `DefaultTemplateIds` if you set both. For a new setup, use `DefaultTemplateIds`, even for a single form.

A legacy `ExternalApplicationsApiClient:DefaultTemplateId` tenant setting is only used when neither `DefaultTemplateIds` nor `DefaultTemplateId` is set.

> **Platform note:** if the web app's own configuration sets `ExternalApplicationsApiClient:DefaultTemplateId` (in app settings rather than in Tenant settings), it overrides this list. New users then get only that one form, and registration fails if it is not live. Ask the platform team to clear it if your list seems to be ignored.

| Need | Use |
|------|-----|
| Everyone in the tenant should use one form | Template Manager → **Grant to all users** |
| Only some people, or different forms per person | User Manager add/edit |
| A team that can see *all* applications | Role Manager → **Create Caseworker role**, then assign it in User Manager |

### 8.7 Contributors (application collaborators)

Invite/remove of extra people on **one application** is done from that application’s task list when the template has `"contributorPattern": true`.

On the invite page, the lead applicant chooses what the invitee can do on **that application** (wording uses the form’s singular term from the template or Organisation settings, for example “visit”):

- **View this …** (always included)
- **Change this …**
- If the form has file uploads: **View uploaded files**, **Upload files**, and **Delete uploaded files**

The lead applicant first sets these choices when they invite the person. On the contributors list, each invitee appears as a card that shows the permissions they have. To change them later, the lead applicant selects **Edit permissions** on that person's card, changes the ticks and selects **Save changes**. They do not need to remove the person and invite them again. The person's name and email address cannot be changed here. They get the same "access granted" email as when they were first invited, each time changes are saved. If the lead applicant selects **Save changes** without changing any tick, nothing is saved and no email is sent. If FlexForms cannot load or save the change, the lead applicant sees an error and the person's access is left as it was.

The checkboxes are pre-selected from the template’s **Role for invited contributors**:

- **User** (or none chosen) → all options selected (full access)
- Any other role → view only (**View this …**, and **View uploaded files** when the form has uploads)

The lead can still change the ticks before sending the invite.

In Template Studio, **Role for invited contributors** also sets the **tenant membership role** for people who are not already in the tenant. Admin, SuperAdmin and Administrator cannot be chosen. People already invited keep the access they have. See the [Template Studio user manual](Template-Studio-User-Manual.md#41-role-for-invited-contributors).

Admins and SuperAdmins can also look up who is on an application, or look up a user by email to see the applications they created and who they invited, at **Admin → Users & Roles → Contributor management** (`/admin/contributor-management`). Custom User Manager roles cannot open this page.

### 8.8 Authenticator app setup codes (test environments only)

Page: `/admin/user-manager/authenticator-code`  
Title: **Authenticator app setup code**

Only shown where the tenant uses Test Authentication (never in Production). On the sign in page, testers normally get a one-time password by email. If they cannot receive email they can sign in with an authenticator app instead, but they need to set one up first. Use a setup code for that:

1. Open the person in **Edit user**, then select **Create an authenticator app setup code for this user**.
2. Enter their email address. They do not need to have signed in before.
3. Select **Create setup code** and give them the code (for example `ABCDE-FGHJK`) directly, for example in a Teams message to them only.
4. They choose **I have an authenticator app setup code** on the sign in page, enter the code, scan the QR code with an authenticator app and enter the 6 digit code it shows. This signs them in, and from then on they can choose **Use my authenticator app**.

Things to know:

- Anyone with the code can set up an app and sign in as that person, so treat it like a password.
- A code works **once**, for **24 hours**, and is shown only when you create it. Creating another code for the same email replaces an unused one.
- Setting up with a code replaces any authenticator app the person already had, so this is also how you help someone who lost their phone.
- Tenant admins and User Manager roles can create codes for ordinary users and for themselves. Only a **SuperAdmin** can create a code for another administrator.
- Every code appears in the access audit trail as **TestAuthAuthenticatorSetupCodeCreated** (see 8.5).
- To set up, replace or remove **your own** authenticator app, use **Admin → Users & Roles → Authenticator app**.
- Codes are for the tenant you are signed in to. A SuperAdmin or platform engineer who needs a code for another tenant, without signing in to it, can create one by hand in Redis: see `docs/test-auth-authenticator-setup-codes.md` in the flexforms-api repository.

### 8.9 Sign-in locks (test environments only)

Page: `/admin/user-manager/edit`, section **Sign-in lock**

Only shown where the tenant uses Test Authentication (never in Production).

**Temporary lock.** If someone enters 5 wrong authenticator app codes, their authenticator sign-in is locked for up to 15 minutes, counted from their first wrong code. The sign in page tells them how many minutes to wait and that they can get a one-time password by email instead. The **Status** row shows **Temporarily locked** and when it unlocks. Select **Unlock now** to let them try again straight away.

**Lock a user out.** Tick **Lock this user out of sign-in** and select **Save sign-in lock**. While locked:

- they cannot sign in with a one-time password by email, an authenticator app or a setup code. No email is sent
- the sign in page tells them their account has been locked and to contact their tenant administrator
- the lock never ends on its own. **Status** shows **Locked by an administrator**, with when and by whom

To unlock them, untick the box and select **Save sign-in lock**. That also removes any temporary lock.

- Saving this section does not change the user's role or forms, and saving the role does not change the lock.
- A lock stops new sign-ins. Someone who is already signed in stays signed in until their session ends.
- You cannot lock yourself out. Only a **SuperAdmin** can lock or unlock another administrator.
- Every change appears in the access audit trail (see 8.5).

---

## 9. Roles

**Admin → Users & Roles → Role Manager**  
Page: `/admin/role-manager`  
**Admin and SuperAdmin only.** Custom “user manager” roles cannot open this page.

![Create a role, Create from template (Caseworker / Template Manager), roles table](images/12-role-manager.png)

Copy on the page:

> Create custom roles for this tenant and manage the permissions each role grants. System roles cannot be renamed or deleted.

### 9.1 System roles (fixed)

| Role | Purpose |
|------|---------|
| **User** | Standard applicant. Needs at least one form ticked in User Manager unless a custom role already grants application access. |
| **Admin** | Tenant administrator (this manual). Assigned only by SuperAdmin. |
| **SuperAdmin** | Platform operator. Not something you assign from tenant User Manager. |

You cannot rename, delete, or edit permissions on system roles.

### 9.2 Create a blank custom role

1. Under **Create a role**, enter a **Role name** (do not use SuperAdmin or Admin).
2. Select **Create role**.
3. Select **Manage permissions** on that row and add grants (see [Permissions](#10-permissions--how-they-work)).
4. Assign the role to people in User Manager.

### 9.3 Create from template (recommended starters)

**Create from template** adds a custom role with a sensible starter set. You can change permissions afterwards.

| Button | What you get | Typical use |
|--------|----------------|-------------|
| **Create Caseworker role** | Read all applications and files in the tenant (`Application:Any:Read` and `ApplicationFiles:Any:Read`) | Staff who list and review everyone’s applications, without becoming Admin |
| **Create Template Manager role** | Manage templates (`Template:Any:Manage`). Template managers see every form but only work in the ones they create or are given in User Manager, including forms that are not live yet | Content owners who version forms, test them and go live, without User Manager or Tenant Settings |

Then assign the role on **Add user** / **Edit user**.

### 9.4 Rename, permissions, delete

In **Roles in this tenant**:

- **Custom** rows: **Rename**, **Manage permissions**, **Delete**
- Delete asks you to confirm. Users must be moved off the role first.
- **System** rows: “Permissions are fixed for system roles”

---

## 10. Permissions — how they work

You can ignore this section until you need a custom role. Form checkboxes in User Manager are enough for most applicants.

### 10.1 The three-part grant

Every permission looks like:

**Resource type** + **Resource key** + **Access type**

Examples:

| Grant | Meaning |
|-------|---------|
| Template + *(that form’s ID)* + Read/Write | Can open and fill that form (what the Forms checkboxes set) |
| Template + `Any` + Manage | Template Manager tools on the Admin hub |
| Application + `Any` + Read | See all applications for a template (Caseworker-style **Applications** nav) |
| User + `Any` + Manage | User Manager |

Written out they look like `Template:Any:Manage`. You pick the three parts from dropdowns; you do not have to type the colons.

### 10.2 Role grants vs user grants

```
Role permissions  →  baseline for everyone with that role
        +
User Manager “Forms”  →  extra template access for that person
        +
User Permissions page  →  extra one-off grants (cannot include Manage)
```

Admin and SuperAdmin already bypass most of these checks.

### 10.3 Manage belongs on a role

**Manage** (templates or users) must be on a **role**, not on the user permissions page. That stops a User Manager from quietly making themselves a Template Manager without a named role.

### 10.4 When `Any` is allowed

The permissions screens hint this. `Any` is only valid for certain combinations, including:

- Application — Read  
- ApplicationFiles — Read  
- Template — Write (start applications on any template)  
- Template — Manage (roles only)  
- User — Manage (roles only)  
- FileValidation — Write (platform file-scanning callback)

For a single form, use that template’s GUID as the resource key (User Manager form ticks do this for you).

---

## 11. Organisation settings

**Admin → Tenant Admin → Organisation settings**  
Page: `/admin/organisation-settings`

This is the safe, form-based way to change how the service **looks and reads**. Prefer this over editing the same categories as raw JSON in Tenant Settings.

![Application terminology, Notification banner, Dashboard](images/13-organisation-settings.png)

Lead copy: update display terminology, the site-wide notification banner, and dashboard options. You may need to refresh the browser after save to see banner, wording, or dashboard text changes.

Select **Save settings** at the bottom.

### 11.1 Application terminology

Customise how “application” is labelled across the service (headings, buttons, empty states).

| Field | Hint | Example |
|-------|------|---------|
| **Singular** | For example application, reform plan | `reform plan` |
| **Plural** | For example applications, reform plans | `reform plans` |

Effects you will notice:

- Dashboard title **Your reform plans** (unless overridden in Dashboard text)
- **Start a new reform plan** (unless overridden in Dashboard text)
- Filter panel **Filter reform plans**
- Admin applications list still says “applications” in the page title; day-to-day user language follows these terms

A template can set its own singular and plural in Template Studio. A blank template field keeps these organisation values.

### 11.2 Notification banner

Show a GOV.UK notification banner on **every page** (for example “This is a test environment”).

| Field | Purpose |
|-------|---------|
| **Enabled** | Tick to show the banner |
| **Heading** | For example `Important` or `Warning` |
| **Message** | The body text. Supports Markdown (normal body font by default, plus `**bold**`, headings, bullet lists, and `https` or `mailto:` links) |

![Banner under the header on the dashboard](images/14-notification-banner.png)

### 11.3 Dashboard

| Field | Purpose |
|-------|---------|
| **Page size** | How many rows per page (1 to 500, default 50) |
| **Enable application filters** | Shows the filter panel (reference, status, dates) |
| **Main heading** | Dashboard H1 (for example `Your visits`). Leave blank to use **Your {plural}** |
| **In-progress heading** | Heading above the list (for example `Visits in progress`). Leave blank to use **{Plural} in progress** |
| **Start new heading** | Heading for the start section. Leave blank to use **Start a new {singular}** |
| **Start new hint** | Supporting text under that heading. Leave blank for the default lead-applicant sentence |
| **Start new button text** | Primary button label. Leave blank to use **Start new {singular}** |

Listing options do **not** change which columns appear. Columns come from the template ([section 7](#7-dashboard-columns-via-the-template)).

**Page size** and **Enable application filters** apply to the whole tenant. The five text fields are the default for every template. A template can replace any of them in Template Studio; a blank template field keeps the text you set here.

#### Showing the template name in dashboard text

Any of the five text fields above can include the placeholder `{template_name}`. It is replaced at page load with the name of the form the user is currently working in, so one setting covers every template in your tenant.

| You type | A user in **Transfer** sees |
|----------|-----------------------------|
| `Your applications for {template_name}` | Your applications for Transfer |
| `{template_name} applications in progress` | Transfer applications in progress |
| `Start new {template_name} application` | Start new Transfer application |

Notes:

- The placeholder is not case sensitive, so `{TEMPLATE_NAME}` works too.
- If the service cannot tell which form the user is in, the placeholder is removed and the spacing tidied up, so `Your applications for {template_name}` becomes **Your applications for**. Write your copy so it still reads sensibly without the name.
- The name shown is the one on the form in Template Manager. If you rename a form, people already signed in keep seeing the old name until they choose a form again or their session ends.
- Leaving a field blank still falls back to the terminology default ([section 11.1](#111-application-terminology)); the placeholder only applies to text you enter yourself.

### 11.4 Application submitted page

Customise the default confirmation page after submit (`/application-submitted/{reference}`). This is the fallback for every form in the tenant. A form can replace it in Template Studio under **Application submitted page**.

| Field | Purpose |
|-------|---------|
| **Confirmation title** | Green panel heading (for example `Plan submitted`). Leave blank to use **{Singular} submitted** |
| **Page body** | Markdown for everything below the reference number |

Markdown uses the same **Markdig** renderer as form hints. Supported:

- `## Heading` / `### Subheading`
- Bullet lists (`- item`) and numbered lists (`1. item`)
- **Bold** and *italic*
- Links: `[text](https://…)` or `[email](mailto:name@example.com)`

Raw HTML is stripped. If a template has its own confirmation title or page body, that is used instead of this default. Older per-template copy still stored in tenant settings is used until the template has wording of its own.

### 11.5 Check your answers

This is the page applicants see before they submit. It applies to every template. A template can replace the text fields in Template Studio. **Hide the submit section** stays here and is not set per template.

| Field | Purpose |
|-------|---------|
| **Page heading** | For example `Check your answers`. Leave blank for the built-in heading. |
| **Submit heading** | Heading above the submit button. Leave blank to use the terminology default. |
| **Submit hint** | Confirmation text above the submit button. |
| **Submit button text** | For example `Submit`. |
| **Hide the submit section** | Removes the submit heading, hint and button from the preview page. |

### 11.6 Contributors

Wording for the contributors block on the task list, and for the invite contributors page. This is the default for every template. A template can replace any field in Template Studio.

If you leave a box blank, the FlexForms default wording is used. You can use `{singular}`, `{plural}`, `{template_name}` and `{contributor_email}`.

| Field | Where it appears |
|-------|------------------|
| **Section heading** | Heading of the contributors block. Default: Contributors. |
| **Section text** | Text under that heading. |
| **Invite button** | Button that opens the invite page. |
| **Invite page heading** | Heading of the invite page. |
| **Invite introduction** | First paragraph on the invite page. |
| **DfE Sign-in text** | Paragraph about signing in. `{contributor_email}` is the example email. |
| **After they join** | Paragraph about what happens once a contributor joins. |
| **Add later text** | Paragraph that they can be added later. |
| **Add button** | Button that adds a contributor. |
| **Go to application button** | Button that returns to the application. |
| **Current contributors heading** | Heading above the list of people already invited. |

The table of current contributors keeps its fixed column headings.

### 11.7 Task list buttons

Labels for the buttons at the bottom of a task list. This is the default for every template. A template can replace either label in Template Studio.

| Field | Default when blank |
|-------|--------------------|
| **Review button** | Review {singular} |
| **View button** | View {singular} |

`{singular}` uses the application terminology, or the singular set on that template.

---

## 12. Event mappings

**Admin → Tenant Admin → Event mappings**  
Page: `/admin/event-mappings`

![Schema events, field mappings, and triggers](images/15-event-mappings.png)

This chapter is the full guide. You can skip it if your tenant does **not** send form data to another system. If you do need reporting, data warehouse feeds, or a product-specific processor, read it even if you have never used Azure Service Bus.

High-level design for developers: [Event mapping (HLD)](../README.md#event-mapping-high-level-design) in the Web README.

### 12.1 What this page is for

FlexForms stores answers in its own database. Other teams often need a **copy of selected answers** (or file metadata) at the moment someone **submits a form** or **uploads a file**.

This page tells the FlexForms **API**:

1. **What shape** the outbound message should have (schema event, or a platform “typed” contract).
2. **Which form fields** (and platform facts such as application reference) go into that message (field mapping).
3. **When** to send it (trigger).

Nothing is sent until **all three** are in place for that form. Saving only a mapping, or only a schema, does not publish.

Configuration is stored in TenantConfig for **this tenant only** (categories `SchemaEvents`, `EventMappings`, `EventTriggers`, Target **Shared** so the API can read them). Other tenants cannot see your mappings.

If you have no reporting pipeline, leave the page empty. **No triggers configured yet** means submit and upload do not publish extra messages. Virus scanning still runs (see [12.15](#1215-virus-scanning-always-on)).

### 12.2 Events in plain English

| Everyday idea | What FlexForms calls it |
|---------------|-------------------------|
| “Something just happened that another system should hear about.” | An **event** (a message). |
| “The named moment we care about.” | A **trigger**: `ApplicationSubmitted` or `FileUploaded`. |
| “The label on the message so receivers know which recipe to use.” | **Event type** (for example `TransferApplicationSubmittedEvent` or `LsrpPlanSubmitted`). |
| “The pigeon-holes in Azure that messages land in.” | A Service Bus **topic**. |
| “A named inbox hanging off that pigeon-hole.” | A **subscription**. Your receiving app listens on a subscription, not on the topic itself. |
| “A recipe the platform team already coded in CoreLibs.” | A **typed** event. |
| “A recipe you invent for this tenant, described with JSON Schema.” | A **schema** event. |
| “How form answers are copied into the message.” | A **field mapping**. |

The FlexForms **Web** app is only the editor. The FlexForms **API** is the publisher. Your downstream app is the consumer.

Publishing is **best-effort**. If Service Bus is down or mapping JSON is wrong, the user’s submit or upload **still succeeds**. Failures are logged on the API. Always test in a non-production environment first.

### 12.3 Azure Service Bus for people who have never used it

Azure Service Bus is a Microsoft cloud **message broker**. Think of it as a post office:

1. FlexForms API **posts a letter** (publish / send).
2. The letter goes into a **topic** (a named pile, for example `lsrp-plan-submitted`).
3. Each interested system has a **subscription** (its own copy of that pile).
4. That system **reads letters** from its subscription.

You do **not** create a Service Bus namespace on this Admin page. The platform already points the API at a namespace via `MassTransit` settings (connection string or managed identity). Ask the platform team for:

- Namespace name (looks like `something.servicebus.windows.net`)
- Confirmation that the API identity can **Send** to topics
- Confirmation that your consumer identity can **Listen** on subscriptions

**Topics you usually do not create yourself** (platform / virus scan):

| Topic name | Used for |
|------------|----------|
| `file-scanner-requests` | API asks ClamAV to scan an upload (`ScanRequestedEvent`) |
| `file-scanner-results` | Scanner reports clean or infected (`ScanResultEvent`) |

**Typed product topics** (from CoreLibs `TopicNames` — the Admin catalogue shows the exact name):

| Example event type | Topic name today |
|--------------------|------------------|
| `TransferApplicationSubmittedEvent` | `transfer-application-submitted` |

If the catalogue shows **(no topic resolved)** for a typed event, MassTransit will not know where to publish it. Raise that with the platform team; they need a matching `TopicNames` constant in CoreLibs.

**Schema event topics** are **your** names. You choose `topicName` in the schema definition (for example `lsrp-plan-submitted`). That topic **must exist** in the **same** namespace the API uses. Production usually does **not** auto-create entities.

Naming tips for a new topic:

- Lowercase letters, numbers, hyphens
- Unique in the namespace
- Stable — changing `topicName` later means creating a new topic and moving consumers

### 12.4 The three layers you must configure

Work from the bottom of the page conceptually, even though the screen lists schema first:

```text
1. Schema event   (only if you are not using a platform typed event)
        ↓
2. Field mapping  (template + event type + mapping JSON)
        ↓
3. Trigger        (when to publish + kind Typed or Schema + mapping id)
        ↓
4. Service Bus    (topic exists; consumer has a subscription)
```

| Layer | TenantConfig category | What it does |
|-------|----------------------|--------------|
| Schema events | `SchemaEvents` | Names your message type and which topic to use |
| Field mappings | `EventMappings` | Copies form/metadata into properties |
| Triggers | `EventTriggers` | Binds a lifecycle moment to an event type |

The Admin page writes those categories for you. You can also inspect them under [Tenant settings](#14-tenant-settings), but prefer this page.

**A mapping does not publish by itself.** You must add a trigger that uses the same event type (and the same `mappingId` you put in the JSON).

At runtime the API finds the mapping by **template id + event type**. Keep `mappingId` identical on the mapping and the trigger so operators can tell them apart; do not reuse the same event type with two different mapping ids on one template (only one mapping is stored per template per event type).

### 12.5 Typed events vs schema events

| | **Typed** | **Schema** |
|---|-----------|------------|
| Who defines the contract | Platform (CoreLibs messaging contracts) | You, on this page |
| Where you see the list | Expand **Platform typed-event catalogue** | **Saved schema events** table |
| Topic | From CoreLibs (`TopicNames`) | Your `topicName` |
| Payload | Deserialised into a C# class | `SchemaEventEnvelope` with a dictionary `payload` |
| When to use | The event already exists (for example Transfers submit) | Your product is not in CoreLibs yet |
| Name clash | Reserved names | Must **not** equal a typed event name |

**Promote later:** when a schema event is stable, the platform can add a typed CoreLibs event. You would then create a typed mapping and trigger and retire the schema one.

**Do not** create a schema event named `ScanRequestedEvent`, `ScanResultEvent`, or any name already in the typed catalogue (for example `TransferApplicationSubmittedEvent`). The page will reject a clash with a typed name.

### 12.6 Recommended order of work

1. Agree with the receiving team: **submit**, **file upload**, or both; which fields they need.
2. Decide **typed** (use catalogue) or **schema** (invent a name + topic).
3. If schema: create the **topic and subscription** in Azure ([12.8](#128-create-the-service-bus-topic-and-subscription)), then **Save schema event**.
4. Open **Field mappings**: choose the **template** and **event type**, **Load mapping**, paste JSON, **Save mapping**.
5. Add a **Trigger** (`ApplicationSubmitted` and/or `FileUploaded`), kind **Typed** or **Schema**, mapping id matching the JSON, **Save trigger**.
6. Submit a test application (or upload a test file) in a non-prod tenant.
7. Confirm a message appears on the subscription (Azure Portal **peek**, or your consumer logs).
8. Ask the platform team to **Refresh** tenant configuration if a second API instance looks stale (this page already calls refresh on save).

### 12.7 Schema events — what to type on the page

**Schema event type name** is the `MessageType` consumers filter on. Use PascalCase without spaces, for example `LsrpPlanSubmitted`. This is **not** the Azure topic name.

**Schema definition JSON** must be a JSON **object** with at least:

| Property | Required | Meaning |
|----------|----------|---------|
| `topicName` | Yes | Exact Azure topic name |
| `jsonSchema` | Yes | JSON Schema describing `payload` for humans and consumers. **The API does not validate the live payload against this schema at publish time.** |
| `version` | No | Defaults to `1.0` if omitted. Copied onto the envelope and `SchemaVersion` header |
| `description` | No | Shown in the saved table |

Example definition (copy and adapt):

```json
{
  "topicName": "lsrp-plan-submitted",
  "version": "1.0",
  "description": "LSRP plan submitted for reporting",
  "jsonSchema": {
    "type": "object",
    "additionalProperties": false,
    "required": [ "applicationReference", "localAuthorityName" ],
    "properties": {
      "applicationReference": { "type": "string" },
      "localAuthorityName": { "type": "string" },
      "submittedOn": { "type": "string", "format": "date-time" },
      "submittedByEmail": { "type": "string" }
    }
  }
}
```

Click **Save schema event**. To change an existing one, **Edit definition**, then **Replace schema event**.

`jsonSchema` is your contract with developers. Keep it in sync with `fieldMappings` keys.

### 12.8 Create the Service Bus topic and subscription

Do this in **Azure Portal** (or Bicep/Terraform) on the **same namespace** the API uses.

#### Topic (schema events)

1. Open the Service Bus **namespace**.
2. **Topics** → **+ Topic**.
3. **Name** = the `topicName` value (example `lsrp-plan-submitted`). Must match character-for-character.
4. Leave default size/TTL unless the platform team specifies otherwise.
5. Create.

For **typed** events, the topic should already exist (example `transfer-application-submitted`). Do not invent a different name.

#### Subscription (your consumer)

1. Open the topic.
2. **Subscriptions** → **+ Subscription**.
3. Name it after the consuming app, for example `lsrp-reporting` or `data-warehouse`.
4. Create.

Each extra consumer needs its **own** subscription so they do not steal each other’s messages.

#### Access

| Who | Needs |
|-----|--------|
| FlexForms API | **Send** on the topic (namespace-level send is common) |
| Your function / App Service / Logic App | **Listen** on the subscription (SAS policy or Azure RBAC `Azure Service Bus Data Receiver`) |

Connection strings belong in the **consumer** app settings, not in FlexForms Admin.

#### Optional: SQL filter on the subscription

Schema messages set header `MessageType` to your event type name and `EventKind` to `Schema`. If several schema events share one topic (not recommended), a subscription filter can be `MessageType = 'LsrpPlanSubmitted'`. Prefer **one topic per schema event**.

Typed messages set custom property `eventKind` = `Typed` and `serviceName` = `extapi-{TenantName}` (tenant name from TenantConfig, not the hostname).

### 12.9 Field mappings — how answers become a message

1. **Template ID** — only templates in **this tenant’s catalogue**.
2. **Event type** — typed catalogue name or a saved schema event name.
3. **Load mapping** — empty editor, or the last saved JSON.
4. Edit **Mapping JSON**.
5. **Save mapping**.

The page may save the mapping under both the API template **GUID** and the schema’s string `templateId` (for example `form-001`) so submit-time lookup works either way.

For **typed** events, expand **Expected properties** after load. Extra property names in JSON produce a **warning** (not a hard error). Missing properties are omitted if the source is empty.

`sourceFieldId` for form answers must match the template field `fieldId` ([Form Template Designer Manual](Form-Template-Designer-Manual.md)).

### 12.10 Mapping JSON reference

Top-level object:

```json
{
  "mappingId": "lsrp-plan-submitted-v1",
  "eventType": "LsrpPlanSubmitted",
  "description": "Optional note for other admins",
  "fieldMappings": {
    "propertyNameOnTheEvent": { }
  }
}
```

| Field | Rules |
|-------|--------|
| `mappingId` | Required. Use the same string on the trigger. |
| `eventType` | Must match the dropdown (the page fills it if you omit it). |
| `fieldMappings` | Required, non-empty. Keys = property names on the typed class **or** keys inside the schema `payload`. |

Each entry in `fieldMappings` is a **source** object:

| `sourceType` | What it reads | Extra fields |
|--------------|---------------|--------------|
| `DirectField` | One form answer | `sourceFieldId` |
| `ComplexFieldProperty` | Nested value on a complex/autocomplete field | `sourceFieldId`, `nestedPath` (for example `ukprn`) |
| `Metadata` | Platform facts, not a question | `sourceFieldId` = a metadata key ([12.11](#1211-worked-examples)) |
| `Static` | Fixed or generated value | `transformationType`: `currentDateTime` / `currentDate`, or `defaultValue` |
| `Computed` | Several fields combined | `sourceFieldIds`, `transformationType`: `concatenate`, `sum`, `count`, `any`, `checkEquals` (needs `transformationConfig.compareValue`) |
| `Collection` | Repeating / collection-flow answers | `collectionMapping` (see below) |

Optional on any source: `defaultValue` (used when empty, depending on source type).

**Collection** (`sourceType`: `Collection`):

```json
"academies": {
  "sourceType": "Collection",
  "collectionMapping": {
    "sourceCollectionFieldId": "detailsOfAcademies",
    "extractFirst": false,
    "itemMappings": {
      "ukprn": {
        "sourceType": "ComplexFieldProperty",
        "sourceFieldId": "trustsSearch-field-flow",
        "nestedPath": "ukprn"
      }
    }
  }
}
```

Set `extractFirst` true and `nestedPath` to pull a single nested value from the first row instead of an array.

Empty mapped values are **skipped** (the property is omitted), except where collection mapping returns an empty list.

### 12.11 Worked examples

#### A. Schema event on submit (typical new product)

Trigger: `ApplicationSubmitted`, kind `Schema`.

```json
{
  "mappingId": "lsrp-plan-submitted-v1",
  "eventType": "LsrpPlanSubmitted",
  "description": "Reporting feed when a plan is submitted",
  "fieldMappings": {
    "applicationReference": {
      "sourceType": "Metadata",
      "sourceFieldId": "applicationReference"
    },
    "applicationId": {
      "sourceType": "Metadata",
      "sourceFieldId": "applicationId"
    },
    "localAuthorityName": {
      "sourceType": "DirectField",
      "sourceFieldId": "localAuthorityName"
    },
    "submittedByEmail": {
      "sourceType": "Metadata",
      "sourceFieldId": "submittedByEmail"
    },
    "submittedOn": {
      "sourceType": "Metadata",
      "sourceFieldId": "submittedOn"
    }
  }
}
```

#### B. Typed Transfers submit

Use event type `TransferApplicationSubmittedEvent` (kind **Typed**). Map **only** properties that exist on that contract (see **Expected properties** on the page). Topic is `transfer-application-submitted`. Your consumer must understand the CoreLibs event class, not `SchemaEventEnvelope`.

#### C. File uploaded (schema or typed)

Trigger: `FileUploaded`. Metadata keys that exist **only** on this trigger:

| `sourceFieldId` | Meaning |
|-----------------|--------|
| `fileId` | File GUID |
| `fileName` | Stored name |
| `originalFileName` | Name the user uploaded |
| `filePath` | Storage path without SAS |
| `fileUri` | Read URI (short-lived SAS in hosted environments; `file://` locally). Prefer `filePath` / `fileId` if consumers should not receive a download URL |
| `fileHash` | Content hash |
| `fileSize` | Bytes |
| `uploaderUserId` | Uploader GUID |
| `uploaderEmail` | When known |
| `uploaderName` | Name of the uploader when known. May be an invited contributor rather than the lead applicant |
| `leadApplicantName` | Name of the lead applicant — the user who created the application |
| `uploadedOn` | UTC |

Always available on **both** triggers: `applicationId`, `applicationReference`.

Submit-only metadata: `submittedByUserId`, `submittedByEmail`, `submittedByFullName`, `submittedOn`.

Example fragment:

```json
"fileName": { "sourceType": "Metadata", "sourceFieldId": "originalFileName" },
"downloadUrl": { "sourceType": "Metadata", "sourceFieldId": "fileUri" },
"schoolName": { "sourceType": "DirectField", "sourceFieldId": "schoolName" }
```

#### D. Static timestamp and concatenated fields

```json
"exportedAt": {
  "sourceType": "Static",
  "transformationType": "currentDateTime"
},
"fullName": {
  "sourceType": "Computed",
  "sourceFieldIds": [ "firstName", "lastName" ],
  "transformationType": "concatenate"
}
```

### 12.12 Triggers — when the API actually publishes

| Trigger | Fires when |
|---------|------------|
| `ApplicationSubmitted` | The applicant (or an admin completing on their behalf) **submits** the application |
| `FileUploaded` | A file is stored on an application (each upload can publish) |

Fields on **Save trigger**:

| Field | Meaning |
|-------|---------|
| Trigger | `ApplicationSubmitted` or `FileUploaded` |
| Event kind | `Typed` or `Schema` — must match how you defined the event |
| Event type | Catalogue or schema name |
| Mapping ID | Same string as `mappingId` in the JSON |

You can bind **more than one** event to the same trigger (array). Saving the same event type again **replaces** that binding.

**Remove** deletes that trigger + event type pair. It does not delete the mapping or schema.

Wrong kind (Schema trigger for a typed-only name, or Typed for a schema-only name) will fail at publish: typed lookup will not find a CoreLibs class, schema lookup will not find `SchemaEvents`.

Legacy: old tenants might still have `ApplicationSubmission:PublishEvent` in Tenant Settings. New work should use **Triggers** on this page. The API still honours the legacy section for submit until you migrate.

### 12.13 What the published message looks like

#### Typed

- Body: JSON for the CoreLibs event type.
- MassTransit entity: the CoreLibs topic (example `transfer-application-submitted`).
- Custom properties: `serviceName` = `extapi-{TenantName}`, `eventKind` = `Typed`.

#### Schema

Body is a **`SchemaEventEnvelope`**:

```json
{
  "messageType": "LsrpPlanSubmitted",
  "version": "1.0",
  "topicName": "lsrp-plan-submitted",
  "payload": {
    "applicationReference": "LSRP-1001",
    "localAuthorityName": "Example Council"
  },
  "metadata": {
    "applicationId": "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee",
    "applicationReference": "LSRP-1001",
    "templateId": "11111111-2222-3333-4444-555555555555"
  }
}
```

Headers include `MessageType`, `EventKind` (`Schema`), `serviceName`, `TenantId`, `TenantName`, and `SchemaVersion` when set.

`payload` is only the keys you mapped. Envelope `metadata` always includes application id, reference, and template id even if you did not map them.

### 12.14 How a downstream system should consume it

Typical pattern:

1. Azure Function, App Service, or Logic App with a Service Bus **subscription** trigger.
2. Connection to the **same namespace**.
3. If **schema**: deserialize `SchemaEventEnvelope`, read `payload`, optionally ignore messages whose `messageType` is unknown.
4. If **typed**: use CoreLibs `Messaging.Contracts` (or equivalent JSON) for that event class.
5. Be **idempotent** — retries can deliver the same message more than once. Use the message's `MessageId` to recognise a repeat. This matters even more if your event is delivered through the transactional outbox ([12.19](#1219-delivery-guarantees-transactional-outbox)).
6. Do not block the FlexForms user; this is asynchronous.

FlexForms Web does **not** subscribe to your reporting topics. It only consumes **scan results** (`file-scanner-results`) for malware notifications.

### 12.15 Virus scanning (always on)

Every upload still publishes `ScanRequestedEvent` to `file-scanner-requests`. You **cannot** disable that on this page (`ScanRequestedEvent` is rejected as a trigger event type). Infected files are handled by the platform scan result pipeline, separate from your reporting events.

Tenant **file validation** (Excel schema checks and similar) is optional and separate. Infected files are still deleted; a failed validation only marks the file. Setup: [14.7 File validation](#147-file-validation-tenant-function).

### 12.16 Who can change this

**Admin** and **SuperAdmin** of the current tenant. Custom roles (Template Manager, User Manager) do not get this card unless they are also Admin.

After save, the page refreshes tenant configuration so the API picks up changes without a full platform restart. If another API instance still looks old, use Tenant Settings **Refresh settings** or wait for the provider refresh interval.

### 12.17 Event mappings checklist

- [ ] Receiving team agreed fields and trigger (submit and/or upload)
- [ ] Typed: topic exists (catalogue **Topic** column)
- [ ] Schema: `topicName` created in Azure; subscription created; send/listen rights granted
- [ ] Schema saved; name does not clash with typed events
- [ ] Mapping saved for the correct **template** and **event type**
- [ ] `mappingId` matches the trigger
- [ ] Trigger kind is `Typed` or `Schema` correctly
- [ ] Test submit/upload in non-prod; message peeked on the subscription
- [ ] Consumer handles empty omitted properties and duplicate delivery
- [ ] Agreed with the receiving team whether the event should use the transactional outbox ([12.19](#1219-delivery-guarantees-transactional-outbox)); for new schema topics, decided whether to enable Service Bus duplicate detection

### 12.18 Troubleshooting event mappings

| What you see | What to check |
|--------------|----------------|
| No messages after submit | Is there an `ApplicationSubmitted` trigger? Mapping for that template + event type? Kind matching typed vs schema? |
| No messages after upload | Need a `FileUploaded` trigger; submit trigger will not fire on upload |
| Schema publish skipped in API logs | `SchemaEvents` missing or `topicName` empty; trigger kind not `Schema` |
| Typed publish skipped | Event type not in CoreLibs catalogue; trigger kind not `Typed` |
| Topic not found / unauthorized | Topic name mismatch; wrong namespace; API has no Send |
| Consumer never fires | No subscription; listening to a different topic; competing consumer on the only subscription |
| Empty payload properties | `fieldId` typo; metadata key only exists on the other trigger; empty answers are omitted |
| Warning about unknown properties | Typed mapping keys that are not on the C# contract |
| Cannot save schema name | Name collides with a typed event |
| Still using old mapping | Refresh tenant config; clear that you saved under this tenant’s hostname |
| Messages missing after a Service Bus outage | The event is delivered directly (not through the outbox), so messages raised during the outage were not sent. See [12.19](#1219-delivery-guarantees-transactional-outbox) |
| Consumer received the same message twice | Service Bus redelivery or outbox delivery. Make the consumer ignore a repeated `MessageId`, or see [12.19](#1219-delivery-guarantees-transactional-outbox) for duplicate detection |

API logs (Application Insights) search for `Published schema event`, `Published typed`, `No EventTriggers configured`, `Schema event ... is not defined`, `Event type ... is not a known platform event`.

### 12.19 Delivery guarantees (transactional outbox)

This section explains **how reliably** FlexForms delivers your events, and what that means for the team that consumes them. You do not configure this on the Event mappings page. The platform team sets the default, and you can override it for your tenant (see [Overriding the list for your tenant](#overriding-the-list-for-your-tenant)). Agree the right option with your receiving team.

#### The two ways an event can be delivered

| | Direct (default) | Through the outbox |
|---|---|---|
| **How it works** | The API sends the message straight to Azure Service Bus when the trigger fires. | The API first stores the message in its own database, then a background process sends it to Service Bus and keeps retrying until it succeeds. |
| **If Service Bus is briefly unavailable** | The message is **lost** (the failure is only logged). | The message **waits** and is sent automatically when Service Bus is back. |
| **Duplicates** | Very rare (only Service Bus's own redelivery, see [12.14](#1214-how-a-downstream-system-should-consume-it)). | Occasionally possible: in a rare failure the same message can be sent twice. |
| **Delay** | Immediate. | Usually immediate (milliseconds); at worst a few seconds. |
| **Guarantee** | At most once | At least once |

Think of the outbox as an office out-tray: the letter is dropped in the tray at the same moment the paperwork is filed, and a clerk keeps taking letters to the post office until each one has been posted. Nothing is lost, but if the clerk is interrupted at exactly the wrong moment, a letter might be posted twice.

#### What stays the same

Whichever way an event is delivered:

- It goes to the **same topic**, with the **same message body**.
- It carries the **same headers**, including `TenantId`, `TenantName`, `serviceName`, `MessageType` and `EventKind`.
- The **same `MessageId`** is used if a message is resent, so your consumer can recognise a duplicate.
- Your triggers, mappings and schema definitions do not change.

#### Which events use the outbox

The platform team keeps a list of events that go through the outbox. Every event **not** on the list is delivered directly, as it always has been. **By default the list is empty**, so all tenant events are delivered directly unless the platform team has added them.

Events are listed by name:

- **Typed events**: the event type name, for example `TransferApplicationSubmittedEvent`.
- **Schema events**: either your schema event type name **or** its `topicName`.

The platform list applies to the **whole platform**. If several tenants publish the same typed event, adding it to that list changes delivery for all of them.

#### Overriding the list for your tenant

You can set your own list in the `MassTransit` settings category (Target `Shared`). It applies only to your tenant's events:

```json
{
  "Outbox": {
    "Events": [ "TransferApplicationSubmittedEvent", "transfer-application-submitted-schema" ]
  }
}
```

- Your `Events` list **replaces** the platform list for your tenant. It is not added to it.
- You can also set `Mode` (`Allowlist` or `All`), or `Enabled: false` to deliver all your events directly.
- You cannot switch the outbox on if the platform team has turned it off for the whole platform.
- Changes apply within about a minute, when tenant settings next refresh. No restart is needed.

#### Should my event use the outbox?

Ask your receiving team one question: **"If you receive the same message twice, is that safe?"**

| Their answer | Recommendation |
|---|---|
| Yes, we ignore a `MessageId` we have already processed, or processing twice does no harm (for example "set status to Received") | Ask the platform team to add your event to the outbox list. You get guaranteed delivery. |
| No, a duplicate would cause a problem (for example a second email, a duplicate record, a double payment) | Keep direct delivery (the default), **or** ask for **duplicate detection** on your topic (below). |
| Not sure | Keep direct delivery until they have checked. |

#### Duplicate detection on a topic (for consumers that cannot handle duplicates)

Azure Service Bus can discard a message if it has already seen the same `MessageId` within a time window (for example 10 minutes). With this turned on, an event can use the outbox and your consumer still never sees a duplicate from it.

Things to know:

- It must be set **when the topic is created**. An existing topic has to be recreated or replaced, so plan it with whoever manages your Service Bus infrastructure.
- It needs the Standard or Premium Service Bus tier.
- For **schema events**, you create the topic yourself ([12.8](#128-create-the-service-bus-topic-and-subscription)), so tick **Enable duplicate detection** at creation time if you might want the outbox later.

#### How to request a change

1. Confirm with your receiving team that duplicates are safe, or that duplicate detection is enabled on the topic.
2. Ask the FlexForms platform team (or a SuperAdmin) to add the event type name or topic name to the outbox list for the environment you need (dev first, then staging and production).
3. Test in non-production: fire the trigger and check your subscription receives the message as before.

#### Who can change this

Only the **platform team**. It is a host setting (`MassTransit:Outbox` in the API configuration), not a Tenant Settings category, so tenant Admins and SuperAdmins cannot change it from the Admin UI. Technical reference for the platform team: [flexforms-api `docs/transactional-outbox.md`](https://github.com/DFE-Digital/flexforms-api/blob/main/docs/transactional-outbox.md).

---

## 13. Email placeholder mappings

There is **no dedicated Admin page** for this yet. You configure it under **Admin → Tenant Admin → Tenant Settings** (category `EmailPlaceholderMappings`, Target **Shared**). See [14. Tenant settings](#14-tenant-settings).

The field-mapping language is the **same** as [Event mappings](#12-event-mappings) (`DirectField`, `ComplexFieldProperty`, `Collection`, `Metadata`, and so on). If you already map form answers into Service Bus events, you can reuse the same `sourceFieldId` / `nestedPath` patterns for emails.

### 13.1 What this is for

FlexForms sends **GOV.UK Notify** emails when:

- An application is **submitted** (confirmation to the applicant)
- A **contributor is invited**
- A contributor is **granted access**

The email **body** lives in Notify (not in FlexForms). FlexForms only supplies:

1. Which Notify **template ID** to use (`EmailTemplates` — usually set by the platform team)
2. A dictionary of **personalisation** values that fill `((placeholders))` in that Notify template

**Baseline** personalisation (name, reference, dates) is always sent. **Email placeholder mappings** let you add **extra** values from the submitted form — for example `((AcademyName))` filled from the academy search field — without a code change.

Configuration is stored in TenantConfig for **this tenant only** (category `EmailPlaceholderMappings`, Target **Shared** so the API can read it).

If you never save this category, emails still work with the baseline keys only.

### 13.2 How confirmation emails work

```text
Applicant submits / contributor invited
        │
        ▼
API loads latest form answers
        │
        ▼
Baseline personalisation (always)
   + optional EmailPlaceholderMappings overlay
        │
        ▼
GOV.UK Notify template  →  ((placeholders)) filled  →  inbox
```

| Piece | Where it lives | Who usually owns it |
|-------|----------------|---------------------|
| Email wording / layout | GOV.UK Notify template | Product / platform with Notify access |
| Notify template GUID per form type | TenantConfig `EmailTemplates`, overridable on the form as `emailTemplates` | SuperAdmin / platform, or Template Studio |
| Extra placeholders from form answers | TenantConfig `EmailPlaceholderMappings` | Tenant Admin (this section) |

**Important:** The personalisation **key** in FlexForms must match the Notify placeholder name **exactly** (case-sensitive). If Notify has `((AcademyName))`, the mapping JSON key must be `AcademyName`, not `academy_name`.

### 13.3 Baseline placeholders (always sent)

These are sent even when `EmailPlaceholderMappings` is empty. Put the matching `((...))` tokens in your Notify template if you need them.

#### Application submitted (`ApplicationSubmitted`)

| Personalisation key | What the applicant sees |
|---------------------|-------------------------|
| `user_full_name` | Submitter’s full name |
| `application_reference` | Human-readable application reference |
| `submitted_date` | Date as `dd/MM/yyyy` |
| `submitted_time` | Time as `HH:mm` |

#### Contributor invited (`ContributorInvited`)

| Personalisation key | What the invitee sees |
|---------------------|------------------------|
| `contributor_name` | Contributor’s name |
| `application_reference` | Application reference |
| `added_date` | Date as `dd/MM/yyyy` |
| `added_time` | Time as `HH:mm` |

#### Contributor access granted (`ContributorAccessGranted`)

| Personalisation key | What the contributor sees |
|---------------------|---------------------------|
| `contributor_name` | Contributor’s name |
| `application_reference` | Application reference |
| `granted_date` | Date as `dd/MM/yyyy` |
| `granted_time` | Time as `HH:mm` |
| `access_types` | Comma-separated access types (for example `Read, Write`) |

Notify template ID resolution for access-granted emails still uses the `ContributorInvited` Notify template entry today. **Personalisation mappings** use the separate email type key `ContributorAccessGranted` so you can send different extra placeholders without changing that shared Notify ID.

### 13.4 Recommended order of work

1. Decide which **extra** facts from the form should appear in the email (for example academy name, trust name).
2. In **GOV.UK Notify**, edit the template and add `((YourPlaceholderName))` where the text should appear. Save and note the exact spelling.
3. In the form template schema, find the question’s **`fieldId`** (see [Form Template Designer Manual](Form-Template-Designer-Manual.md)). For nested values (autocomplete / complex objects), note the property path (for example `name` or `ukprn`).
4. In FlexForms **Tenant Settings**, add or update **`EmailPlaceholderMappings`** (Target **Shared**) with a mapping for the right **template** and **email type** ([13.5](#135-step-by-step--add-a-custom-placeholder)).
5. Submit a test application (or invite a contributor) in a non-production environment and check the email in Notify’s test inbox / letterbox.

### 13.5 Step by step — add a custom placeholder

Example goal: show the academy name in the **application submitted** confirmation email.

#### A. Notify template

In the Notify template body, add something like:

```text
You submitted an application for ((AcademyName)).
Your reference is ((application_reference)).
```

Keep the existing baseline tokens (`application_reference`, `user_full_name`, and so on) if you still need them.

#### B. Find the form field Id

Open the live template schema (Template Manager / Forms designer). Find the academy question. Note its `fieldId` — for example `academiesSearch`. If the answer is a JSON object with a display name, the nested property is usually `name`.

#### C. Save TenantConfig

1. Open **Admin → Tenant Admin → Tenant Settings**.
2. **Add a setting** (or **Update** if `EmailPlaceholderMappings` already exists).
3. **Category:** `EmailPlaceholderMappings`
4. **Target:** `Shared` (required — the API must read this at send time)
5. **Settings JSON:** use the shape in [13.6](#136-mapping-json-shape). Example for one form:

```json
{
  "form-001": {
    "ApplicationSubmitted": {
      "mappingId": "transfer-submitted-email-v1",
      "eventType": "ApplicationSubmitted",
      "description": "Extra personalisation for Transfers submitted email",
      "fieldMappings": {
        "AcademyName": {
          "sourceType": "ComplexFieldProperty",
          "sourceFieldId": "academiesSearch",
          "nestedPath": "name"
        }
      }
    }
  }
}
```

6. **Validate / diff**, then **Add setting** or **Update**.
7. If another admin changed config recently, **Refresh settings** first.

#### D. Template keys (GUID vs `form-001`)

Use either:

- The schema string `templateId` (for example `form-001`), or
- The API template **GUID**

The API looks up the exact key first, then falls back across sibling template keys for the same email type (same behaviour as Event mappings). Prefer saving under the key your team already uses for Event mappings so both stay aligned.

You may nest **several email types** under the same template key:

```json
{
  "form-001": {
    "ApplicationSubmitted": { "...": "..." },
    "ContributorInvited": { "...": "..." },
    "ContributorAccessGranted": { "...": "..." }
  }
}
```

### 13.6 Mapping JSON shape

Outer object: **template key → email type → mapping**.

Each mapping object:

```json
{
  "mappingId": "my-email-mapping-v1",
  "eventType": "ApplicationSubmitted",
  "description": "Optional note for other admins",
  "fieldMappings": {
    "NotifyPlaceholderName": { }
  }
}
```

| Field | Rules |
|-------|--------|
| `mappingId` | Required. A label for this version of the mapping (for your records). |
| `eventType` | Required. Must match the email type key: `ApplicationSubmitted`, `ContributorInvited`, or `ContributorAccessGranted`. |
| `fieldMappings` | Required. Keys = Notify personalisation names. Values = how to fill them (same DSL as Event mappings). |

**Merge behaviour**

- Baseline keys are always included.
- Mapped keys are **added** on top.
- If you map a key that already exists in the baseline (for example `user_full_name`), the **mapped value wins**.
- Empty mapped values are **skipped** (that placeholder is not overwritten / not added).

### 13.7 How to link a placeholder to a form field

Each entry under `fieldMappings` is a **source** object. `sourceFieldId` for form answers must match the template field `fieldId`.

| `sourceType` | What it reads | Extra fields |
|--------------|---------------|--------------|
| `DirectField` | One form answer (plain text / simple value) | `sourceFieldId` |
| `ComplexFieldProperty` | Nested value on a complex / autocomplete field | `sourceFieldId`, `nestedPath` (for example `name`, `ukprn`) |
| `Collection` | First row or mapped rows from a repeating collection | `collectionMapping` (same as Event mappings — see [12.10](#1210-mapping-json-reference)) |
| `Metadata` | Platform facts (not a question on the form) | `sourceFieldId` = a metadata key ([13.8](#138-metadata-keys-you-can-use)) |
| `Static` | Fixed or generated value | `transformationType`: `currentDateTime` / `currentDate`, or `defaultValue` |
| `Computed` | Several fields combined | `sourceFieldIds`, `transformationType`: `concatenate`, `sum`, `count`, `any`, `checkEquals` |

Optional on any source: `defaultValue`.

**Notify tip:** Prefer string-friendly values (names, references, short text). Large JSON blobs are not useful in an email body.

### 13.8 Metadata keys you can use

Use `"sourceType": "Metadata"` and set `sourceFieldId` to one of these.

**Always available (any of the three email types)**

| `sourceFieldId` | Meaning |
|-----------------|--------|
| `applicationId` | Application GUID |
| `applicationReference` | Human-readable reference |

**Application submitted only**

| `sourceFieldId` | Meaning |
|-----------------|--------|
| `submittedByUserId` | Submitter’s user id |
| `submittedByEmail` | Submitter’s email |
| `submittedByFullName` | Submitter’s full name |
| `submittedOn` | UTC timestamp of submit (raw; baseline already formats date/time separately) |

**Contributor invited only**

| `sourceFieldId` | Meaning |
|-----------------|--------|
| `contributorName` | Contributor display name |
| `contributorEmail` | Contributor email |
| `addedOn` | When they were added |

**Contributor access granted only**

| `sourceFieldId` | Meaning |
|-----------------|--------|
| `contributorName` | Contributor display name |
| `contributorEmail` | Contributor email |
| `grantedOn` | When access was granted |
| `accessTypes` | Access types string |

### 13.9 Worked examples

#### A. Academy name on the submitted confirmation email

```json
{
  "9A4E9C58-9135-468C-B154-7B966F7ACFB7": {
    "ApplicationSubmitted": {
      "mappingId": "transfer-submitted-email-v1",
      "eventType": "ApplicationSubmitted",
      "fieldMappings": {
        "AcademyName": {
          "sourceType": "ComplexFieldProperty",
          "sourceFieldId": "academiesSearch",
          "nestedPath": "name"
        }
      }
    }
  }
}
```

Notify body: `Thank you for submitting an application about ((AcademyName)).`

#### B. Outgoing trust name from a collection (first row)

```json
{
  "form-001": {
    "ApplicationSubmitted": {
      "mappingId": "transfer-submitted-email-v2",
      "eventType": "ApplicationSubmitted",
      "fieldMappings": {
        "OutgoingTrustName": {
          "sourceType": "Collection",
          "collectionMapping": {
            "sourceCollectionFieldId": "detailsOfOutgoingTrusts",
            "extractFirst": true,
            "nestedPath": "trustsSearch-field-flow.name"
          }
        }
      }
    }
  }
}
```

#### C. Plain text field + override a baseline key from metadata

```json
{
  "form-001": {
    "ApplicationSubmitted": {
      "mappingId": "plan-submitted-email-v1",
      "eventType": "ApplicationSubmitted",
      "fieldMappings": {
        "LocalAuthorityName": {
          "sourceType": "DirectField",
          "sourceFieldId": "localAuthorityName"
        },
        "user_full_name": {
          "sourceType": "Metadata",
          "sourceFieldId": "submittedByFullName"
        }
      }
    }
  }
}
```

#### D. Contributor invite — include something from the application form

```json
{
  "form-001": {
    "ContributorInvited": {
      "mappingId": "transfer-contributor-invite-email-v1",
      "eventType": "ContributorInvited",
      "fieldMappings": {
        "AcademyName": {
          "sourceType": "ComplexFieldProperty",
          "sourceFieldId": "academiesSearch",
          "nestedPath": "name"
        }
      }
    }
  }
}
```

The API loads the application’s **latest saved answers** when building contributor emails, so form-based placeholders work there too (as long as those answers were saved before the invite).

### 13.10 Who can change this

| Who | What they can do |
|-----|------------------|
| **Tenant Admin** | Add / update `EmailPlaceholderMappings` via Tenant Settings (safe category) |
| **SuperAdmin** | Same, plus `EmailTemplates` (Notify template GUIDs) and provider secrets under `Email` |
| Product / Notify editors | Change the Notify template wording and `((placeholders))` |

You need **Notify access** (or a colleague who has it) to add new `((...))` tokens. Saving FlexForms config alone does not change the email layout.

### 13.11 Email placeholders checklist

- [ ] Notify template updated with the new `((PlaceholderName))` spelling
- [ ] Baseline tokens still present if you still need name / reference / dates
- [ ] `fieldId` copied from the form schema (spelling and casing match)
- [ ] For complex fields, `nestedPath` matches the stored property (often `name`)
- [ ] `EmailPlaceholderMappings` saved with Target **Shared**
- [ ] Outer key is the correct template (GUID or schema `templateId`)
- [ ] Inner key is the correct email type (`ApplicationSubmitted` / `ContributorInvited` / `ContributorAccessGranted`)
- [ ] `eventType` inside the mapping matches that email type
- [ ] Tested in non-prod; personalisation visible in Notify preview / received email

### 13.12 Troubleshooting email placeholders

| What you see | What to check |
|--------------|----------------|
| Email arrives but custom text is blank | Placeholder name mismatch Notify vs JSON key; empty form answer (empty values are skipped); wrong `fieldId` / `nestedPath` |
| Email never includes the new placeholder | Mapping saved under wrong template key or wrong email type; Target not `Shared`; tenant config not refreshed |
| Only baseline fields appear | No `EmailPlaceholderMappings` for this template + email type (that is normal until you add one) |
| Contributor email missing form values | Answers not saved yet on the application; wrong collection / field Ids |
| Notify rejects the send | Notify template does not define that personalisation key, or value type is unexpected — keep values as short strings |
| Wrong Notify template altogether | That is `EmailTemplates` / host mapping — ask SuperAdmin; not fixed by placeholder mappings |

API logs (Application Insights) search for `Applying email placeholder mapping`, `No EmailPlaceholderMappings`, `Email sent successfully`, `Could not resolve email template`.

---


## 14. Tenant settings

**Admin → Tenant Admin → Tenant Settings**  
Page: `/admin/tenant-settings`

![Health, settings table, add a setting, audit log](images/16-tenant-settings-overview.png)

This is the **full configuration editor**: categories of JSON stored for Web, API, or Shared. Organisation settings and Event mappings write into the same store through friendlier screens. Use Tenant Settings when you need a category that has no dedicated page (for example [Email placeholder mappings](#13-email-placeholder-mappings)), or when you are asked to by the platform team.

**Secrets are not shown as full plaintext to Tenant Admins.** Rows marked **Secret** (or forced-secret categories such as `ConnectionStrings`, `Authorization`, `Email`) keep non-secret fields visible, but secret-looking values are replaced with `__REDACTED__`. See [14.4 How secrets are shown and saved](#144-how-secrets-are-shown-and-saved).

Select **Refresh settings** after another admin has changed config, or if health looks stale.

### 14.1 Tenant health

A table of checks (Pass / Warn / Fail), including:

- Config source
- Settings loaded
- Hostname mapping
- CORS origins
- Interactive auth scheme
- Catalogue refresh

Plus a read-only snapshot of effective runtime configuration.

Treat a Fail as “ask the platform team” unless you just changed a setting and can **Validate / diff** it.

### 14.2 What a tenant Admin should usually change here

Prefer the dedicated screens first. If you must use this page, these categories match everyday product choices:

| Category | Target | What it controls | Better UI |
|----------|--------|------------------|-----------|
| **ApplicationTerminology** | Web | Singular / plural labels | Organisation settings |
| **NotificationBanner** | Web | Site-wide banner | Organisation settings |
| **Dashboard** | Web | Page size, filters, and dashboard display text | Organisation settings |
| **ApplicationSubmittedPage** | Web | Default confirmation title and markdown body (per-template copy is in Template Studio) | Organisation settings |
| **EventMappings** | Shared | Field mappings | Event mappings |
| **SchemaEvents** | Shared | Tenant event shapes | Event mappings |
| **EventTriggers** | Shared | Submit / upload publish bindings | Event mappings |
| **EmailPlaceholderMappings** | Shared | Extra GOV.UK Notify personalisation from form answers | This page (JSON) — see [Email placeholder mappings](#13-email-placeholder-mappings) |
| **Layout** | Web | Service name in the header, phase banner text and links, footer links | This page (JSON) — there is no separate form |
| **FileValidation** | Shared | Whether submit is blocked until a tenant function validates eligible files | This page (JSON) — see [14.7](#147-file-validation-tenant-function) |
| **FormEngine** | Web | Search APIs behind autocomplete questions (endpoint, API key or client credentials, dropdown/confirmation labels) | This page (JSON) — see [14.8](#148-autocomplete-search-formengine-complex-fields) |
| **SelfRegistration** | Shared | Which live forms new users get automatically when several forms are live (`DefaultTemplateIds`) | This page (JSON) — see [8.6](#86-grant-to-all-vs-user-manager) |

**Layout** example (illustrative):

```json
{
  "ServiceName": "Local SEND Reform Plans",
  "PhaseBanner": {
    "PhaseText": "Beta",
    "Links": [
      { "Text": "Feedback", "Url": "/feedback" },
      { "Text": "Give feedback (survey)", "Url": "https://forms.office.com/your-survey" }
    ]
  },
  "FooterLinks": [
    { "Text": "Privacy", "Url": "/privacy" },
    { "Text": "Accessibility statement", "Url": "https://www.gov.uk/help/accessibility-statement" }
  ]
}
```

`ServiceName` is the product name in the GOV.UK header and the browser title on the dashboard.

**Phase banner links** (`PhaseBanner.Links`, first 2 shown) open in a new tab. A `Url` can be either:

- a full external address starting with `https://` or `http://`, used as-is; or
- the path of a page in this service (for example `/feedback`). It must match an existing page, otherwise the link will be blank.

**Footer links** (`FooterLinks`, first 6 shown) can be any internal path or full external address, and open in the same tab.

### 14.3 What to leave for SuperAdmin / platform

Do not edit these unless you have been briefed. They can lock people out or break the API.

| Category | Why it is sensitive |
|----------|---------------------|
| **Authentication** | Forces the login scheme (`TestAuthentication`, `DfESignIn`, `EntraSso`) |
| **TestAuthentication** | Dev/test login (often secret) |
| **EntraSso** / **DfESignIn** | Real SSO client IDs, secrets, endpoints |
| **Authorization** | API token behaviour |
| **ConnectionStrings** | Databases |
| **InternalServiceAuth** | Machine-to-machine keys |
| **AuthProviders** | API keys / mTLS. Needed for the file-validation callback — see [14.7](#147-file-validation-tenant-function) |
| **AllowedHosts** | Which hostnames the app accepts |
| **FeatureManagement** | Feature flags |
| **Email** / **EmailTemplates** | Notify API key and template GUIDs (platform-owned) |
| **FormEngine** | Contains search API keys or OAuth client secrets. You may add a `ComplexFields` entry when briefed — see [14.8](#148-autocomplete-search-formengine-complex-fields). Do not delete existing Trust / Establishment / Upload ids. |

The page also explains how SuperAdmins switch login without a platform restart (TestAuthentication / EntraSso / Authentication `Scheme`). Tenant Admins should not do this unprompted.

### 14.4 How secrets are shown and saved

Tick **Secret (encrypt at rest)** when a category stores passwords or keys. Some categories are **always** encrypted at rest even if you forget the checkbox (`ConnectionStrings`, `Authorization`, `AzureAd`, `DfESignIn`, `EntraSso`, `TestAuthentication`, `InternalServiceAuth`, `Email`, `FileStorage`, `ApplicationInsights`, `AuthProviders`).

#### What you see in the editor

The page does **not** redact the whole JSON blob. Only **secret leaves** (individual string values) are replaced with `__REDACTED__`. Everything else stays readable so you can edit non-secret fields safely.

| Example property | Shown as |
|------------------|----------|
| `Issuer`, `Audience`, `ClientId`, `Email`, `Enabled` | Real value (not a secret leaf) |
| `SecretKey`, `ClientSecret`, `ApiKey`, `Password`, `KeyHash`, `JwtSigningKey`, … | `__REDACTED__` |
| Any value under **ConnectionStrings** | `__REDACTED__` |

**Who can see plaintext**

| Role | Environment | What the UI / list API returns |
|------|-------------|-------------------------------|
| Tenant Admin | Any | Secret leaves redacted |
| SuperAdmin | Development, Local, Dev, Test, Testing | Full plaintext (so platform work is fast) |
| SuperAdmin | Production, Staging, or unknown | Secret leaves redacted |

In Production, a SuperAdmin who must read one secret leaf uses the API only:

`POST /v1/admin/tenants/{tenantId}/settings/reveal`  
with `category`, `target`, `path` (for example `SecretKey` or `Providers[0]:KeyHash`), and a **reason**. That call is rate-limited and written to the audit log as `SecretRevealed` (path and reason only — never the value).

#### What is saved when you Update

Saving always posts the JSON in the textarea. The API then:

1. Finds every `__REDACTED__` leaf and **puts back the currently stored secret** for that path.
2. Keeps any **new plaintext** you typed in place of a sentinel (that rotates the secret).
3. Saves non-secret fields exactly as you typed them.
4. Encrypts the whole category again when the row is secret.

| What you do in the UI | What is stored |
|-----------------------|----------------|
| Leave `__REDACTED__` on `SecretKey`, change `Issuer` | Old secret kept; new Issuer saved |
| Replace `__REDACTED__` with a new secret string | New secret saved |
| Paste `__REDACTED__` on a path that did not exist before | Save is **rejected** (nothing to restore) |
| SuperAdmin in Dev/Test edits plaintext secrets | New values saved as typed |

**Practical tip for Tenant Admins:** edit only the fields you can see. Do not delete or invent `__REDACTED__` placeholders.

### 14.5 How to add or update a setting

Existing rows show **Category**, **Target**, JSON, **Secret**, then:

- **Validate / diff** — checks the JSON before save (secret leaves stay redacted in the preview unless you are SuperAdmin in Dev/Test)
- **Update**
- **Delete** (cannot be undone)

**Add a setting:**

1. **Category** — use a name from the cookbook list on the page.
2. **Target** — `Shared`, `Api`, or `Web` (must match what that category supports).
3. **Settings JSON**
4. Tick **Secret (encrypt at rest)** if the payload contains passwords or keys.
5. **Validate / diff**, then **Add setting**.

**Export settings** / **Import settings** copy configuration between environments. Export replaces secret categories with a placeholder; import skips those placeholders so existing secrets in the target environment are not wiped. Re-enter secrets in the target environment when promoting.

### 14.6 Audit log

**Audit log** on this page lists recent setting changes: When (UTC), Action, Category, Target, Actor. Actions include Created, Updated, Deleted, and `SecretRevealed` (SuperAdmin break-glass reveal via the API).

### 14.7 File validation (tenant function)

This is **optional**. It is **not** virus scanning (that is always on — see [12.15](#1215-virus-scanning-always-on)).

Use it when your organisation has an Azure Function that checks uploaded files (for example Excel columns) and FlexForms should **block submit** until that check passes. A failed check **keeps** the file and marks it `Failed`. Malware still **deletes** the file.

You need **two** Tenant Settings rows, plus a `FileUploaded` event so the function is told about each upload.

#### Policy — `FileValidation` (Target **Shared**)

This category is not a secret. Add or update it on this page:

```json
{
  "DefaultMode": "Off",
  "Extensions": [ ".xlsx", ".xls" ],
  "Templates": {
    "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee": "RequirePassed"
  }
}
```

Replace the GUID with your form’s template Id (Template Manager / Diagnostics).

| Mode | What applicants experience |
|------|----------------------------|
| `Off` | Ignore validation (default). Upload status stays `—`. |
| `FailOnInvalid` | Submit is blocked only after the function reports the file as invalid. |
| `RequirePassed` | Eligible files must be validated successfully. **Pending** also blocks submit. |

`Extensions` is optional. Empty or omitted means every upload is eligible when mode is not `Off`. With `[".xlsx"]`, photos stay `NotRequired` and never block submit.

`RequirePassed` can leave people stuck if the function is down. Prefer `FailOnInvalid` until the function is reliable.

#### API key — `AuthProviders` (Target **Api** or **Shared**)

The function must call:

`POST /v1/integrations/files/{fileId}/validation-result`

with headers `X-Tenant-ID` (your tenant GUID) and `X-Api-Key` (the **raw** secret). Signing in as Admin does **not** authorise this call.

FlexForms stores only a **hash** of the key. Treat the raw key like a password: give it to the function configuration, never paste it into Tenant Settings.

1. Generate a raw key in PowerShell:

```powershell
[guid]::NewGuid().ToString("N")
```

Copy that value into the function’s `X-Api-Key` setting.

2. Hash the **same** string (Windows PowerShell 5.1):

```powershell
[BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash([Text.Encoding]::UTF8.GetBytes("paste-raw-key-here"))).Replace("-","").ToLower()
```

3. On Tenant Settings, add or update **`AuthProviders`**. Tick **Secret (encrypt at rest)**. Target **Api** or **Shared**. JSON:

```json
{
  "Providers": [
    {
      "Name": "file-validation",
      "Kind": "ApiKey",
      "IsServicePrincipal": true,
      "KeyHash": "<paste-the-hash-from-step-2>",
      "Roles": ["FileValidation"]
    }
  ]
}
```

Leave `"IsServicePrincipal": true`. If it is missing or `false`, the function gets **403** even with a correct key.

When you reopen the row later, `KeyHash` appears as `__REDACTED__`. Leave that sentinel unless you are rotating the key (see [14.4](#144-how-secrets-are-shown-and-saved)).

4. **Validate / diff**, then **Add setting** or **Update**. Select **Refresh settings**.

Do **not** put this key in `InternalServiceAuth`. That category is for a different machine login.

If `AuthProviders` already has other providers, **add** this object to the `Providers` array — do not replace the whole list unless you intend to.

#### Tell the function about uploads

Under **Event mappings**, bind **File uploaded** to the event your function already consumes (same pattern as [12.12 Triggers](#1212-triggers--when-the-api-actually-publishes)). The callback must **not** publish onto FlexForms Service Bus; it only HTTP-posts the result.

#### What applicants see

| Surface | Behaviour |
|---------|-----------|
| Upload Status column | Validation pending / Validated / Validation failed, followed by the function's `message` |
| Preview submit | Disabled when any blocking file remains; names and messages are listed |
| Banner and Notifications | Live update when the function posts a result |

The function's `message` can use **Markdown**: paragraphs, line breaks, `**bold**`, `*italics*`, `` `inline code` ``, bullet and numbered lists, and `https` links. It is rendered on the upload page, the preview submit check and the live banner. Raw HTML and headings are not shown, and the **Notifications** list page shows the message as plain text. Keep it under 1000 characters; longer messages are cut off.

Technical contract: [flexforms-api README — File validation](https://github.com/DFE-Digital/flexforms-api#file-validation-callback-tenant-integrations).

#### File validation checklist

- [ ] `FileValidation` Target **Shared**, mode set on the right template GUID
- [ ] `Extensions` matches the files you actually want checked
- [ ] Raw API key only in the function; **hash** in `AuthProviders`
- [ ] `IsServicePrincipal` is `true` and `Roles` includes `FileValidation`
- [ ] **Secret** ticked on `AuthProviders`; **Refresh settings** after save
- [ ] `FileUploaded` trigger publishes to the function
- [ ] Non-prod test: upload → pending → function → status + submit gate

### 14.8 Autocomplete search (FormEngine complex fields)

Search questions (trusts, academies, members of parliament, and similar) are **not** fully defined in the form template. The template only names a **config id**. The live URL, secrets, and most display options live in Tenant Settings category **`FormEngine`** (Target **Web**).

Applicants never talk to the third-party API. They type into FlexForms; FlexForms looks up the config for that id and calls the API on the server.

**Related:** [Form Template Designer Manual — complexField](Form-Template-Designer-Manual.md#810-complexfield--search-or-upload).

#### How the pieces fit together

```
Template field type "complexField"
  └── complexField.id  (e.g. TrustComplexField)

Tenant Settings  FormEngine  (Target Web)
  └── ComplexFields[]  matching that Id
        ├── ApiEndpoint
        ├── Auth  (ApiKey  or  ClientCredentials)
        └── optional DropdownDisplay / ConfirmationDisplay / SummaryDisplay
```

You **cannot** invent a new `complexField.id` in the template alone. Add the id here first (or ask platform), then reference it in Template Manager.

Tick **Secret (encrypt at rest)** on the `FormEngine` row whenever it contains an API key or client secret. After save, select **Refresh settings**. On later edits, leave `__REDACTED__` on `ApiKey` / `ClientSecret` unless you intend to rotate them (see [14.4](#144-how-secrets-are-shown-and-saved)).

#### Step by step — register a search field

1. Open **Admin → Tenant Admin → Tenant Settings**.
2. Find **FormEngine** with Target **Web**, or **Add a setting** with Category `FormEngine`, Target **Web**.
3. Put a `ComplexFields` array in the JSON (keep any existing entries; **add** a new object rather than deleting trusts/academies).
4. Tick **Secret**.
5. **Validate / diff**, then **Add setting** or **Update**.
6. **Refresh settings**.
7. In Template Manager, add a field with `"type": "complexField"` and `"complexField": { "id": "<same Id>" }`. Save a new version and preview.

#### Authentication type A — API key

Use this when the third-party API expects a static key in an `ApiKey` HTTP header (the Academies / Trusts pattern).

```json
{
  "ComplexFields": [
    {
      "Id": "TrustComplexField",
      "FieldType": "autocomplete",
      "ApiEndpoint": "https://example.test/v4/trusts?search={0}",
      "ApiKey": "your-api-key",
      "MinLength": 3,
      "Placeholder": "Start typing to search for Trusts...",
      "Label": "Trust"
    }
  ]
}
```

| Property | Required | What it does |
|----------|----------|----------------|
| `Id` | Yes | Must match `complexField.id` in the template. PascalCase, unique in this list. |
| `FieldType` | Yes for search | `autocomplete`. Use `upload` only for file-upload complex fields. |
| `ApiEndpoint` | Yes | HTTP GET URL. Put `{0}` where the user’s search text should go. If there is no `{0}`, FlexForms appends `?q=` (or `&q=` if a query string already exists). |
| `ApiKey` | For this auth type | Sent as header `ApiKey`. |
| `MinLength` | No | Characters before search runs (default `3`). |
| `SearchDelayMs` | No | Pause in milliseconds after the user stops typing before the search request is sent (default `400`). See [How the search box behaves](#how-the-search-box-behaves). |
| `Placeholder` | No | Grey text in the search box. |
| `AllowMultiple` | No | `true` to let the user pick more than one result. |
| `MaxSelections` | No | `0` means no limit when multiple is allowed. |
| `Label` | No | Default name in “Is this the right {label}?” and summary item labels. A question can replace it with `complexField.label` in Template Studio. Default `Item`. |

If one complex field has no `ApiKey`, FlexForms may reuse another field’s key in the same list, or `FormEngine:AcademiesApiKey`. Do not rely on that for a new API — set `ApiKey` on the field that needs it.

#### Authentication type B — OAuth2 client credentials (token)

Use this when the third-party API does **not** take an API key. FlexForms first POSTs to a token URL (`grant_type=client_credentials`), then calls your search URL with `Authorization: Bearer …`. Tokens are cached until just before they expire; a 401 retries once with a fresh token.

```json
{
  "ComplexFields": [
    {
      "Id": "MemberComplexField",
      "FieldType": "autocomplete",
      "ApiEndpoint": "https://members.example/search?q={0}",
      "AuthType": "ClientCredentials",
      "TokenEndpoint": "https://login.microsoftonline.com/{tenant-id}/oauth2/v2.0/token",
      "ClientId": "your-app-id",
      "ClientSecret": "your-client-secret",
      "Scope": "api://your-api/.default",
      "MinLength": 3,
      "Placeholder": "Start typing a name...",
      "Label": "Member"
    }
  ]
}
```

| Property | Required | What it does |
|----------|----------|----------------|
| `AuthType` | Recommended | `ClientCredentials`. If you omit it, FlexForms still uses client credentials when `TokenEndpoint`, `ClientId`, and `ClientSecret` are all set. Set `ApiKey` (the auth type) only when you must force the API-key header. |
| `TokenEndpoint` | Yes | Token URL. FlexForms POSTs `application/x-www-form-urlencoded` with `grant_type`, `client_id`, `client_secret`, and `scope` when present. |
| `ClientId` | Yes | Confidential client id. |
| `ClientSecret` | Yes | Confidential client secret. Always store this category as **Secret**. |
| `Scope` | Usually | Many Entra APIs need `api://{app-id}/.default`. Omit only if the token endpoint does not use scope. |

Do **not** put `ApiKey` on a client-credentials field. The two auth types are alternatives, not combined.

Certificate / managed-identity login for the search API is not supported here. If the provider only offers those, talk to the platform team.

#### Upload fields

An upload question also needs an entry in `ComplexFields`, with `FieldType` set to `upload`. No API settings are needed.

```json
{
  "ComplexFields": [
    {
      "Id": "UploadDocumentsComplexField",
      "FieldType": "upload",
      "AllowMultiple": true,
      "MaxSelections": 3
    }
  ]
}
```

| Property | Required | What it does |
|----------|----------|----------------|
| `Id` | Yes | Must match `complexField.id` in the template. |
| `FieldType` | Yes | `upload`. |
| `AllowMultiple` | Recommended | `true` so the task summary lists each uploaded file. It does not limit or allow uploads. |
| `MaxSelections` | No | The most files an applicant can upload to one question. `0` (the default) means no limit. |

When an applicant reaches the limit, the upload box is replaced with a message asking them to delete a file first. Uploads over the limit are rejected, and a page that somehow has too many files can't be saved. The limit applies to every question that uses this `Id`, so use a separate `Id` for questions that need a different limit.

#### Query URL tips

| Endpoint pattern | What FlexForms does |
|------------------|---------------------|
| `https://api.example/search?q={0}` | Replaces `{0}` with the encoded query. |
| `https://api.example/search/{0}` | Same, in the path. |
| `https://api.example/search` (no `{0}`) | Calls `https://api.example/search?q=…`. |
| Extra query flags | You may add them on the URL. `IncludeOnlyAcademies` is stripped before the HTTP call and used only for establishment filtering. |

The search response must be a JSON **array**, or an object with `data`, `results`, `items`, or `values` as an array.

#### How the search box behaves

FlexForms does not call the API on every keystroke. While the user types:

1. Nothing is sent until the box holds at least `MinLength` characters.
2. Each keystroke restarts a short timer (`SearchDelayMs`, default `400` ms). The request is sent only once the user pauses for that long, so typing `academy` quickly sends one search for `academy`, not separate searches for `aca`, `acad`, `acade`, and so on.
3. If the user types again while a search is still running, that search is cancelled and a new one starts after the pause.
4. Only the most recent search can fill the dropdown. A slow response for an older, shorter query is ignored, so it can never replace the results for what is currently in the box.
5. A small spinner appears inside the right edge of the search box while a request is in flight. Screen readers hear “Searching”.
6. Choosing a result, or deleting text below `MinLength`, cancels any pending search and hides the spinner.

Tuning `SearchDelayMs`:

| Value | Effect |
|-------|--------|
| `400` (default) | Good balance for most APIs |
| Higher (`600`–`1000`) | Fewer API calls; use for slow or rate-limited APIs. Results appear a little later after the user stops typing |
| Lower (`150`–`300`) | Feels more instant; more calls to the API |
| `0` | No pause. Searches still cancel each other, so results stay correct, but the API is called for nearly every keystroke |

```json
{
  "Id": "TrustComplexField",
  "FieldType": "autocomplete",
  "ApiEndpoint": "https://example.test/v4/trusts?search={0}",
  "ApiKey": "your-api-key",
  "MinLength": 3,
  "SearchDelayMs": 600,
  "Label": "Trust"
}
```

`SearchDelayMs` is set here only. It cannot be overridden in the template.

FlexForms copies string, number, and boolean properties from each result (and a nested `name` where present). Arrays such as `roles` are ignored. A display `name` is still set from the first of: `name`, `title`, `label`, `value`, `displayName`, `groupName`, `text`.

#### What appears in the dropdown and on check your answers

By default (no extra properties):

| Surface | Built-in behaviour |
|---------|---------------------|
| Dropdown row | The result `name`, plus UKPRN, code, and/or Companies House number when those properties exist |
| “Is this the right …?” after Search | Trusts/academies-style fields (`trustname`, UKPRN, postcode, and so on) depending on the config id |
| Check your answers | Bold **name**, then postcode, UKPRN, and Companies House number when present |

To change that **without code**, add display expressions. The template can override the same keys; if neither is set, the table above still applies.

**Expression syntax** (same in Tenant Settings and in the template):

- Concatenate JSON properties and quoted text: `displayName + " - " + constituencyName`
- Or placeholders: `{firstName} {lastName}`
- Property names must match the JSON from the API (`displayName`, `firstName`, `constituencyName`, …).
- Empty properties are skipped (you do not get a trailing ` - `).

Worked example — members search:

```json
{
  "Id": "MemberComplexField",
  "FieldType": "autocomplete",
  "ApiEndpoint": "https://members.example/search?q={0}",
  "AuthType": "ClientCredentials",
  "TokenEndpoint": "https://login.example/oauth2/v2.0/token",
  "ClientId": "...",
  "ClientSecret": "...",
  "Scope": "api://members/.default",
  "DropdownDisplay": "displayName + \" - \" + constituencyName",
  "ConfirmationDisplay": "firstName + \" \" + lastName + \"\\n\\n**Constituency:** \" + constituencyName",
  "SummaryDisplay": "displayName + \"\\n\" + constituencyName",
  "Label": "Member"
}
```

| Property | Where the user sees it |
|----------|------------------------|
| `DropdownDisplay` | Each row in the search list, and the text left in the box after they choose |
| `ConfirmationDisplay` | Fully replaces the inset on “Is this the right …?” (Markdown supported) |
| `SummaryDisplay` | Check your answers / task and collection summaries (Markdown supported). Independent of `ConfirmationDisplay` |

The **stored answer** is still the full JSON object (id, names, email, constituency, and so on), not only the label. Event mappings and email placeholders can still use `ComplexFieldProperty` with `nestedPath` such as `email` or `constituencyName`.

If both the template and this config set `DropdownDisplay` / `ConfirmationDisplay` / `SummaryDisplay`, **the template wins**.

#### Who can change this

| Role | Typical work |
|-------|----------------|
| **Tenant Admin** | Add or update `FormEngine` on **Web** (with platform-supplied URLs and secrets) |
| **SuperAdmin / platform** | Issue API keys or Entra app registrations; confirm the token URL and scope |
| **Template Manager** | Point a question at the `Id`; optional display expressions on `complexField` |

#### Autocomplete checklist

- [ ] `FormEngine` Target **Web**; **Secret** ticked if keys or secrets are present
- [ ] New object **added** to `ComplexFields` (existing Trust / Establishment / Upload ids kept)
- [ ] `Id` matches the template `complexField.id` exactly (case-insensitive, but keep PascalCase)
- [ ] `FieldType` is `autocomplete`
- [ ] `ApiEndpoint` reachable from the Web app (not only your laptop)
- [ ] Either `ApiKey` **or** `TokenEndpoint` + `ClientId` + `ClientSecret` (not a mix)
- [ ] **Refresh settings** after save
- [ ] Preview the form: type past `MinLength`, pick a result, check the dropdown label and check your answers
- [ ] If mapping emails or events, confirm nested property names on the stored JSON

#### Troubleshooting autocomplete

| What you see | Likely cause |
|--------------|----------------|
| Empty dropdown | Query shorter than `MinLength`; no `ApiEndpoint`; API returned an error; results had no `name` / `displayName` and no `DropdownDisplay` that resolved |
| HTTP 401 / 403 in Web logs | Wrong `ApiKey`, or token request failed (`TokenEndpoint` / `ClientId` / `ClientSecret` / `Scope`) |
| “No API endpoint configured” in logs | `Id` in the template does not match any `ComplexFields` entry after refresh |
| Dropdown shows a name but confirmation is blank | `ConfirmationDisplay` uses property names that are not on the stored object; omit it to use the built-in name layout |
| Summary ignores confirmation text | Set `SummaryDisplay` separately — `ConfirmationDisplay` is not used on summary pages |
| Old trust search still works, new search does not | You replaced the whole `ComplexFields` array instead of appending; restore the previous ids |
| Changes not visible | **Refresh settings**, then hard-refresh the form (or clear sessions/caches) |
| Results feel slow to appear after typing stops | `SearchDelayMs` is high, or the API itself is slow (spinner stays visible). Lower `SearchDelayMs` or check API response times |
| API rate-limited / too many calls | Raise `SearchDelayMs` (for example `800`) |
| Spinner never disappears | The API is not responding; check Web logs for timeouts on the `complexField` handler |

### 14.9 Reporting export (what is sent to reporting)

**Admin → Tenant Admin → Reporting export** decides which answers leave FlexForms for reporting (Prism). Answers that are not exported stay in FlexForms; reporting only sees the fields you allow.

**How a field's status is worked out**

1. **A decision on the field always wins.** *Exported* or *Not exported* applies whatever the defaults say.
2. **Fields nobody has decided about follow the default.** The template's own default if it has one, otherwise the tenant default. If neither is set, the built-in default is **Hold until approved**.

| Status on the page | Meaning |
|--------------------|---------|
| **Exported** | An admin allowed this field |
| **Not exported** | An admin denied this field |
| **Exported by default** | No decision; exported because the default is *Export automatically* |
| **Waiting for approval** | No decision; held back because the default is *Hold until approved* |

**Defaults**

| Default | Use it when |
|---------|-------------|
| **Hold until approved** (recommended) | You want to review every new field — including ones added in a new template version — before it reaches reporting |
| **Export automatically** | Your data protection agreement covers every answer in the form, including personal data. A reason is required and recorded |
| **Use the tenant default** (templates only) | The template should follow the tenant setting |

**Step by step**

1. Choose the **tenant default** and give a reason, then **Save tenant default**.
2. Pick a **template**. If the page says its fields are not known to reporting yet, publish the template or save an application against it, then come back.
3. Optionally set a **default for this template**.
4. Tick the fields to change, write a reason, then choose **Export selected fields** or **Do not export selected fields**.

Every change is recorded against your name with the reason, and starts a **refresh** of this tenant's reporting data. The banner shows progress; use **Check progress** to update it. Until the refresh finishes, reporting can still show the previous setting for some applications.

**Who can change this:** anyone who can open **Tenant Settings** (tenant Admin or SuperAdmin), for their own tenant only.

| What you see | Likely cause |
|--------------|----------------|
| “Reporting export is not set up in this environment” | The API has no Prism connection configured — ask the platform team |
| “FlexForms is not allowed to manage reporting export” | The API's identity is missing its Prism roles — ask the platform team |
| “These fields are not in the template” | The template changed since the page loaded; reload and try again |
| Refresh “did not finish” | Your change is saved; ask the platform team to run the reporting refresh again |

---

## 15. Applications (admin list)

**Admin → Applications → View applications**  
Page: `/admin/applications`  
**Admin and SuperAdmin only** (not Caseworker).

![Template selector and a card for one application](images/17-admin-applications.png)

Choose a **Template** to list every application for that form in this tenant, newest first. Each application is a card:

| On the card | What it does |
|-------------|--------------|
| **Reference** | The card title. |
| **Open** | Opens that application in a new tab. |
| **Delete** | Deletes the application, after you confirm. |
| **Application ID** | The identifier, for support. |
| **Date created** | When the application was created. |
| **Lead applicant** | Name and email of the person who currently owns it. |
| **Change lead applicant** | Asks for the new owner's email. |

**Change lead applicant** gives the new person the same access to that application as the person who created it, and removes the previous owner's access to that application only. Their access to other applications, and to the template, is left as it is.

- The new owner must already be in this tenant. If they are not, or the email is unknown, you see **That user was not found in this tenant.** The list stays on the page.
- If they cannot open this template, they are given read access to it. The success message says so. They are not given permission to edit the template.
- If they are already the lead applicant, nothing is changed.
- A deleted application shows **Deleted**. It cannot be opened or given a new lead applicant.

This is a catalogue for support. Caseworkers use the main **Applications** item in the header instead, which uses the same filters as the dashboard when filters are enabled.

---

## 16. What end users see

After you make a form live and grant access, a typical applicant gets:

| In the header | When |
|---------------|------|
| Service name (links to **Your {plural}**) | Always when signed in |
| **Forms** | Only if they have **more than one** live form they can access |
| **Notifications** | Always |
| **Log out** | Always |
| **Admin** | Not shown |
| **Applications** | Only with Caseworker-style `Application:Any:Read`, or Admin |

![Your applications dashboard with start new, table, and optional filters](images/18-end-user-dashboard.png)

On the dashboard they can **Start a new {singular}**, continue in-progress work, and open submitted items. Status text follows your custom labels. Extra columns follow the template `dashboard` section.

If they have exactly one live form, they may skip **Choose a form** and go straight to the dashboard.

Previewing a not-live form as an admin shows: **THIS IS A PREVIEW OF {template name}**.

---

## 17. System tools and caches

**Admin hub → System → Clear All Sessions & Caches**

Use this if people still see the old questions or dashboard headings after you publish a new template version. It clears **your own** session and the selected template's cached copy on every server. Other users' sessions are not touched, despite the button's name.

You may need to choose the form again afterwards (**Forms** or Admin → Open / Preview).

**Diagnostics** (when a template is selected) shows the active template name, id, version, cache key, and session tokens. The cache status describes only the server that answered your request. Useful when raising a support ticket; not needed day to day.

Template Manager’s success message also offers **Clear all caches** after a new version.

---

## 18. Things only a SuperAdmin can do

You will **not** see these as a tenant Admin (by design):

| Screen | Purpose |
|--------|---------|
| **New tenant** (`/admin/new-tenant`) | Create a tenant with its service name and the settings it needs to run, plus common pre-go-live settings (feature flags, file storage, sign-in clients, email and others), all prefilled from your tenant for you to edit. Outside Production the new tenant starts on Test Authentication with generated signing secrets. Templates, users, layout and other settings are added afterwards |
| **Platform tenants** (`/admin/platform-tenants`) | List every tenant on the platform |
| **Ledger** (`/ledger`) | Read-only monitoring dashboard for the whole platform: database health, applications created and submitted, members and admins, templates, file scans and configuration problems for every tenant. Each section loads on its own; use **Refresh** for the latest numbers (they are otherwise up to a minute old). Choose 24h, 7d, 30d or **Custom** for any range of up to 366 days. Select a tenant and use **Open … admin** to go to that tenant's Admin page in a new tab, already signed in as you with SuperAdmin access, whatever sign-in that tenant uses. The link works once, for about a minute; both tenants record it in their access audit. The session lasts up to 8 hours (less if you are idle); **Sign out** there ends only that tenant's session. The tenant panel also shows that tenant's **Reporting export (Prism)** settings. The **Platform health** tab shows the state of each service (API, Web, Prism, file scanner, ClamAV, Redis, Service Bus), messages waiting and dead-lettered on each Service Bus topic, recent exceptions with links to Application Insights, and recent setting changes across tenants with who made them. Tick **Update every minute** to keep it current. A section that says it is not set up or has no access needs a platform engineer to configure it |
| Assigning the **Admin** role in User Manager | Only SuperAdmins get Admin in the role dropdown |
| **Reveal a secret leaf in Production** | API `POST .../settings/reveal` with a reason (audited). The Tenant Settings page never shows Production secrets as plaintext, even for SuperAdmin. See [14.4](#144-how-secrets-are-shown-and-saved). |

If you need a second tenant administrator, ask a SuperAdmin to assign the Admin role.

Some settings are not in the Admin UI at all, even for SuperAdmins, because they are platform host configuration. For example, which events use the **transactional outbox** ([12.19](#1219-delivery-guarantees-transactional-outbox)) is changed by the platform team.

---

## 19. Troubleshooting

| What you see | What to try |
|--------------|-------------|
| No **Admin** link | You are not Admin, SuperAdmin, Template Manager, or User Manager. Ask a tenant Admin to grant a role. |
| Admin hub missing Users & Roles | You likely have Template Manager only. |
| Admin hub missing templates | You likely have User Manager only. |
| No **Contributor management** button | Expected unless you are Admin or SuperAdmin. `User:Any:Manage` is User Manager only. |
| “You do not have permission” on Platform tenants | Expected for tenant Admins. That button is SuperAdmin-only. |
| Saved a template version but users still see the old form | **Make live** if it is still Not live; **Clear All Sessions & Caches**; users may need to refresh or pick the form again. |
| Invalid JSON save with no explanation | You should now see an error summary and messages under JSON Schema. If not, hard-refresh the Template Manager page. |
| Banner or terminology not updating | Organisation settings: refresh the browser. Banner only shows when **Enabled** is ticked and **Message** is not empty. |
| User has a role but cannot open a form | User role needs **Forms** ticked, unless the role already grants application access (for example Caseworker). |
| Caseworker sees Applications in the nav but cannot list | They need `Application:Any:Read` (Create Caseworker role) and usually `ApplicationFiles:Any:Read` for files. They may also need template read for custom statuses. |
| Dashboard missing a custom column | Check `fieldId` matches the question, you have no more than three field columns, and you saved a new template version. Older applications can show blank cells. Lead applicant columns are optional and are not in the default set. |
| Change lead applicant says the user was not found | They must already be in this tenant. An unknown email shows the same message. |
| Wording changed in Organisation settings but one form is unchanged | That template has its own wording in Template Studio. Clear the template field to use the organisation setting again, then save a new version. |
| Grant to all users succeeded but the banner showed zeros | Fixed in a recent release; counts should match people actually updated. |
| Submit succeeded but reporting never received a message | See [12.18 Troubleshooting event mappings](#1218-troubleshooting-event-mappings). Check triggers, mapping, Service Bus topic/subscription, and API logs. |
| Confirmation email missing academy name / custom text | See [13.12 Troubleshooting email placeholders](#1312-troubleshooting-email-placeholders). Check Notify `((placeholder))` spelling, `EmailPlaceholderMappings` (Target Shared), and form `fieldId`. |
| Upload stays “Validation pending” / submit stays blocked | See [14.7](#147-file-validation-tenant-function). Check `FileValidation` mode, `FileUploaded` trigger, function `X-Api-Key` (raw) vs `AuthProviders` `KeyHash`, `IsServicePrincipal: true`, and **Refresh settings**. |
| Autocomplete search empty / 401 / wrong labels | See [14.8](#148-autocomplete-search-formengine-complex-fields). Check `FormEngine` Target **Web**, matching `Id`, **Refresh settings**, API key vs client credentials, and `DropdownDisplay` / `ConfirmationDisplay` / `SummaryDisplay`. |


---

## 20. Glossary

| Term | Plain meaning |
|------|----------------|
| **Application / reform plan / …** | One submitted or in-progress form. The on-screen word is configurable. |
| **Catalogue** | The templates that belong to this tenant (owned or mapped). |
| **Claim / grant** | A single permission assigned to a role or user. |
| **Contributor** | Someone invited onto a specific application, not necessarily a tenant user with their own forms. What they can do on that application is chosen by the lead applicant when they are invited. |
| **Live** | Visible to end users who have access. |
| **JSON** | Structured text made of labelled facts (keys and values). Templates and some tenant settings are stored this way. See [JSON in plain English](Form-Template-Designer-Manual.md#11-json-in-plain-english). |
| **Schema / JSON schema** | The template document Template Manager saves as a version. |
| **Target (Shared / Api / Web)** | Which app a Tenant Settings category applies to. |
| **Tenant** | One organisation’s isolated environment. |
| **Template** | The form definition, including versions. |
| **Azure Service Bus (ASB)** | Cloud post office: FlexForms **sends** messages; other apps **read** them from a subscription. |
| **Event kind** | **Typed** (platform C# contract) or **Schema** (tenant JSON envelope). |
| **Event type** | Name on the message (`TransferApplicationSubmittedEvent`, `LsrpPlanSubmitted`, …). |
| **Field mapping** | JSON that copies form answers / metadata onto event properties. Does not publish until a trigger exists. |
| **mappingId** | Label shared by mapping JSON and the trigger. Runtime still loads by template + event type. |
| **Schema event** | Tenant-defined event: type name, `topicName`, JSON Schema. Published as `SchemaEventEnvelope`. |
| **Subscription** | Named inbox on a topic. Each consumer app needs its own. |
| **Topic** | Named pile of messages in Service Bus. Typed names come from CoreLibs; schema names are yours. |
| **Trigger** | `ApplicationSubmitted` or `FileUploaded` plus event kind, event type, and mapping id. |
| **Transactional outbox** | Platform option that stores an event in the database before sending it, so it is never lost during a Service Bus outage. It may occasionally deliver a duplicate. See [12.19](#1219-delivery-guarantees-transactional-outbox). |
| **Duplicate detection** | Service Bus topic option that discards a message with a `MessageId` it has already seen within a time window. Set when the topic is created. |
| **MessageId** | Unique id on every Service Bus message. Stays the same if a message is resent, so consumers can spot duplicates. |
| **Typed event** | A platform-defined Service Bus contract. Opposite of a tenant **schema event**. |
| **GOV.UK Notify** | Government email service. FlexForms sends a template ID plus personalisation; Notify builds the email body. |
| **Personalisation / placeholder** | A named value Notify inserts into `((Name))` in the template. Baseline keys are always sent; extras come from `EmailPlaceholderMappings`. |
| **EmailPlaceholderMappings** | TenantConfig category that maps form field Ids (and metadata) onto Notify personalisation keys. |
| **FileValidation** | Optional tenant-function check of uploads (not virus scanning). Modes: Off, FailOnInvalid, RequirePassed. |
| **AuthProviders** | TenantConfig for machine API keys / mTLS. File-validation stores a SHA-256 `KeyHash`, never the raw key. |
| **FormEngine** | Tenant Settings (Target **Web**) that register search/upload complex fields: `ApiEndpoint`, `ApiKey` or client-credentials token settings, optional display expressions. |
| **complexField id** | The template’s `complexField.id`. Must match a `ComplexFields` `Id`. Does not contain URLs or secrets. |
| **DropdownDisplay / ConfirmationDisplay / SummaryDisplay** | Optional expressions for search rows, confirmation inset, and summary text (Markdown). Template values override FormEngine. |

---

*This manual describes the Admin UI as implemented in FlexForms web. Platform SuperAdmin tools (new tenant, platform tenants) are mentioned only so tenant Admins know they are out of scope.*
