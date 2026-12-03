// conditionalLogic.js in jsdom, on fields marked up as the form engine renders them. Run with: node --test
// WebScriptTests runs every *.test.js here as part of dotnet test.
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const { openPage, settle, waitFor } = require('./support/page');

function radios(fieldId, options) {
    return `<div id="question-${fieldId}"><div class="govuk-form-group" id="Data_${fieldId}" data-field-id="${fieldId}"><fieldset class="govuk-fieldset">
        <div class="govuk-radios" data-module="govuk-radios">${options.map(([value, label], index) => `
            <div class="govuk-radios__item"><input class="govuk-radios__input" id="Data_${fieldId}_${index ? `-${index + 1}` : ''}" name="Data[${fieldId}]" type="radio" value="${value}">
            <label for="Data_${fieldId}_${index ? `-${index + 1}` : ''}" class="govuk-label govuk-radios__label">${label}</label></div>`).join('')}
        </div></fieldset></div></div>`;
}

function checkboxes(fieldId, options) {
    return `<div id="question-${fieldId}"><div class="govuk-form-group" id="Data_${fieldId}" data-field-id="${fieldId}"><fieldset class="govuk-fieldset">
        <div class="govuk-checkboxes" data-module="govuk-checkboxes"><input type="hidden" name="Data[${fieldId}]" value="">${options.map(([value, label], index) => `
            <div class="govuk-checkboxes__item"><input class="govuk-checkboxes__input" id="Data_${fieldId}_${index ? `-${index + 1}` : ''}" name="Data[${fieldId}]" type="checkbox" value="${value}">
            <label for="Data_${fieldId}_${index ? `-${index + 1}` : ''}" class="govuk-label govuk-checkboxes__label">${label}</label></div>`).join('')}
        </div></fieldset></div></div>`;
}

function text(fieldId, label) {
    return `<div id="question-${fieldId}"><div class="govuk-form-group" data-field-id="${fieldId}"><label for="Data_${fieldId}" class="govuk-label">${label}</label>
        <input id="Data_${fieldId}" type="text" class="govuk-input" name="Data[${fieldId}]"></div></div>`;
}

function jsonScript(id, value) {
    return `<script type="application/json" id="${id}">${JSON.stringify(value)}</script>`;
}

function rule(id, triggerField, operator, value, elementId, action) {
    return {
        id, name: id, priority: 1, enabled: true,
        conditionGroup: { logicalOperator: 'AND', conditions: [{ triggerField, operator, value, dataType: 'string' }] },
        affectedElements: [{ elementId, elementType: 'field', action }]
    };
}

const NOTES_RULES = [
    rule('hide-notes', 'addNotes', 'equals', 'no', 'notes', 'hide'),
    rule('show-notes', 'addNotes', 'equals', 'yes', 'notes', 'show')
];

async function open(body) {
    const page = openPage(`<form>${body}</form>`, ['conditionalLogic.js']);
    test.after(() => page.window.close());
    await settle(page.window);
    return page;
}

function hidden(page, fieldId) {
    const group = page.document.querySelector(`.govuk-form-group[data-field-id="${fieldId}"]`);
    return group.style.display === 'none' && group.getAttribute('data-conditional-hidden') === 'true';
}

function choose(page, id) {
    const input = page.document.getElementById(id);
    input.click();
}

test('as the form page includes it, with answers but no rules, it hides and changes nothing', async () => {
    // The form page writes the answers to initial-form-data and no conditional-logic-rules script.
    const page = await open(radios('addNotes', [['yes', 'Yes'], ['no', 'No']]) + text('notes', 'Notes')
        + jsonScript('initial-form-data', { addNotes: 'no' }));

    choose(page, 'Data_addNotes_-2');

    assert.deepEqual([...page.window.conditionalLogicEngine.rules], []);
    assert.equal(hidden(page, 'notes'), false);
    assert.equal(page.document.querySelectorAll('[data-conditional-hidden="true"], [style*="display: none"]').length, 0);
    assert.deepEqual(page.scriptErrors.map((error) => error.message), []);
});

test('given rules, a follow-up is hidden or shown as the answer changes', async () => {
    const page = await open(radios('addNotes', [['yes', 'Yes'], ['no', 'No']]) + text('notes', 'Notes')
        + jsonScript('conditional-logic-rules', NOTES_RULES));
    assert.equal(hidden(page, 'notes'), false, 'Hidden before any answer');

    choose(page, 'Data_addNotes_-2');
    assert.equal(hidden(page, 'notes'), true);

    choose(page, 'Data_addNotes_');
    assert.equal(hidden(page, 'notes'), false);
});

test('rules apply to the answers already given when the page loads', async () => {
    const page = await open(radios('addNotes', [['yes', 'Yes'], ['no', 'No']]) + text('notes', 'Notes')
        + jsonScript('conditional-logic-rules', NOTES_RULES) + jsonScript('initial-form-data', { addNotes: 'no' }));

    assert.equal(hidden(page, 'notes'), true);
});

