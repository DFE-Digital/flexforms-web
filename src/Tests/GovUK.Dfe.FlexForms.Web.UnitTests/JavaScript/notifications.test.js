// notifications.js in jsdom, on the layout's notification elements. Run with: node --test
// WebScriptTests runs every *.test.js here as part of dotnet test.
// The SignalR hub isn't started: the page has no signalR global, as when its script fails to load.
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const { openPage, respond, settle, waitFor, normalise } = require('./support/page');

const LAYOUT = `
<a href="/notifications" class="app-notifications-link">Notifications
    <span id="notifications-unread-sr" class="govuk-visually-hidden"></span>
    <span id="notifications-unread-badge" class="app-notifications-badge" aria-hidden="true"></span>
</a>
<div id="notification-container"></div>
<form id="__af" method="post" style="display:none"><input name="__RequestVerificationToken" type="hidden" value="af-token"></form>`;

/** Opens a page; <routes> maps "METHOD path" to a fetch answer, or a function of the request that returns one. */
async function open(routes = {}, body = '') {
    const page = openPage(LAYOUT + body, ['notifications.js'], {
        fetch: (url, init) => {
            const key = `${(init.method || 'GET').toUpperCase()} ${new URL(url, 'https://alpha.integration.test').pathname}`;
            const route = routes[key];
            if (route === undefined) return respond(404, null);
            return typeof route === 'function' ? route(url, init) : route;
        }
    });
    test.after(() => page.window.close());
    await settle(page.window);
    return page;
}

function banner(page, id) {
    return page.document.getElementById(`notification-${id}`);
}

function sent(page, method, path) {
    return page.requests.filter((request) => (request.init.method || 'GET').toUpperCase() === method && request.url.endsWith(path));
}

function badge(page) {
    return {
        text: page.document.getElementById('notifications-unread-badge').textContent,
        shown: page.document.getElementById('notifications-unread-badge').style.display,
        spoken: page.document.getElementById('notifications-unread-sr').textContent
    };
}

test.describe('showing a notification', () => {
    test('shows each type as its GOV.UK banner, and an error as an error summary', async () => {
        const page = await open();

        page.window.renderOrUpdate([
            { id: 'a', type: 0, message: 'Saved' },
            { id: 'b', type: 'Warning', message: 'Check this' },
            { id: 'c', type: 2, message: 'For information' },
            { id: 'd', type: 1, message: 'Upload failed' }
        ]);

        assert.equal(banner(page, 'a').className, 'govuk-notification-banner govuk-notification-banner--success notification-item');
        assert.equal(normalise(banner(page, 'a').querySelector('.govuk-notification-banner__title').textContent), 'Success');
        assert.match(banner(page, 'b').className, /govuk-notification-banner--warning/);
        assert.equal(banner(page, 'c').className, 'govuk-notification-banner govuk-notification-banner notification-item');
        assert.equal(banner(page, 'd').className, 'govuk-error-summary govuk-error-summary notification-item');
        assert.equal(normalise(banner(page, 'd').querySelector('.govuk-error-summary__title').textContent), 'There is a problem');
        assert.equal(normalise(banner(page, 'd').querySelector('.govuk-error-summary__body').textContent), 'Error: Upload failed');
        assert.equal(banner(page, 'd').getAttribute('role'), 'alert');
        assert.deepEqual(page.scriptErrors.map((error) => error.message), []);
    });

    test('a notification shown again is updated in place, and one without an id is ignored', async () => {
        const page = await open();

        page.window.renderOrUpdate({ id: 'a', type: 2, message: 'Uploading' });
        page.window.renderOrUpdate({ id: 'a', type: 0, message: 'Uploaded' });
        page.window.renderOrUpdate({ type: 0, message: 'No id' });

        const items = page.document.querySelectorAll('#notification-container .notification-item');
        assert.equal(items.length, 1);
        assert.equal(normalise(items[0].querySelector('.govuk-notification-banner__heading').textContent), 'Uploaded');
    });

    test('message text is shown as text, not HTML', async () => {
        const page = await open();

        page.window.renderOrUpdate({ id: 'a', type: 2, message: '<img src=x onerror=alert(1)>' });

        assert.equal(banner(page, 'a').querySelector('img'), null);
        assert.equal(normalise(banner(page, 'a').querySelector('.govuk-notification-banner__heading').textContent), '<img src=x onerror=alert(1)>');
    });
});

