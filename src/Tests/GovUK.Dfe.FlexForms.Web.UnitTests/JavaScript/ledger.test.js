// ledger.js in jsdom, on the /ledger page's sections. Run with: node --test
// WebScriptTests runs every *.test.js here as part of dotnet test.
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const { openPage, settle, waitFor, normalise } = require('./support/page');

// The ids and hooks Pages/Admin/Ledger.cshtml renders.
const PAGE = `
<div id="ledger" data-overview-url="/ledger?handler=Overview" data-tenants-url="/ledger?handler=Tenants"
     data-tenant-url="/ledger?handler=Tenant" data-health-url="/ledger?handler=Health">
  <span id="lg-env" hidden></span><span id="lg-updated"></span>
  <button type="button" id="lg-refresh">Refresh</button>
  <section id="lg-health" data-state="loading"><div class="lg-loading"></div><div class="lg-body"></div></section>
  <button type="button" class="lg-pill" data-range="24h">24h</button>
  <button type="button" class="lg-pill is-on" data-range="7d">7d</button>
  <button type="button" class="lg-pill" data-range="30d">30d</button>
  <button type="button" class="lg-pill" data-range="custom" id="lg-custom-pill" aria-expanded="false">Custom</button>
  <form id="lg-custom" hidden novalidate>
    <input type="date" id="lg-from"><input type="date" id="lg-to">
    <button type="button" data-preset="90">Last 90 days</button>
    <button type="button" data-preset="ytd">This year</button>
    <button type="submit" id="lg-apply">Apply</button>
    <p id="lg-custom-error" hidden></p>
  </form>
  <section id="lg-overview" data-state="loading"><div class="lg-loading"></div><div class="lg-body"></div></section>
  <section id="lg-chart" data-state="loading"><div class="lg-loading"></div><div class="lg-body"></div></section>
  <section id="lg-alerts" data-state="loading"><div class="lg-loading"></div><div class="lg-body"></div></section>
  <section id="lg-tenants" data-state="loading"><input id="lg-search"><div class="lg-loading"></div><div class="lg-body"></div></section>
  <aside id="lg-detail" data-state="empty"><div class="lg-empty"></div><div class="lg-loading"></div><div class="lg-body"></div></aside>
  <div id="lg-tip" hidden></div>
</div>
<div id="lg-handoff" hidden><input name="__RequestVerificationToken" type="hidden" value="anti-forgery-token"></div>`;

const T1 = '11111111-1111-4111-8111-111111111111';
const T2 = '22222222-2222-4222-8222-222222222222';
const NOW = new Date().toISOString();

const data = {
    Health: {
        generatedAtUtc: NOW, environment: 'Development', apiVersion: '1.2.3', configSource: 'Database',
        lastCatalogueRefreshUtc: NOW, tenantCount: 2,
        databases: [{ label: 'Database 1', tenantNames: ['Transfers'], reachable: true, latencyMs: 4, pendingOutboxMessages: 0, oldestOutboxMessageUtc: null, error: null }]
    },
    Overview: {
        range: '7d', generatedAtUtc: NOW, tenantCount: 2, activeMemberCount: 40, tenantAdminCount: 3, templateCount: 5,
        liveTemplateCount: 2, applicationsCreated: 12, applicationsSubmitted: 4, previousApplicationsCreated: 10,
        previousApplicationsSubmitted: 8, unavailableTenants: [],
        series: [0, 1, 2, 3, 4, 5, 6].map((i) => ({ bucketStartUtc: new Date(Date.now() - (6 - i) * 864e5).toISOString(), created: i, submitted: 1 }))
    },
    Tenants: {
        generatedAtUtc: NOW,
        tenants: [
            tenant(T1, 'Transfers', 'Pass', []),
            tenant(T2, '<img src=x>Visits', 'Fail', [{ severity: 'Fail', code: 'tenant-admin', title: 'No tenant admin', detail: 'Nobody can manage this tenant.' }])
        ]
    },
    Tenant: {
        tenantId: T1, tenantName: 'Transfers', generatedAtUtc: NOW, hostnames: ['transfers.example'], frontendOrigins: [],
        interactiveAuthScheme: 'DfESignIn', hasIsolatedDatabase: false, dataAvailable: true,
        membersByRole: [{ label: 'Admin', count: 1 }, { label: 'User', count: 9 }], inactiveMemberCount: 0,
        applicationsByStatus: [{ label: 'In progress', count: 3 }], filesByValidationStatus: [{ label: 'Passed', count: 2 }],
        filesPendingScanOverThirtyMinutes: 0, fileStorageBytes: 2048,
        templates: [{ templateId: T1, name: 'Employee Onboarding', isLive: true, versionCount: 2, latestVersion: '1.1.0', openApplications: 3 }],
        checks: [{ code: 'database', label: 'Database readable', status: 'Pass', detail: '' }], issues: []
    }
};

