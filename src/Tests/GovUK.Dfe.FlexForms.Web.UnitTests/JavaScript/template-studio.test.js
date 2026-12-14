// Template Studio in jsdom, driven as a person would drive it in a browser. Run with: node --test
// WebScriptTests runs every *.test.js here as part of dotnet test.
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const { openStudio, editorIds, pageSource, normalise, VALIDATE_URL } = require('./support/studio-page');
const { studioTemplate } = require('./support/studio-template');

function open(options, schema) {
    const studio = openStudio(schema || studioTemplate(), options);
    test.after(() => studio.close());
    return studio;
}

function noScriptErrors(studio) {
    assert.deepEqual(studio.scriptErrors.map((error) => error.message), []);
}

function ok(body) {
    return Promise.resolve({ ok: true, status: 200, json: () => Promise.resolve(body) });
}

function addReferenceQuestion(studio) {
    studio.selectInStructure('Edit page Notes');
    studio.choose('tpl-new-field-type', 'Short answer');
    studio.fill('tpl-new-field-label', 'Reference number');
    studio.click('tpl-new-field-button');
    assert.equal(studio.selected(), 'Reference number');
}

function decodeSchema(encoded) {
    assert.match(encoded, /^b64:/);
    return JSON.parse(Buffer.from(encoded.slice(4), 'base64').toString('utf8'));
}

test('the copied editor still matches TemplateStudio.cshtml', async () => {
    const page = pageSource();
    const missing = editorIds().filter((id) => !page.includes(`id="${id}"`) && !page.includes(`asp-for="${id}"`));
    assert.deepEqual(missing, [], 'support/studio-page.js gives these ids to elements the page no longer has');
});

