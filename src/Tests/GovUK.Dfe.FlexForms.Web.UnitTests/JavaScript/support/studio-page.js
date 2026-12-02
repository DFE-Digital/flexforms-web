// Template Studio in jsdom: the editor markup from Pages/Admin/TemplateStudio.cshtml, with the real
// template-document.js and template-studio.js loaded into it. Tests drive it the way a person does in a browser.
'use strict';

const fs = require('node:fs');
const { openPage, settle, waitFor, normalise, webFile } = require('./page');

const PAGE = webFile('Pages', 'Admin', 'TemplateStudio.cshtml');

// The editor from TemplateStudio.cshtml, without its Razor. template-studio.test.js checks every id here is still on the page.
const EDITOR = `
<div id="template-studio" hidden>
    <p class="govuk-body" id="tpl-status" role="status">No unsaved changes</p>
    <div class="govuk-button-group">
        <button type="button" class="govuk-button govuk-button--secondary" id="tpl-undo" disabled aria-disabled="true">Undo</button>
        <button type="button" class="govuk-button govuk-button--secondary" id="tpl-redo" disabled aria-disabled="true">Redo</button>
        <button type="button" class="govuk-button govuk-button--secondary" id="tpl-check-button">Check for problems</button>
        <button type="button" class="govuk-button govuk-button--secondary" id="tpl-preview-button">Preview task</button>
        <a href="#tpl-save" class="govuk-button" id="tpl-go-to-save">Save new version</a>
    </div>
    <div id="tpl-problems" tabindex="-1"></div>
    <div class="govuk-tabs" data-module="govuk-tabs" id="template-studio-tabs">
        <h2 class="govuk-tabs__title">Template Studio</h2>
        <ul class="govuk-tabs__list">
            <li class="govuk-tabs__list-item govuk-tabs__list-item--selected"><a class="govuk-tabs__tab" href="#tpl-panel-design">Design</a></li>
            <li class="govuk-tabs__list-item"><a class="govuk-tabs__tab" href="#tpl-panel-rules">Rules</a></li>
            <li class="govuk-tabs__list-item"><a class="govuk-tabs__tab" href="#tpl-panel-json">JSON (advanced)</a></li>
        </ul>
        <div class="govuk-tabs__panel" id="tpl-panel-design">
            <div class="govuk-grid-row">
                <nav class="govuk-grid-column-one-third" id="tpl-tree" aria-label="Template structure"></nav>
                <div class="govuk-grid-column-two-thirds" id="tpl-inspector"></div>
            </div>
        </div>
        <div class="govuk-tabs__panel govuk-tabs__panel--hidden" id="tpl-panel-rules"><div id="tpl-rules"></div></div>
        <div class="govuk-tabs__panel govuk-tabs__panel--hidden" id="tpl-panel-json">
            <div class="govuk-form-group" id="tpl-json-group">
                <label class="govuk-label govuk-label--m" for="tpl-json">Template JSON</label>
                <div class="govuk-hint" id="tpl-json-hint"></div>
                <p class="govuk-error-message" id="tpl-json-error" hidden></p>
                <textarea class="govuk-textarea" id="tpl-json" rows="30" spellcheck="false"></textarea>
            </div>
            <button type="button" class="govuk-button govuk-button--secondary" id="tpl-json-format">Format JSON</button>
        </div>
    </div>
    <h2 class="govuk-heading-l" id="tpl-save" tabindex="-1">Save a new version</h2>
    <form method="post" action="/admin/template-studio?handler=Save" id="tpl-save-form">
        <input name="__RequestVerificationToken" type="hidden" value="token" />
        <input type="hidden" name="NewSchema" id="NewSchema" />
        <div id="tpl-mapping-warnings"></div>
        <input class="govuk-input" id="NewVersion" name="NewVersion" type="text" value="1.0.1" />
        <button type="submit" class="govuk-button" id="tpl-save-button">Save new version</button>
    </form>
    <form method="post" action="/admin/template-studio-preview" target="_blank" id="tpl-preview-form" hidden>
        <input type="hidden" name="Schema" id="tpl-preview-schema" />
        <input type="hidden" name="TaskId" id="tpl-preview-task" />
    </form>
</div>
<form method="post" action="/admin/template-studio?handler=GrantToAllUsers" id="grant-template-to-all-users-form"></form>`;

const VALIDATE_URL = '/admin/template-studio?handler=Validate';

/** The ids the copied editor gives elements. */
function editorIds() {
    return [...EDITOR.matchAll(/\sid="([^"]+)"/g)].map((match) => match[1]);
}

/** The Razor page the editor was copied from. */
function pageSource() {
    return fs.readFileSync(PAGE, 'utf8');
}

/**
 * Opens Template Studio on <schema>. <options> sets what the page model would serialise: the stored version the
 * copy started from (baseline), how many applications use the template, event mappings, and a fetch stub.
 */
function openStudio(schema, options = {}) {
    const json = JSON.stringify(schema);
    const data = {
        templateId: schema.templateId,
        templateName: schema.templateName,
        versionNumber: '1.0.0',
        schemaJson: json,
        baselineSchemaJson: options.baseline === undefined ? json : options.baseline && JSON.stringify(options.baseline),
        applicationCount: options.applicationCount === undefined ? 0 : options.applicationCount,
        isStarter: !!options.isStarter,
        eventMappings: options.eventMappings || [],
        contributorRoles: [],
        canChooseContributorRole: true,
        organisationTerminologySingular: 'organisation',
        validateUrl: VALIDATE_URL,
        complexFields: []
    };

    const body = `${EDITOR}
<script type="application/json" id="template-studio-data">${JSON.stringify(data).replace(/</g, '\\u003c')}</script>`;
    const page = openPage(body, ['template-studio/template-document.js', 'template-studio/template-studio.js'], {
        url: 'https://alpha.integration.test/admin/template-studio',
        fetch: options.fetch,
        beforeScripts: installTabs
    });
    return new StudioPage(page);
}