function tenant(id, name, status, issues) {
    return {
        tenantId: id, tenantName: name, hostnames: [name.toLowerCase() + '.example'], interactiveAuthScheme: 'DfESignIn',
        hasIsolatedDatabase: false, dataAvailable: true, activeMemberCount: 20, tenantAdminCount: 1, templateCount: 2,
        liveTemplateCount: 1, applicationsLast30Days: 6, lastActivityUtc: NOW,
        dailyApplicationsLast14Days: [0, 1, 0, 2, 0, 0, 1, 0, 0, 3, 0, 0, 1, 2], status, issues
    };
}

function json(status, body) {
    return {
        ok: status >= 200 && status < 300, status,
        headers: { get: (name) => (name.toLowerCase() === 'content-type' ? 'application/json; charset=utf-8' : null) },
        json: () => Promise.resolve(body)
    };
}

function html() {
    return { ok: true, status: 200, headers: { get: () => 'text/html' }, json: () => Promise.reject(new Error('not json')) };
}

/** <answers> maps a handler name to a response or a function of the URL; the rest get the sample data. */
async function open(answers = {}, hash = '', origin = 'https://alpha.integration.test') {
    const page = openPage(PAGE, ['ledger/ledger.js'], {
        url: origin + '/ledger' + hash,
        fetch: (url) => {
            const handler = new URL(url, 'https://alpha.integration.test').searchParams.get('handler');
            const answer = answers[handler];
            if (typeof answer === 'function') return answer(url);
            return answer || json(200, data[handler]);
        }
    });
    test.after(() => page.window.close());
    await settle(page.window, 6);
    return page;
}

const state = (page, id) => page.document.getElementById(id).getAttribute('data-state');
// Text of a section with a space between elements, as a reader would see it.
function text(page, id) {
    const walker = page.document.createTreeWalker(page.document.querySelector('#' + id + ' .lg-body'), 4);
    const parts = [];
    while (walker.nextNode()) parts.push(walker.currentNode.nodeValue);
    return normalise(parts.join(' '));
}
const handlers = (page) => page.requests.map((r) => new URL(r.url, 'https://x').searchParams.get('handler'));

test.describe('loading', () => {
    test('starts every section at once and fills each one in', async () => {
        const page = await open();

        assert.deepEqual(handlers(page).slice(0, 3).sort(), ['Health', 'Overview', 'Tenants']);
        for (const id of ['lg-health', 'lg-overview', 'lg-chart', 'lg-alerts', 'lg-tenants']) assert.equal(state(page, id), 'ready', id);
        assert.equal(state(page, 'lg-detail'), 'empty');
        assert.match(text(page, 'lg-overview'), /Apps created 12 ▲ 20% vs previous/);
        assert.match(text(page, 'lg-overview'), /Apps submitted 4 ▼ 50% vs previous/);
        assert.match(text(page, 'lg-health'), /Database 1 4 ms · outbox 0/);
        assert.equal(page.document.getElementById('lg-env').textContent, 'Development');
        assert.equal(page.document.querySelectorAll('#lg-tenants .lg-tcard').length, 2);
        assert.match(text(page, 'lg-alerts'), /CRIT No tenant admin/);
        assert.equal(page.document.querySelectorAll('#lg-chart polyline').length, 2);
        assert.deepEqual(page.scriptErrors, []);
    });

    test('shows a section as loading until its own answer arrives', async () => {
        let release;
        const pending = new Promise((resolve) => { release = resolve; });
        const page = await open({ Tenants: () => pending.then(() => json(200, data.Tenants)) });

        assert.equal(state(page, 'lg-tenants'), 'loading');
        assert.equal(state(page, 'lg-alerts'), 'loading');
        assert.equal(state(page, 'lg-overview'), 'ready');

        release();
        await waitFor(page.window, () => state(page, 'lg-tenants') === 'ready', 'the tenant list');
        assert.equal(state(page, 'lg-alerts'), 'ready');
    });

    test('a failing section shows its own error and retries on request, without touching the others', async () => {
        let calls = 0;
        const page = await open({ Health: () => (++calls === 1 ? json(502, { error: 'Could not load platform health.' }) : json(200, data.Health)) });

        assert.match(text(page, 'lg-health'), /Could not load platform health\. Try again/);
        assert.equal(state(page, 'lg-tenants'), 'ready');

        page.document.querySelector('#lg-health .lg-error button').click();
        await waitFor(page.window, () => /Database 1/.test(text(page, 'lg-health')), 'health after retry');
        assert.match(page.requests.filter((r) => r.url.includes('Health'))[1].url, /refresh=true/);
    });

    test('says the session may have expired when an answer is not JSON (a sign-in redirect)', async () => {
        const page = await open({ Overview: () => html() });

        assert.match(text(page, 'lg-overview'), /session may have expired/);
        assert.match(text(page, 'lg-chart'), /session may have expired/);
    });
});