test.describe('dismissing a notification', () => {
    test('one that dismisses itself asks the server to remove it, then leaves the page and updates the count', async () => {
        const page = await open({
            'POST /notifications/remove/a%20b': respond(200, {}),
            'GET /notifications/unread': respond(200, [])
        });

        page.window.renderOrUpdate({ id: 'a b', type: 0, message: 'Saved', autoDismiss: true, autoDismissSeconds: 0.05 });
        await waitFor(page.window, () => !banner(page, 'a b'), 'the banner to go');

        const [remove] = sent(page, 'POST', '/notifications/remove/a%20b');
        assert.ok(remove, 'The removal was not sent, or the id was not encoded');
        assert.equal(remove.init.headers.RequestVerificationToken, 'af-token');
        assert.equal(remove.init.credentials, 'include');
        assert.ok(sent(page, 'GET', '/notifications/unread').length >= 1, 'The unread count was not refreshed');
    });

    test('stays on the page when the server refuses, and still updates the count', async () => {
        const page = await open({
            'POST /notifications/remove/a': respond(500, {}),
            'GET /notifications/unread': respond(200, [{ id: 'a' }])
        });

        page.window.renderOrUpdate({ id: 'a', type: 0, message: 'Saved', autoDismiss: true, autoDismissSeconds: 0.05 });
        const isRemoval = (request) => request.init.method === 'POST' && request.url.endsWith('/notifications/remove/a');
        const isCount = (request) => (request.init.method || 'GET') === 'GET' && request.url.endsWith('/notifications/unread');
        await waitFor(page.window, () => page.requests.some(isRemoval), 'the removal to be sent');
        // Showing the notification refreshes the count too, so look only at requests after the removal.
        const removal = page.requests.findIndex(isRemoval);
        await waitFor(page.window, () => page.requests.slice(removal + 1).some(isCount), 'the count to be refreshed after the removal');
        await new Promise((resolve) => page.window.setTimeout(resolve, 350));

        assert.ok(banner(page, 'a'));
        assert.deepEqual(page.consoleErrors.filter((line) => /Failed to dismiss/.test(line)).length, 1);
        assert.equal(badge(page).text, '1');
    });

    test('a notification that does not dismiss itself stays', async () => {
        const page = await open();

        page.window.renderOrUpdate({ id: 'a', type: 0, message: 'Saved', autoDismiss: false });
        await new Promise((resolve) => page.window.setTimeout(resolve, 50));

        assert.ok(banner(page, 'a'));
        assert.equal(sent(page, 'POST', '/notifications/remove/a').length, 0);
    });

    test('a dismissal from another tab removes it here and updates the count', async () => {
        const page = await open({ 'GET /notifications/unread': respond(200, []) });
        page.window.renderOrUpdate({ id: 'a', type: 0, message: 'Saved' });
        await settle(page.window);
        const before = sent(page, 'GET', '/notifications/unread').length;

        page.window.removeFromUi('a');
        await waitFor(page.window, () => !banner(page, 'a'), 'the banner to go');

        assert.ok(sent(page, 'GET', '/notifications/unread').length > before);
    });
});

test.describe('clearing and reading all', () => {
    test('clear all asks the server to clear them, then updates the count', async () => {
        const page = await open({
            'POST /notifications/clear': respond(200, {}),
            'GET /notifications/unread': respond(200, [])
        });

        await page.window.NotificationsApi.clearAll();

        const [clear] = sent(page, 'POST', '/notifications/clear');
        assert.equal(clear.init.headers.RequestVerificationToken, 'af-token');
        assert.deepEqual(badge(page), { text: '', shown: 'none', spoken: '(You have no unread notifications)' });
    });

    test('clear all fails loudly when the server refuses, and leaves the count alone', async () => {
        const page = await open({ 'POST /notifications/clear': respond(500, {}) });

        await assert.rejects(page.window.NotificationsApi.clearAll(), /Failed to clear notifications \(500\)/);
        assert.equal(sent(page, 'GET', '/notifications/unread').length, 0);
    });

    test('a clear from another tab empties the notifications here', async () => {
        const page = await open({ 'GET /notifications/unread': respond(200, []) });
        page.window.renderOrUpdate([{ id: 'a', type: 0, message: 'One' }, { id: 'b', type: 0, message: 'Two' }]);

        page.window.clearUi();

        assert.equal(page.document.getElementById('notification-container').children.length, 0);
    });

    test('mark all read updates the count even when the request fails', async () => {
        const page = await open({
            'POST /notifications/read-all': () => { throw new Error('offline'); },
            'GET /notifications/unread': respond(200, [{ id: 'a' }, { id: 'b' }])
        });

        await assert.rejects(page.window.NotificationsApi.markAllRead());

        assert.equal(sent(page, 'POST', '/notifications/read-all')[0].init.headers.RequestVerificationToken, 'af-token');
        assert.deepEqual(badge(page), { text: '2', shown: 'inline-block', spoken: '(You have 2 unread notifications)' });
    });
});