test.describe('opening and checking a template', () => {
    test('opens with no unsaved changes and the structure listed', async () => {
        const studio = open();

        assert.equal(studio.byId('template-studio').hidden, false);
        assert.equal(studio.status(), 'No unsaved changes');
        for (const name of ['Edit section Studio section', 'Edit task Studio details', 'Edit page Trust name', 'Edit repeatable list Contacts', 'Contact name']) {
            assert.ok(studio.inStructure(name), `${name} is not in the structure`);
        }
        noScriptErrors(studio);
    });

    test('check for problems sends the template to the check, and says when it finds none', async () => {
        const studio = open({ fetch: () => ok({ isValid: true, errors: [] }) });

        studio.click('tpl-check-button');
        await studio.settle();

        assert.equal(studio.requests.length, 1);
        const [request] = studio.requests;
        assert.equal(request.url, VALIDATE_URL);
        assert.equal(request.init.method, 'POST');
        assert.equal(request.init.headers['Content-Type'], 'application/json');
        assert.deepEqual(decodeSchema(JSON.parse(request.init.body).schema), studioTemplate());
        assert.match(studio.text('tpl-problems'), /No problems found\. This template can be saved\./);
        assert.equal(studio.byId('tpl-check-button').disabled, false);
        noScriptErrors(studio);
    });

    test('lists the problems the check finds, and each one opens the thing it names', async () => {
        const studio = open({ fetch: () => ok({ isValid: false, errors: ["Field 'trustName' on page 'trust-name' has no label"] }) });

        studio.click('tpl-check-button');
        await studio.settle();

        assert.match(studio.text('tpl-problems'), /There is a problem/);
        studio.link("Field 'trustName' on page 'trust-name' has no label", 'tpl-problems').click();
        assert.equal(studio.selected(), 'Trust name');
        assert.equal(studio.shownTab(), 'tpl-panel-design');
    });

    test("says the check didn't run when it can't reach the server", async () => {
        const studio = open({ fetch: () => Promise.resolve({ ok: false, status: 500 }) });

        studio.click('tpl-check-button');
        await studio.settle();

        assert.match(studio.text('tpl-problems'), /The check didn't run/);
        assert.match(studio.text('tpl-problems'), /Saving runs the same check/);
    });
});

test.describe('undo and redo', () => {
    test('undo takes a change back and redo puts it back', async () => {
        const studio = open();
        addReferenceQuestion(studio);
        assert.match(studio.status(), /^Unsaved changes/);

        await studio.waitFor(() => !studio.byId('tpl-undo').disabled, 'Undo to be enabled');
        studio.click('tpl-undo');
        assert.equal(studio.inStructure('Reference number'), false);
        assert.equal(studio.status(), 'No unsaved changes');
        assert.equal(studio.byId('tpl-redo').disabled, false);

        studio.click('tpl-redo');
        assert.ok(studio.inStructure('Reference number'));
        assert.match(studio.status(), /^Unsaved changes/);
        noScriptErrors(studio);
    });

    test('Ctrl+Z and Ctrl+Y work straight away, but leave a text box to its own undo', async () => {
        const studio = open();
        addReferenceQuestion(studio);

        studio.press('z', { ctrlKey: true }, studio.document.querySelector('#tpl-inspector input[type=text]'));
        assert.ok(studio.inStructure('Reference number'), 'Ctrl+Z in a text box undid a change to the template');

        studio.press('z', { ctrlKey: true }, studio.byId('tpl-inspector-title'));
        assert.equal(studio.inStructure('Reference number'), false);
        studio.press('y', { ctrlKey: true });
        assert.ok(studio.inStructure('Reference number'));
        studio.press('z', { metaKey: true, shiftKey: false });
        assert.equal(studio.inStructure('Reference number'), false);
        studio.press('z', { metaKey: true, shiftKey: true });
        assert.ok(studio.inStructure('Reference number'));
    });

    test('a new change after undo can no longer be redone over', async () => {
        const studio = open();
        addReferenceQuestion(studio);
        studio.press('z', { ctrlKey: true });
        assert.equal(studio.byId('tpl-redo').disabled, false);

        studio.selectInStructure('Edit page Notes');
        studio.choose('tpl-new-field-type', 'Short answer');
        studio.fill('tpl-new-field-label', 'Case officer');
        studio.click('tpl-new-field-button');
        studio.press('z', { ctrlKey: true });
        studio.press('y', { ctrlKey: true });

        assert.ok(studio.inStructure('Case officer'));
        assert.equal(studio.inStructure('Reference number'), false);
        assert.equal(studio.byId('tpl-redo').disabled, true);
    });
});

test.describe('the rule builder', () => {
    async function startRule(studio) {
        await studio.openTab('Rules');
        studio.click(studio.button('Add a rule', 'tpl-rules'));
        assert.equal(studio.text('tpl-rule-heading'), 'Add a rule');
    }

    function errorSummary(studio) {
        const summary = studio.byId('tpl-rules').querySelector('.govuk-error-summary');
        return summary ? [...summary.querySelectorAll('li a')].map((link) => ({ text: normalise(link.textContent), href: link.getAttribute('href') })) : [];
    }

    test('saves a rule with two conditions that must all be met, showing a page', async () => {
        const studio = open();
        await startRule(studio);

        studio.fill('tpl-rule-name', 'Ask for the trust name');
        studio.choose('tpl-rule-trigger-0', 'hasTrust');
        studio.choose('tpl-rule-comparison-0', 'is');
        studio.choose('tpl-rule-value-0', 'yes');
        studio.click('tpl-rule-add-condition');
        assert.match(studio.text('tpl-rules'), /Condition 2/);
        studio.choose('tpl-rule-trigger-1', 'hasTrust');
        studio.choose('tpl-rule-comparison-1', 'has been given');
        studio.tick('All of them', 'tpl-rules');
        studio.tick('Trust name', 'tpl-rules');
        studio.click('tpl-rule-save');

        assert.deepEqual(errorSummary(studio), []);
        const card = [...studio.byId('tpl-rules').querySelectorAll('.govuk-summary-card')]
            .find((element) => normalise(element.querySelector('h2, h3')?.textContent) === 'Ask for the trust name');
        assert.ok(card, 'No card for the rule');
        assert.match(studio.status(), /^Unsaved changes/);

        // The builder saves the show rule and its opposite, which skips the page when any condition isn't met.
        // TemplateStudioPreviewModelTests runs the preview on the same file, so the two can't drift apart.
        assert.deepEqual((await studio.savedJson()).conditionalLogic, require('./fixtures/rule-builder-show-trust-name.json'));
        noScriptErrors(studio);
    });

    test("says what's missing before it saves an empty rule, with links to each control", async () => {
        const studio = open();
        await startRule(studio);

        studio.click('tpl-rule-save');

        assert.deepEqual(errorSummary(studio), [
            { text: 'Choose the question for condition 1', href: '#tpl-rule-trigger-0' },
            { text: 'Choose at least one page or question to show', href: '#tpl-rule-pages-0' }
        ]);
        assert.deepEqual((await studio.savedJson()).conditionalLogic, []);
    });

    test('asks for an answer to compare with: a choice for options, text otherwise', async () => {
        const studio = open();
        await startRule(studio);
        studio.choose('tpl-rule-trigger-0', 'hasTrust');
        studio.choose('tpl-rule-comparison-0', 'is');
        studio.tick('Trust name', 'tpl-rules');
        studio.click('tpl-rule-save');
        assert.deepEqual(errorSummary(studio).map((error) => error.text), ['Choose an answer']);

        studio.choose('tpl-rule-trigger-0', 'trustName');
        studio.choose('tpl-rule-comparison-0', 'is');
        studio.click('tpl-rule-save');
        assert.deepEqual(errorSummary(studio).map((error) => error.text), ['Enter an answer']);

        studio.choose('tpl-rule-trigger-0', 'hasTrust');
        studio.choose('tpl-rule-comparison-0', 'is one of');
        studio.click('tpl-rule-save');
        assert.deepEqual(errorSummary(studio).map((error) => error.text), ['Choose at least one answer']);
    });

    test('a rule that fills in or clears answers needs the questions it changes', async () => {
        const studio = open();
        await startRule(studio);
        studio.choose('tpl-rule-trigger-0', 'hasTrust');
        studio.choose('tpl-rule-comparison-0', 'has been given');

        studio.tick('Fill in an answer', 'tpl-rules');
        studio.click('tpl-rule-save');
        assert.deepEqual(errorSummary(studio).map((error) => error.text), ['Choose the question to fill in']);

        studio.choose('tpl-rule-set-field', 'trustName');
        studio.click('tpl-rule-save');
        assert.deepEqual(errorSummary(studio).map((error) => error.text), ['Enter the answer to fill in']);

        studio.tick('Clear answers', 'tpl-rules');
        studio.click('tpl-rule-save');
        assert.deepEqual(errorSummary(studio).map((error) => error.text), ['Choose at least one question to clear']);
    });
});

test.describe('the JSON tab', () => {
    // Two rules written by hand, as older templates have them: one skips the page unless the answer is yes, one shows it.
    function withHandWrittenRules(template) {
        const rule = (id, name, priority, operator, action) => ({
            id, name, priority, enabled: true,
            conditionGroup: { logicalOperator: 'AND', conditions: [{ triggerField: 'hasTrust', operator, value: 'yes', dataType: 'string' }] },
            affectedElements: [{ elementId: 'trust-name', elementType: 'page', action }]
        });
        template.conditionalLogic = [
            rule('hide-trust-name-unless-yes', 'Hide the trust name page', 60, 'notEquals', 'skip'),
            rule('show-trust-name-for-yes', 'Show the trust name page', 61, 'equals', 'show')
        ];
        return template;
    }

    test('a rule added in the JSON appears on the Rules tab and can be changed with the rule builder', async () => {
        const studio = open();
        await studio.openTab('JSON (advanced)');
        studio.fill('tpl-json', JSON.stringify(withHandWrittenRules(JSON.parse(studio.byId('tpl-json').value))));

        await studio.openTab('Rules');

        assert.equal(studio.shownTab(), 'tpl-panel-rules');
        assert.ok(studio.link('Change Show the trust name page', 'tpl-rules'), `No change link: ${studio.text('tpl-rules')}`);
        assert.match(studio.status(), /^Unsaved changes/);

        studio.link('Change Show the trust name page', 'tpl-rules').click();
        assert.equal(studio.text('tpl-rule-heading'), 'Change rule');
        assert.equal(studio.byId('tpl-rule-trigger-0').value, 'hasTrust');
        noScriptErrors(studio);
    });

    test("JSON that can't be read keeps you on the tab and says why, until it is fixed", async () => {
        const studio = open();
        await studio.openTab('JSON (advanced)');
        const good = studio.byId('tpl-json').value;

        studio.byId('tpl-json').value = '{ "taskGroups": [';
        studio.byId('tpl-json').dispatchEvent(new studio.window.Event('input', { bubbles: true }));
        await studio.openTab('Design');

        assert.equal(studio.shownTab(), 'tpl-panel-json');
        assert.equal(studio.byId('tpl-json-error').hidden, false);
        assert.notEqual(studio.text('tpl-json-error'), '');

        studio.fill('tpl-json', good.replace('"Notes"', '"Further notes"'));
        await studio.openTab('Design');
        assert.equal(studio.shownTab(), 'tpl-panel-design');
        assert.ok(studio.inStructure('Edit page Further notes'));
    });
});

test.describe('details on the task list', () => {
    function startAddingDetail(studio) {
        studio.selectInStructure('Studio template');
        if (studio.document.getElementById('tpl-metadata-customise')) studio.click('tpl-metadata-customise');
        studio.click('tpl-add-detail');
    }

    test("groups a repeatable list's questions under the list, and doesn't offer the whole list", async () => {
        const studio = open();
        startAddingDetail(studio);

        const choices = studio.byId('tpl-detail-field');
        const group = [...choices.querySelectorAll('optgroup')].find((element) => element.label === 'Studio contacts: Contacts (repeatable list)');
        assert.ok(group, `No group for the list: ${[...choices.querySelectorAll('optgroup')].map((element) => element.label).join(' | ')}`);
        assert.deepEqual([...group.querySelectorAll('option')].map((option) => option.value), ['contactName']);
        assert.equal(choices.querySelector('option[value="contacts"]'), null);

        const details = [...choices.querySelectorAll('optgroup')].find((element) => element.label === 'Studio details');
        assert.deepEqual([...details.querySelectorAll('option')].map((option) => option.value), ['hasTrust', 'trustName', 'notes']);
    });

    test('a detail that already shows a whole list says to choose a question in it', async () => {
        const template = studioTemplate();
        template.applicationMetaData = { items: [{ label: 'Contacts', fieldId: 'contacts', order: 10 }] };
        const studio = open({}, template);

        studio.selectInStructure('Studio template');

        assert.match(studio.text('tpl-inspector'), /The whole list "Contacts": choose a question in it/);
    });
});

test.describe('dashboard columns', () => {
    async function answerColumns(studio) {
        return (await studio.savedJson()).dashboard.columns.filter((column) => column.type === 'field');
    }

    test('adds selected repeatable-list answers on Done and keeps single-answer columns working', async () => {
        const template = studioTemplate();
        template.dashboard = { columns: [{ type: 'system', id: 'reference', order: 10 }] };
        template.taskGroups[0].tasks[1].summary.flows[0].pages[0].fields.push({
            fieldId: 'contactEmail', type: 'text', order: 2, label: { value: 'Contact email' }
        });
        const studio = open({}, template);
        studio.selectInStructure('Studio template');
        studio.click('tpl-add-column');

        const answerChoices = studio.byId('tpl-column-field');
        const listGroup = [...answerChoices.querySelectorAll('optgroup')]
            .find((group) => group.label === 'Studio contacts: Contacts (repeatable list)');
        assert.ok(listGroup, 'The repeatable-list choices are not grouped by list');
        assert.deepEqual([...listGroup.querySelectorAll('option')].map((option) => option.value), [
            'contactName', 'contactEmail', 'collection:contacts'
        ]);
        assert.equal(listGroup.querySelector('option[value="hasTrust"]'), null);

        studio.click('column-done');
        assert.match(studio.text('tpl-inspector'), /Choose an answer\./);
        assert.doesNotMatch(studio.text('tpl-inspector'), /Change column 6/);

        studio.choose('tpl-column-field', 'Select multiple');
        assert.deepEqual(
            [...studio.byId('tpl-inspector').querySelectorAll('input[name="tpl-column-collection-fields"]')]
                .map((input) => input.value),
            ['contactName', 'contactEmail']);
        studio.button('Done', 'tpl-inspector').click();
        assert.match(studio.text('tpl-inspector'), /Select at least one answer from this list\./);

        studio.tick('Contact name (contactName)', 'tpl-inspector');
        studio.tick('Contact email (contactEmail)', 'tpl-inspector');
        studio.fill('tpl-column-header', 'Contact details');
        studio.click('column-done');

        let dashboardColumns = await answerColumns(studio);
        assert.equal(dashboardColumns.length, 1);
        assert.equal(dashboardColumns[0].fieldId, 'contacts');
        assert.deepEqual(dashboardColumns[0].collectionFields, ['contactName', 'contactEmail']);
        assert.equal(dashboardColumns[0].header, 'Contact details');

        await studio.openTab('Design');
        studio.click('tpl-add-column');
        studio.choose('tpl-column-field', 'Trust name (trustName)');
        studio.click('column-done');
        dashboardColumns = await answerColumns(studio);
        assert.equal(dashboardColumns.length, 2);
        assert.equal(dashboardColumns[1].fieldId, 'trustName');
        assert.equal(Object.hasOwn(dashboardColumns[1], 'collectionFields'), false);
        noScriptErrors(studio);
    });

    test('does not commit an invalid edit to an existing column', async () => {
        const template = studioTemplate();
        template.dashboard = { columns: [{ type: 'field', fieldId: 'trustName', header: 'Trust name', order: 10 }] };
        const studio = open({}, template);
        studio.selectInStructure('Studio template');
        studio.link('Change column 1', 'tpl-inspector').click();
        studio.choose('tpl-column-field', 'Choose an answer');
        studio.button('Done', 'tpl-inspector').click();

        assert.match(studio.text('tpl-inspector'), /Choose an answer\./);
        assert.deepEqual((await studio.savedJson()).dashboard.columns, [
            { type: 'field', fieldId: 'trustName', header: 'Trust name', order: 10 }
        ]);
    });
});

test.describe('deleting a question', () => {
    function startDeleting(studio, question) {
        studio.selectInStructure(question);
        studio.click('tpl-delete');
        return studio.text('tpl-delete-confirm');
    }

    test('warns that a question applications have answered will be retired, and cancelling keeps it', async () => {
        const studio = open({ applicationCount: 3 });

        const warning = startDeleting(studio, 'Trust name');

        assert.match(warning, /Applications already have answers to this question\. Deleting retires it, so reports keep the answers/);
        assert.ok(studio.document.getElementById('tpl-delete-replacement'), 'No choice of a question that replaces it');
        studio.link('Cancel', 'tpl-delete-confirm').click();
        assert.equal(studio.document.getElementById('tpl-delete-confirm'), null);
        assert.ok(studio.inStructure('Trust name'));
        assert.equal(studio.status(), 'No unsaved changes');
    });

    test('treats a template as in use unless it is a starter or no application uses it', async () => {
        const retires = (options) => /Deleting retires it/.test(startDeleting(open(options), 'Trust name'));

        assert.equal(retires({ applicationCount: 3 }), true);
        assert.equal(retires({ applicationCount: null }), true, 'An unknown count counts as in use');
        assert.equal(retires({ applicationCount: 0 }), false);
        assert.equal(retires({ applicationCount: 3, isStarter: true }), false);
        assert.equal(retires({ applicationCount: 3, baseline: null }), false, 'Nothing is answered without a stored version');
    });

    test('only questions the stored version has are retired', async () => {
        const baseline = studioTemplate();
        baseline.taskGroups[0].tasks[0].pages[1].fields = [];
        const studio = open({ applicationCount: 3, baseline });

        assert.doesNotMatch(startDeleting(studio, 'Trust name'), /Deleting retires/);
    });

    test('names the rules that use it and the event mappings that read its answer', async () => {
        const template = studioTemplate();
        template.conditionalLogic = [{
            id: 'show-trust-name', name: 'Show trust name', priority: 1, enabled: true,
            conditionGroup: { logicalOperator: 'AND', conditions: [{ triggerField: 'hasTrust', operator: 'equals', value: 'yes', dataType: 'string' }] },
            affectedElements: [{ elementId: 'trust-name', elementType: 'page', action: 'show' }]
        }];
        const studio = open({ eventMappings: [{ fieldId: 'hasTrust', eventType: 'ApplicationSubmitted', mappingId: 'map-1' }] }, template);

        const warning = startDeleting(studio, 'Is there a trust?');

        assert.match(warning, /Are you sure you want to delete this question\? 1 rule uses it and will need updating\./);
        assert.match(warning, /"hasTrust" in the ApplicationSubmitted event mapping \(map-1\)/);
    });
});