test.describe('interaction', () => {
    test('Refresh asks every section for fresh data and is disabled while it runs', async () => {
        const page = await open({}, '#tenant=' + T1);
        const before = page.requests.length;
        const button = page.document.getElementById('lg-refresh');

        button.click();
        assert.equal(button.disabled, true);
        assert.equal(state(page, 'lg-tenants'), 'refreshing');
        await waitFor(page.window, () => !button.disabled, 'refresh to finish');

        const sent = page.requests.slice(before);
        assert.deepEqual(sent.map((r) => new URL(r.url, 'https://x').searchParams.get('handler')).sort(), ['Health', 'Overview', 'Tenant', 'Tenants']);
        assert.ok(sent.every((r) => r.url.includes('refresh=true')));
    });

    test('a range pill reloads only the overview for that range', async () => {
        const page = await open();
        const before = page.requests.length;

        page.document.querySelector('[data-range="24h"]').click();
        await settle(page.window, 6);

        const sent = page.requests.slice(before);
        assert.equal(sent.length, 1);
        assert.match(sent[0].url, /handler=Overview&range=24h/);
        assert.equal(page.document.querySelector('[data-range="24h"]').getAttribute('aria-pressed'), 'true');
    });

    test('choosing a tenant (card or alert) loads its detail', async () => {
        const page = await open();

        page.document.querySelector('#lg-tenants .lg-tcard').click();
        await waitFor(page.window, () => state(page, 'lg-detail') === 'ready', 'the detail');

        assert.match(page.requests.at(-1).url, new RegExp('handler=Tenant&id=' + T1));
        assert.match(text(page, 'lg-detail'), /Employee Onboarding Live 1\.1\.0 \(2\) 3/);
        assert.match(text(page, 'lg-detail'), /Files 2 · 2 KB/);
        assert.equal(page.window.location.hash, '#tenant=' + T1);

        page.document.querySelector('#lg-alerts .lg-alert').click();
        await settle(page.window, 6);
        assert.match(page.requests.at(-1).url, new RegExp('id=' + T2));
    });

    test('search filters the cards by name or hostname', async () => {
        const page = await open();
        const search = page.document.getElementById('lg-search');

        search.value = 'transfers.ex';
        search.dispatchEvent(new page.window.Event('input'));
        assert.equal(page.document.querySelectorAll('#lg-tenants .lg-tcard').length, 1);

        search.value = 'nothing';
        search.dispatchEvent(new page.window.Event('input'));
        assert.match(text(page, 'lg-tenants'), /No tenant matches "nothing"/);
    });

    test('renders tenant names as text, never as markup', async () => {
        const page = await open();

        assert.equal(page.document.querySelectorAll('#ledger img').length, 0);
        assert.match(text(page, 'lg-tenants'), /<img src=x>Visits/);
    });
});

const day = (offset) => new Date(Date.now() + offset * 864e5).toISOString().slice(0, 10);

function submitRange(page, from, to) {
    page.document.getElementById('lg-from').value = from;
    page.document.getElementById('lg-to').value = to;
    page.document.getElementById('lg-custom').dispatchEvent(new page.window.Event('submit', { cancelable: true }));
}