test.describe('the unread count', () => {
    async function countFor(unread) {
        const page = await open({ 'GET /notifications/unread': unread });
        await page.window.refreshUnreadCount();
        return badge(page);
    }

    test('shows how many are unread, and says it for screen readers', async () => {
        assert.deepEqual(await countFor(respond(200, [{ id: 'a' }])), { text: '1', shown: 'inline-block', spoken: '(You have 1 unread notification)' });
        assert.deepEqual(await countFor(respond(200, Array.from({ length: 120 }, (_, i) => ({ id: String(i) })))),
            { text: '99+', shown: 'inline-block', spoken: '(You have over 99 unread notifications)' });
        assert.deepEqual(await countFor(respond(200, [])), { text: '', shown: 'none', spoken: '(You have no unread notifications)' });
    });

    test('treats a refused request as none unread, and leaves the badge alone when the request fails', async () => {
        assert.deepEqual(await countFor(respond(401, null)), { text: '', shown: 'none', spoken: '(You have no unread notifications)' });

        const page = await open({ 'GET /notifications/unread': () => { throw new Error('offline'); } });
        page.document.getElementById('notifications-unread-badge').textContent = '3';
        await page.window.refreshUnreadCount();
        assert.equal(badge(page).text, '3');
    });
});

test.describe('file validation results', () => {
    const CELL = `<table><tr><td class="govuk-table__cell" data-file-validation-status="file-1"
        data-status-text-pending="Being checked" data-status-text-passed="" data-status-text-failed="Rejected"><span>Being checked</span></td></tr></table>`;

    test("updates the file's status cell, using the form's own wording where it has one", async () => {
        const page = await open({}, CELL);
        const cell = page.document.querySelector('[data-file-validation-status="file-1"]');

        page.window.renderOrUpdate({ id: 'n1', type: 0, category: 'file-validation', message: 'Checked', metadata: { fileId: 'file-1', status: 'Passed' } });
        assert.equal(normalise(cell.textContent), 'Validated');

        page.window.renderOrUpdate({ id: 'n2', type: 1, category: 'File-Validation', message: 'Checked', metadata: { FileId: 'file-1', Status: 3 } });
        assert.equal(normalise(cell.textContent), 'Rejected');
    });

    test("shows the check's message as text straight away, then as the HTML the server renders from it", async () => {
        let release;
        const rendered = new Promise((resolve) => { release = resolve; });
        const page = await open({
            'POST /file-validation/message/render': () => rendered.then(() => respond(200, { html: '<strong>Too</strong> large', isInline: true }))
        }, CELL);
        const cell = page.document.querySelector('[data-file-validation-status="file-1"]');

        page.window.renderOrUpdate({ id: 'n1', type: 1, category: 'file-validation', message: 'File rejected: **Too** large', metadata: { fileId: 'file-1', status: 'failed', message: '**Too** large' } });
        assert.equal(normalise(cell.textContent), 'Rejected — **Too** large');
        assert.equal(normalise(banner(page, 'n1').querySelector('.govuk-error-summary__body').textContent), 'Error: File rejected: **Too** large');

        release();
        await settle(page.window);
        assert.equal(normalise(cell.textContent), 'Rejected — Too large');
        assert.equal(cell.querySelector('strong').textContent, 'Too');
        const [render] = sent(page, 'POST', '/file-validation/message/render');
        assert.deepEqual(JSON.parse(render.init.body), { message: '**Too** large' });
        assert.equal(render.init.headers.RequestVerificationToken, 'af-token');
    });

    test('keeps the plain text when the message cannot be rendered', async () => {
        const page = await open({ 'POST /file-validation/message/render': respond(500, null) }, CELL);
        const cell = page.document.querySelector('[data-file-validation-status="file-1"]');

        page.window.renderOrUpdate({ id: 'n1', type: 1, category: 'file-validation', message: 'Rejected', metadata: { fileId: 'file-1', status: 'failed', message: '**Too** large' } });
        await settle(page.window);

        assert.equal(normalise(cell.textContent), 'Rejected — **Too** large');
    });
});