test('a checkbox answer matches "equals" and "contains" when the option is among those ticked', async () => {
    const page = await open(checkboxes('topics', [['finance', 'Finance'], ['governance', 'Governance'], ['education', 'Education']])
        + text('governanceDetails', 'Governance details') + text('educationDetails', 'Education details')
        + jsonScript('conditional-logic-rules', [
            rule('hide-governance', 'topics', 'notEquals', 'governance', 'governanceDetails', 'hide'),
            rule('hide-education', 'topics', 'notEquals', 'education', 'educationDetails', 'hide'),
            rule('show-education', 'topics', 'contains', 'education', 'educationDetails', 'show')
        ]));

    choose(page, 'Data_topics_');
    assert.deepEqual([hidden(page, 'governanceDetails'), hidden(page, 'educationDetails')], [true, true]);

    choose(page, 'Data_topics_-3');
    assert.deepEqual([hidden(page, 'governanceDetails'), hidden(page, 'educationDetails')], [true, false]);
    assert.deepEqual([...page.window.conditionalLogicEngine.formData.topics], ['finance', 'education']);

    choose(page, 'Data_topics_-2');
    assert.deepEqual([hidden(page, 'governanceDetails'), hidden(page, 'educationDetails')], [false, false]);
});

test('typing is checked once the person stops for 300ms, not on every key', async () => {
    const page = await open(text('trustName', 'Trust name') + text('trustNumber', 'Trust number')
        + jsonScript('conditional-logic-rules', [rule('hide-number', 'trustName', 'isEmpty', '', 'trustNumber', 'hide')]));
    const input = page.document.getElementById('Data_trustName');
    assert.equal(hidden(page, 'trustNumber'), true);

    // Timed rather than checked at a set moment, so a slow machine can only make it pass more slowly.
    const typed = Date.now();
    input.value = 'Oak';
    input.dispatchEvent(new page.window.Event('input', { bubbles: true }));
    assert.equal(hidden(page, 'trustNumber'), true, 'Checked on the key press');
    await waitFor(page.window, () => !hidden(page, 'trustNumber'), 'the trust number to show');

    assert.ok(Date.now() - typed >= 290, `Checked ${Date.now() - typed}ms after typing, before the 300ms pause`);
});

test('a disabled rule is ignored, on load and when the answer changes', async () => {
    const disabled = { ...NOTES_RULES[0], enabled: false };
    const page = await open(radios('addNotes', [['yes', 'Yes'], ['no', 'No']]) + text('notes', 'Notes')
        + jsonScript('conditional-logic-rules', [disabled]) + jsonScript('initial-form-data', { addNotes: 'no' }));
    assert.equal(hidden(page, 'notes'), false);

    choose(page, 'Data_addNotes_');
    choose(page, 'Data_addNotes_-2');

    assert.equal(hidden(page, 'notes'), false);
});

test.describe('comparisons', () => {
    async function engine(formData) {
        const page = await open('');
        const instance = page.window.conditionalLogicEngine;
        instance.formData = formData;
        return {
            is: (operator, value, dataType = 'string', triggerField = 'answer') =>
                instance.evaluateCondition({ triggerField, operator, value, dataType }),
            group: (conditionGroup) => instance.evaluateConditionGroup(conditionGroup),
            page
        };
    }

    test('text comparisons ignore case', async () => {
        const { is } = await engine({ answer: 'Oak Trust' });
        assert.equal(is('equals', 'oak trust'), true);
        assert.equal(is('notEquals', 'oak trust'), false);
        assert.equal(is('contains', 'TRUST'), true);
        assert.equal(is('contains', ''), false);
        assert.equal(is('startsWith', 'oak'), true);
        assert.equal(is('endsWith', 'TRUST'), true);
    });

    test('"in" accepts a list or comma-separated answers', async () => {
        const { is } = await engine({ answer: 'North' });
        assert.equal(is('in', ['south', 'north']), true);
        assert.equal(is('in', 'south, north'), true);
        assert.equal(is('notIn', 'south, east'), true);
        assert.equal(is('in', 42), false);
    });

    test('numbers and dates compare as numbers and dates', async () => {
        const { is } = await engine({ answer: '10', date: '2024-09-30' });
        assert.equal(is('greaterThan', '9', 'number'), true);
        assert.equal(is('greaterThan', '9'), false, 'As text, "10" comes before "9"');
        assert.equal(is('lessThanOrEqual', '10', 'number'), true);
        assert.equal(is('greaterThanOrEqual', '11', 'number'), false);
        assert.equal(is('lessThan', '2024-10-01', 'date', 'date'), true);
        assert.equal(is('greaterThan', '2024-10-01', 'date', 'date'), false);
    });

    test('empty and true-or-false checks', async () => {
        const { is } = await engine({ blank: '  ', yes: 'Yes', on: 'on', ticked: true, no: 'no' });
        assert.equal(is('isEmpty', '', 'string', 'blank'), true);
        assert.equal(is('isEmpty', '', 'string', 'missing'), true);
        assert.equal(is('isNotEmpty', '', 'string', 'yes'), true);
        assert.deepEqual(['yes', 'on', 'ticked', 'no'].map((field) => is('isTrue', '', 'string', field)), [true, true, true, false]);
        assert.equal(is('isFalse', '', 'string', 'no'), true);
    });

    test('groups combine with AND, OR and NOT, including nested groups', async () => {
        const { group } = await engine({ a: 'yes', b: 'no' });
        const a = { triggerField: 'a', operator: 'equals', value: 'yes' };
        const b = { triggerField: 'b', operator: 'equals', value: 'yes' };
        assert.equal(group({ logicalOperator: 'AND', conditions: [a, b] }), false);
        assert.equal(group({ logicalOperator: 'or', conditions: [a, b] }), true);
        assert.equal(group({ logicalOperator: 'NOT', conditions: [a, b] }), true);
        assert.equal(group({ conditions: [a, { logicalOperator: 'OR', conditions: [b, a] }] }), true);
        assert.equal(group({ conditions: [] }), true);
    });

    test('an operator it does not know never matches', async () => {
        const { is } = await engine({ answer: 'yes' });
        assert.equal(is('matchesRegex', 'yes'), false);
    });
});