// GOV.UK Tabs, as far as Template Studio relies on it: a tab click shows that tab's panel and hides the others,
// unless something stopped the click first. The tablist role stops the script showing every panel without it.
function installTabs(window) {
    const tabs = window.document.getElementById('template-studio-tabs');
    tabs.querySelector('.govuk-tabs__list').setAttribute('role', 'tablist');
    tabs.querySelectorAll('.govuk-tabs__tab').forEach((tab) => {
        tab.setAttribute('role', 'tab');
        tab.addEventListener('click', (event) => {
            event.preventDefault();
            const id = tab.getAttribute('href').slice(1);
            tabs.querySelectorAll('.govuk-tabs__panel').forEach((panel) => {
                panel.classList.toggle('govuk-tabs__panel--hidden', panel.id !== id);
            });
        });
    });
}

class StudioPage {
    constructor(page) {
        this.window = page.window;
        this.document = page.document;
        this.scriptErrors = page.scriptErrors;
        this.requests = page.requests;
    }

    close() {
        this.window.close();
    }

    byId(id) {
        const element = this.document.getElementById(id);
        if (!element) throw new Error(`No element #${id}`);
        return element;
    }

    text(id) {
        return normalise(this.byId(id).textContent);
    }

    status() {
        return this.text('tpl-status');
    }

    /** Waits for promises and timers the page started, such as a fetch and what it renders. */
    async settle() {
        await settle(this.window);
    }

    /** Waits, up to a second, for <predicate> to hold, as a browser test waits for a button to be enabled. */
    async waitFor(predicate, what) {
        await waitFor(this.window, predicate, what);
    }

    /** Presses a key with focus on <target> (the page itself unless given), for example ('z', { ctrlKey: true }). */
    press(key, modifiers = {}, target = this.document.body) {
        target.dispatchEvent(new this.window.KeyboardEvent('keydown', { key, bubbles: true, cancelable: true, ...modifiers }));
    }

    click(target) {
        const element = typeof target === 'string' ? this.byId(target) : target;
        element.click();
    }

    button(name, scope) {
        const root = scope ? this.byId(scope) : this.document;
        const button = [...root.querySelectorAll('button, a.govuk-button')].find((element) => normalise(element.textContent) === name);
        if (!button) throw new Error(`No button "${name}"`);
        return button;
    }

    /** A link by the name a screen reader would read, visually hidden text included. */
    link(name, scope) {
        return this.links(scope).find((element) => normalise(element.textContent) === name) || null;
    }

    links(scope) {
        const root = scope ? this.byId(scope) : this.document;
        return [...root.querySelectorAll('a')];
    }

    /** Follows a link in the structure by its name, for example "Edit page Notes" or a question's label. */
    selectInStructure(name) {
        const link = this.link(name, 'tpl-tree');
        if (!link) throw new Error(`No "${name}" in the structure: ${this.links('tpl-tree').map((a) => normalise(a.textContent)).join(' | ')}`);
        link.click();
    }

    inStructure(name) {
        return !!this.link(name, 'tpl-tree');
    }

    selected() {
        return this.text('tpl-inspector-title');
    }

    /** Chooses an option by its label or its value, and fires change as a browser does. */
    choose(id, labelOrValue) {
        const select = this.byId(id);
        const option = [...select.options].find((item) => normalise(item.textContent) === labelOrValue || item.value === labelOrValue);
        if (!option) throw new Error(`#${id} has no option "${labelOrValue}": ${[...select.options].map((item) => normalise(item.textContent)).join(' | ')}`);
        select.value = option.value;
        select.dispatchEvent(new this.window.Event('input', { bubbles: true }));
        select.dispatchEvent(new this.window.Event('change', { bubbles: true }));
    }

    /** Types into a text box, firing input and then change, as leaving the box does. */
    fill(id, text) {
        const input = this.byId(id);
        input.focus();
        input.value = text;
        input.dispatchEvent(new this.window.Event('input', { bubbles: true }));
        input.dispatchEvent(new this.window.Event('change', { bubbles: true }));
    }

    /** Ticks the radio or checkbox labelled <label> inside <scope>. */
    tick(label, scope) {
        const root = scope ? this.byId(scope) : this.document;
        const input = [...root.querySelectorAll('input[type=radio], input[type=checkbox]')]
            .find((item) => normalise(root.querySelector(`label[for="${item.id}"]`)?.textContent) === label);
        if (!input) throw new Error(`No option labelled "${label}"`);
        input.click();
    }

    /** Opens a tab and waits for the panel it shows to be drawn. */
    async openTab(name) {
        const tab = [...this.document.querySelectorAll('#template-studio-tabs .govuk-tabs__tab')]
            .find((element) => normalise(element.textContent) === name);
        if (!tab) throw new Error(`No tab "${name}"`);
        tab.click();
        await this.settle();
    }

    shownTab() {
        const panel = [...this.document.querySelectorAll('#template-studio-tabs .govuk-tabs__panel')]
            .find((element) => !element.classList.contains('govuk-tabs__panel--hidden'));
        return panel ? panel.id : null;
    }

    /** The template as it would be saved now. */
    async savedJson() {
        await this.openTab('JSON (advanced)');
        return JSON.parse(this.byId('tpl-json').value);
    }
}

module.exports = { openStudio, editorIds, pageSource, normalise, VALIDATE_URL };