test.describe('custom date range', () => {
    test('Custom opens the date panel without loading anything', async () => {
        const page = await open();
        const before = page.requests.length;

        page.document.getElementById('lg-custom-pill').click();

        assert.equal(page.document.getElementById('lg-custom').hidden, false);
        assert.equal(page.document.getElementById('lg-custom-pill').getAttribute('aria-expanded'), 'true');
        assert.equal(page.document.getElementById('lg-to').value, day(0));
        assert.equal(page.document.getElementById('lg-from').value, day(-89));
        assert.equal(page.requests.length, before);
    });

    test('Apply loads the overview for the dates, marks the pill and keeps the range in the address', async () => {
        const page = await open();
        page.document.getElementById('lg-custom-pill').click();
        const before = page.requests.length;

        submitRange(page, '2026-01-01', '2026-03-31');
        await settle(page.window, 6);

        const sent = page.requests.slice(before);
        assert.equal(sent.length, 1);
        assert.match(sent[0].url, /handler=Overview&from=2026-01-01&to=2026-03-31/);
        assert.doesNotMatch(sent[0].url, /range=/);
        assert.equal(page.document.getElementById('lg-custom').hidden, true);
        const pill = page.document.getElementById('lg-custom-pill');
        assert.equal(pill.getAttribute('aria-pressed'), 'true');
        assert.equal(pill.textContent, '1 Jan – 31 Mar 2026');
        assert.equal(page.window.location.hash, '#from=2026-01-01&to=2026-03-31');
    });

    test('rejects a range the API would refuse, without sending it', async () => {
        const page = await open();
        page.document.getElementById('lg-custom-pill').click();
        const before = page.requests.length;
        const error = page.document.getElementById('lg-custom-error');

        submitRange(page, '2026-03-01', '2026-01-01');
        assert.equal(error.hidden, false);
        assert.equal(error.textContent, 'The from date must be on or before the to date.');

        submitRange(page, day(-400), day(0));
        assert.equal(error.textContent, 'Choose a range of 366 days or fewer.');

        submitRange(page, day(-1), day(1));
        assert.equal(error.textContent, 'The to date cannot be in the future.');

        assert.equal(page.requests.length, before);
    });

    test('a quick range applies straight away', async () => {
        const page = await open();
        page.document.getElementById('lg-custom-pill').click();

        page.document.querySelector('[data-preset="90"]').click();
        await settle(page.window, 6);

        assert.match(page.requests.at(-1).url, new RegExp('from=' + day(-89) + '&to=' + day(0)));
    });

    test('a fixed range afterwards goes back to that range and resets the pill', async () => {
        const page = await open({}, '#from=2026-01-01&to=2026-01-31');
        assert.match(page.requests.find((r) => r.url.includes('Overview')).url, /from=2026-01-01&to=2026-01-31/);

        page.document.querySelector('[data-range="30d"]').click();
        await settle(page.window, 6);

        assert.match(page.requests.at(-1).url, /range=30d/);
        assert.equal(page.document.getElementById('lg-custom-pill').textContent, 'Custom');
        assert.equal(page.window.location.hash, '#range=30d');
    });

    test('labels a custom chart with its own last day, not Today', async () => {
        const overview = { ...data.Overview, range: 'custom', series: [
            { bucketStartUtc: '2026-01-01T00:00:00+00:00', created: 1, submitted: 0 },
            { bucketStartUtc: '2026-01-02T00:00:00+00:00', created: 2, submitted: 1 }] };
        const page = await open({ Overview: json(200, overview) }, '#from=2026-01-01&to=2026-01-02');

        assert.match(text(page, 'lg-chart'), /Thu, 1 Jan 2026 Fri, 2 Jan 2026/);
    });
});

test.describe('tenant admin link', () => {
    test('the header has no Admin link; the detail posts a handoff for this tenant to a new tab', async () => {
        const page = await open({}, '#tenant=' + T1);
        await waitFor(page.window, () => state(page, 'lg-detail') === 'ready', 'the detail');

        const form = page.document.querySelector('#lg-detail form.lg-admin-form');
        assert.equal(form.getAttribute('method'), 'post');
        assert.equal(form.getAttribute('action'), '/ledger?handler=Handoff');
        assert.equal(form.getAttribute('target'), '_blank');
        assert.equal(form.getAttribute('rel'), 'noopener noreferrer');
        assert.equal(form.querySelector('input[name="tenantId"]').value, T1);
        assert.equal(form.querySelector('input[name="__RequestVerificationToken"]').value, 'anti-forgery-token');
        assert.match(normalise(form.querySelector('button.lg-admin-link').textContent), /Open Transfers admin/);
        assert.match(text(page, 'lg-detail'), /Opens on transfers\.example, signed in as you with SuperAdmin access\./);
        assert.equal(page.document.querySelectorAll('#ledger a[href$="/admin"]').length, 0);
    });

    test('says why there is no button when the tenant has no hostname', async () => {
        const page = await open({ Tenant: json(200, { ...data.Tenant, hostnames: [] }) }, '#tenant=' + T1);
        await waitFor(page.window, () => state(page, 'lg-detail') === 'ready', 'the detail');

        assert.equal(page.document.querySelector('#lg-detail form.lg-admin-form'), null);
        assert.match(text(page, 'lg-detail'), /No hostname is mapped, so there is no admin link\./);
    });
});
