// ledger.js in jsdom, on the /ledger page's sections. Run with: node --test
// WebScriptTests runs every *.test.js here as part of dotnet test.
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const { openPage, settle, waitFor, normalise } = require('./support/page');

// The ids and hooks Pages/Admin/Ledger.cshtml renders.
const PAGE = `
<div id="ledger" data-overview-url="/ledger?handler=Overview" data-tenants-url="/ledger?handler=Tenants"
     data-tenant-url="/ledger?handler=Tenant" data-health-url="/ledger?handler=Health"
     data-messaging-url="/ledger?handler=Messaging" data-services-url="/ledger?handler=Services"
     data-exceptions-url="/ledger?handler=Exceptions" data-changes-url="/ledger?handler=ConfigChanges"
     data-export-url="/ledger?handler=TenantExport" data-deadletters-url="/ledger?handler=DeadLetters"
     data-prism-url="/ledger?handler=Prism" data-scanning-url="/ledger?handler=Scanning" data-expiries-url="/ledger?handler=Expiries"
     data-signins-url="/ledger?handler=SignIns" data-tenanterrors-url="/ledger?handler=TenantErrors" data-versions-url="/ledger?handler=Versions">
  <span id="lg-env" hidden></span><span id="lg-updated"></span>
  <button type="button" id="lg-refresh">Refresh</button>
  <section id="lg-health" data-state="loading"><div class="lg-loading"></div><div class="lg-body"></div></section>
  <button type="button" class="lg-tab is-on" data-tab="tenants" id="lg-tab-tenants">Tenants</button>
  <button type="button" class="lg-tab" data-tab="ops" id="lg-tab-ops">Platform health</button>
  <main id="lg-panel-tenants">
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
  </main>
  <main id="lg-panel-ops" hidden>
    <input type="checkbox" id="lg-auto">
    <section id="lg-services" data-state="loading"><span id="lg-services-note"></span><div class="lg-loading"></div><div class="lg-body"></div></section>
    <section id="lg-bus" data-state="loading"><span id="lg-bus-ns"></span><div class="lg-loading"></div><div class="lg-body"></div></section>
    <section id="lg-exceptions" data-state="loading"><span id="lg-exc-total"></span>
      <button type="button" class="lg-pill" data-xrange="1h">1h</button>
      <button type="button" class="lg-pill is-on" data-xrange="24h">24h</button>
      <button type="button" class="lg-pill" data-xrange="7d">7d</button>
      <div class="lg-loading"></div><div class="lg-body"></div></section>
    <section id="lg-terrors" data-state="loading"><span id="lg-terrors-note"></span>
      <button type="button" class="lg-pill" data-trange="1h">1h</button>
      <button type="button" class="lg-pill is-on" data-trange="24h">24h</button>
      <button type="button" class="lg-pill" data-trange="7d">7d</button>
      <div class="lg-loading"></div><div class="lg-body"></div></section>
    <section id="lg-signins" data-state="loading"><span id="lg-signins-note"></span><div class="lg-loading"></div><div class="lg-body"></div></section>
    <section id="lg-scanning" data-state="loading"><span id="lg-scanning-note"></span><div class="lg-loading"></div><div class="lg-body"></div></section>
    <section id="lg-prism" data-state="loading"><span id="lg-prism-note"></span><div class="lg-loading"></div><div class="lg-body"></div></section>
    <section id="lg-expiries" data-state="loading"><span id="lg-expiries-note"></span><div class="lg-loading"></div><div class="lg-body"></div></section>
    <section id="lg-versions" data-state="loading"><span id="lg-versions-note"></span><div class="lg-loading"></div><div class="lg-body"></div></section>
    <section id="lg-changes" data-state="loading">
      <form id="lg-changes-form"><select id="lg-changes-tenant"><option value="">All tenants</option></select>
        <input type="date" id="lg-changes-from"><input type="date" id="lg-changes-to"><button type="submit" id="lg-changes-apply">Apply</button></form>
      <div class="lg-loading"></div><div class="lg-body"></div></section>
  </main>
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

const hourly = (v) => Array.from({ length: 24 }, (_, i) => ({ bucketStartUtc: new Date(Date.now() - (24 - i) * 36e5).toISOString(), value: i === 23 ? v : 0 }));

Object.assign(data, {
    Services: {
        generatedAtUtc: NOW,
        telemetry: { name: 'Application Insights', state: 'NotConfigured', detail: 'Add resources.' },
        services: [
            { key: 'api', name: 'FlexForms API', description: 'System of record.', status: 'Pass', detail: 'Answering this request.', latencyMs: null, httpStatusCode: null, version: '1.2.3', checkedAtUtc: NOW, telemetry: null },
            { key: 'prism', name: 'Prism', description: null, status: 'Fail', detail: 'HTTP 503', latencyMs: 40, httpStatusCode: 503, version: null, checkedAtUtc: NOW,
              telemetry: { requests: 10, failedRequests: 2, exceptions: 1, lastSeenUtc: NOW } },
            { key: 'clamav', name: 'ClamAV API', description: null, status: 'Unknown', detail: 'Nothing to check it with.', latencyMs: null, httpStatusCode: null, version: null, checkedAtUtc: NOW, telemetry: null }
        ]
    },
    Messaging: {
        generatedAtUtc: NOW, namespace: 'sb-dev.servicebus.windows.net',
        queues: { name: 'Service Bus', state: 'Ok', detail: null },
        metrics: { name: 'Azure Monitor', state: 'Forbidden', detail: 'Give it Monitoring Reader.' },
        topics: [
            { name: 'flexforms-prism', purpose: 'Prism nudges.', exists: true, scheduledMessages: 0, sizeInBytes: 0, lastAccessedUtc: NOW,
              published1h: 5, published24h: 5, delivered1h: 4, delivered24h: 4, publishedSeries: hourly(5), deliveredSeries: hourly(4), status: 'Warn',
              subscriptions: [{ name: 'prism-projector', activeMessages: 3, deadLetterMessages: 2, transferDeadLetterMessages: 0, totalMessages: 5, lastAccessedUtc: NOW, status: 'Warn' }] },
            { name: 'file-scanner-requests', purpose: null, exists: false, scheduledMessages: 0, sizeInBytes: 0, lastAccessedUtc: null,
              published1h: null, published24h: null, delivered1h: null, delivered24h: null, publishedSeries: [], deliveredSeries: [], status: 'Fail', subscriptions: [] }
        ]
    },
    Exceptions: {
        generatedAtUtc: NOW, range: '24h', fromUtc: NOW, toUtc: NOW, total: 7,
        sources: [{ name: 'ai-api', state: 'Ok', detail: null }, { name: 'ai-web', state: 'Forbidden', detail: 'no role' }],
        series: hourly(7),
        groups: [{ source: 'ai-api', problemId: 'p1', type: 'System.InvalidOperationException', message: '<img src=x onerror=alert(1)>Boom', count: 7,
                   roles: ['flexforms-api'], tenantNames: ['Transfers'], lastSeenUtc: NOW, detailsUrl: 'https://portal.azure.com/#blade/logs' }],
        recent: [{ timestampUtc: NOW, source: 'ai-api', role: 'flexforms-api', problemId: 'p1', type: 'System.InvalidOperationException', message: 'Boom',
                   operation: 'GET /x', operationId: 'op', tenantId: T1, tenantName: 'Transfers', detailsUrl: 'javascript:alert(1)' }]
    },
    ConfigChanges: {
        generatedAtUtc: NOW, hasMore: true,
        changes: [{ id: T1, tenantId: T1, tenantName: 'Transfers', category: 'AzureAd', target: 'Web', action: 'Updated', actorEmail: 'admin@example.test',
                    changedAtUtc: NOW, wasSecret: true, details: null }]
    },
    DeadLetters: {
        generatedAtUtc: NOW, topic: 'flexforms-prism', subscription: 'prism-projector', state: { name: 'Service Bus', state: 'Ok', detail: null },
        deadLetterMessages: 2,
        messages: [{ sequenceNumber: 7, messageId: 'm-7', enqueuedUtc: NOW, deliveryCount: 10, reason: 'MaxDeliveryCountExceeded',
                     errorDescription: '<b>Timeout</b>', deadLetterSource: null, messageType: 'PrismProjectionRequested', tenantId: T1, tenantName: 'Transfers',
                     properties: { 'MT-Fault-ExceptionType': 'System.TimeoutException' }, bodyPreview: '{"applicationId":"[email]"}', bodyBytes: 120 }]
    },
    TenantErrors: {
        generatedAtUtc: NOW, range: '24h', sources: [{ name: 'Application Insights', state: 'Ok', detail: null }], untaggedRequests: 40,
        tenants: [{ tenantId: T1, tenantName: 'Transfers', requests: 200, failedRequests: 30, failureRate: 0.15, p95Ms: 900, exceptions: 4, notifyFailures: 1, status: 'Fail' }],
        slowOperations: [{ operation: 'POST Applications/Submit', requests: 12, failedRequests: 1, p95Ms: 4200 }]
    },
    SignIns: {
        generatedAtUtc: NOW, telemetry: { name: 'Application Insights', state: 'Forbidden', detail: 'Give it Monitoring Reader.' },
        locks: { name: 'Test Auth locks', state: 'Ok', detail: null },
        tenants: [{ tenantId: T1, tenantName: 'Transfers', exchanges: null, refused: null, failed: null, lockedAccounts: 1, status: 'Warn' }],
        recentLocks: [{ tenantId: T1, tenantName: 'Transfers', maskedEmail: 'jo***@ex***.test', lockedUtc: NOW, lockedBy: 'ad***@ex***.test' }]
    },
    Scanning: {
        generatedAtUtc: NOW, telemetry: { name: 'Application Insights', state: 'Ok', detail: null }, engine: { name: 'ClamAV', state: 'Ok', detail: null },
        clean: 120, infected: 2, errors: 0, requestsWaiting: 3,
        definitions: { engineVersion: '1.4.1', signatureVersion: '27500', signatureDateUtc: new Date(Date.now() - 4 * 864e5).toISOString(), status: 'Fail' },
        recentInfected: [{ timestampUtc: NOW, tenantId: T1, tenantName: 'Transfers', malwareName: 'Eicar-Signature' }]
    },
    Prism: {
        generatedAtUtc: NOW, state: { name: 'Reporting', state: 'Ok', detail: null }, projectorVersion: 4, contractVersion: 1,
        tenants: [{ tenantId: T1, tenantName: 'Transfers', applications: 10, projectedApplications: 9, lastChangeUtc: NOW, lastProjectedChangeUtc: NOW,
                    lagMinutes: 125, outdatedProjections: 2, excluded: false, status: 'Warn' }],
        operations: [{ operationId: T1, kind: 'Backfill', tenantId: T1, tenantName: 'Transfers', status: 'Running', applicationsScanned: 5,
                       messagesEnqueued: 5, createdUtc: NOW, completedUtc: null, error: null }]
    },
    Expiries: {
        generatedAtUtc: NOW,
        sources: [{ name: 'Entra app registrations', state: 'Forbidden', detail: 'It needs Application.Read.All.' }],
        items: [{ kind: 'Certificate', name: 'transfers.example', detail: 'Issued by R11', expiresUtc: NOW, daysLeft: 5, status: 'Fail' }]
    },
    Versions: {
        generatedAtUtc: NOW, drift: true,
        rows: [{ component: 'Contracts in Web', version: '2.0.10', source: 'this site', status: 'Warn', detail: 'The API was built with 2.0.9.' }]
    },
    TenantExport: {
        tenantId: T1, generatedAtUtc: NOW, state: { name: 'Reporting', state: 'Ok', detail: null },
        tenantDefaultMode: 'ApproveFirst', tenantDefaultSet: 'Inherit', tenantDefaultDecidedBy: null, tenantDefaultDecidedAt: null,
        templates: [
            { templateId: T1, name: 'Employee Onboarding', inReporting: true, policyVersion: 2, defaultMode: 'ExportAll', defaultSource: 'Template',
              allowedFields: 4, allowedByDefaultFields: 3, deniedFields: 1, unclassifiedFields: 0, lastDecidedBy: 'a@x', lastDecidedAt: NOW, error: null },
            { templateId: T2, name: 'Draft form', inReporting: false, policyVersion: null, defaultMode: null, defaultSource: null,
              allowedFields: 0, allowedByDefaultFields: 0, deniedFields: 0, unclassifiedFields: 0, lastDecidedBy: null, lastDecidedAt: null, error: null }
        ]
    }
});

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
async function open(answers = {}, hash = '', origin = 'https://alpha.integration.test', options = {}) {
    const page = openPage(options.page || PAGE, options.scripts || ['ledger/ledger.js'], {
        url: origin + '/ledger' + hash,
        beforeScripts: options.beforeScripts,
        fetch: (url, init) => {
            if (options.outside && !url.startsWith('/')) return options.outside(url, init);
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
        assert.deepEqual(sent.map((r) => new URL(r.url, 'https://x').searchParams.get('handler')).sort(), ['Health', 'Overview', 'Tenant', 'TenantExport', 'Tenants']);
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

        assert.ok(page.requests.some((r) => new RegExp('handler=Tenant&id=' + T1).test(r.url)));
        assert.match(text(page, 'lg-detail'), /Employee Onboarding Live 1\.1\.0 \(2\) 3/);
        assert.match(text(page, 'lg-detail'), /Files 2 · 2 KB/);
        assert.equal(page.window.location.hash, '#tenant=' + T1);

        page.document.querySelector('#lg-alerts .lg-alert').click();
        await settle(page.window, 6);
        assert.ok(page.requests.some((r) => new RegExp('handler=Tenant&id=' + T2).test(r.url)));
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

test.describe('platform health tab', () => {
    const OPS = ['Services', 'Messaging', 'Exceptions', 'ConfigChanges', 'TenantErrors', 'SignIns', 'Scanning', 'Prism', 'Expiries', 'Versions'];

    test('loads nothing from it until the tab is opened, then fills each section', async () => {
        const page = await open();
        for (const h of OPS) assert.ok(!handlers(page).includes(h), h + ' loaded too early');

        page.document.getElementById('lg-tab-ops').click();
        await settle(page.window, 6);

        for (const h of OPS) assert.ok(handlers(page).includes(h), h);
        for (const id of ['lg-services', 'lg-bus', 'lg-exceptions', 'lg-changes']) assert.equal(state(page, id), 'ready', id);
        assert.equal(page.document.getElementById('lg-panel-ops').hidden, false);
        assert.equal(page.document.getElementById('lg-panel-tenants').hidden, true);
        assert.match(page.window.location.hash, /tab=ops/);

        assert.match(text(page, 'lg-services'), /Prism Critical HTTP 503/);
        assert.match(text(page, 'lg-services'), /Last hour: 10 req · 2 failed · 1 exceptions/);
        assert.match(text(page, 'lg-services'), /Application Insights: Not set up · Add resources\./);
        assert.match(text(page, 'lg-bus'), /Azure Monitor: No permission · Give it Monitoring Reader\./);
        assert.match(text(page, 'lg-bus'), /prism-projector 3 2 View 0/);
        assert.match(text(page, 'lg-bus'), /Missing/);
        assert.match(text(page, 'lg-changes'), /Transfers AzureAd Secret Web Updated admin@example\.test/);
        assert.match(text(page, 'lg-changes'), /Showing the newest 1\./);
        assert.deepEqual(page.scriptErrors, []);
    });

    test('shows topics as not read when the Service Bus read was refused, never as healthy and empty', async () => {
        const refused = {
            generatedAtUtc: NOW, namespace: 'sb-dev.servicebus.windows.net',
            queues: { name: 'Service Bus', state: 'Forbidden', detail: 'Service Bus refused the management read.' },
            metrics: { name: 'Azure Monitor', state: 'Ok', detail: null },
            topics: [{ name: 'flexforms-prism', purpose: 'Prism nudges.', exists: true, scheduledMessages: 0, sizeInBytes: 0, lastAccessedUtc: null,
                       published1h: 1, published24h: 6, delivered1h: 1, delivered24h: 6, publishedSeries: hourly(6), deliveredSeries: hourly(6),
                       status: 'Pass', subscriptions: [] }]
        };
        const page = await open({ Messaging: json(200, refused) }, '#tab=ops');
        const bus = text(page, 'lg-bus');
        assert.match(bus, /Service Bus: No permission · Service Bus refused the management read\./);
        assert.match(bus, /flexforms-prism Prism nudges\. – waiting – dead-lettered 6 \/ 6 published \/ delivered \(24h\)/);
        assert.match(bus, /Not read/);
        assert.doesNotMatch(bus, /No subscriptions|0 waiting|\bOK\b/);
        assert.deepEqual(page.scriptErrors, []);
    });

    test('fills the maintenance sections from their own handlers', async () => {
        const page = await open({}, '#tab=ops');
        for (const id of ['lg-terrors', 'lg-signins', 'lg-scanning', 'lg-prism', 'lg-expiries', 'lg-versions']) assert.equal(state(page, id), 'ready', id);

        assert.match(text(page, 'lg-terrors'), /Transfers 200 30 15\.0% 900 ms 4 1 CRIT/);
        assert.match(text(page, 'lg-terrors'), /40 requests had no tenant/);
        assert.match(text(page, 'lg-terrors'), /POST Applications\/Submit 12 1 4,200 ms/);
        assert.match(text(page, 'lg-signins'), /Application Insights: No permission/);
        assert.match(text(page, 'lg-signins'), /Transfers – – – 1 WARN/);
        assert.match(text(page, 'lg-signins'), /jo\*\*\*@ex\*\*\*\.test/);
        assert.match(text(page, 'lg-scanning'), /Infected 2/);
        assert.match(text(page, 'lg-scanning'), /Virus definitions 4 d ago ClamAV 1\.4\.1 · db 27500 · Critical/);
        assert.match(text(page, 'lg-scanning'), /Transfers Eicar-Signature/);
        assert.match(text(page, 'lg-prism'), /Transfers 10 9 2 h 2 WARN/);
        assert.match(text(page, 'lg-prism'), /Backfill Transfers RUNNING 5 5/);
        assert.match(text(page, 'lg-expiries'), /Entra app registrations: No permission · It needs Application\.Read\.All\./);
        assert.match(text(page, 'lg-expiries'), /Certificate transfers\.example Issued by R11 .* 5 CRIT/);
        assert.match(text(page, 'lg-versions'), /Contracts in Web 2\.0\.10 this site WARN The API was built with 2\.0\.9\./);
        assert.deepEqual(page.scriptErrors, []);
    });

    test('changing the errors-by-tenant range reloads only that section', async () => {
        const page = await open({}, '#tab=ops');
        const before = page.requests.length;
        page.document.querySelector('[data-trange="7d"]').click();
        await settle(page.window, 6);
        assert.deepEqual(handlers(page).slice(before), ['TenantErrors']);
        assert.match(page.requests.at(-1).url, /handler=TenantErrors&range=7d/);
    });

    test('marks abandoned subscriptions, shows topic fullness and pending migrations', async () => {
        const messaging = structuredClone(data.Messaging);
        messaging.topics[0].sizeInBytes = 800 * 1024 * 1024;
        messaging.topics[0].maxSizeInBytes = 1024 * 1024 * 1024;
        messaging.topics[0].subscriptions[0].abandoned = true;
        const health = structuredClone(data.Health);
        health.databases[0].pendingMigrations = 2;
        health.databases[0].lastMigration = '20261201_AddThing';
        const page = await open({ Messaging: json(200, messaging), Health: json(200, health) }, '#tab=ops');

        assert.match(text(page, 'lg-bus'), /78% full \(800 MB of 1 GB\)/);
        assert.match(text(page, 'lg-bus'), /ABANDONED/);
        assert.match(text(page, 'lg-health'), /Database 1 4 ms · outbox 0 · 2 migrations pending/);
    });

    test('peeks dead letters under the subscription row and shows them as text', async () => {
        const page = await open({}, '#tab=ops');
        const view = page.document.querySelector('#lg-bus button[aria-label="View dead letters of prism-projector"]');
        assert.ok(view, 'a View button on the subscription with dead letters');
        view.click();
        await settle(page.window, 6);

        assert.match(page.requests.at(-1).url, /handler=DeadLetters&topic=flexforms-prism&subscription=prism-projector&take=10/);
        const panel = normalise(page.document.querySelector('#lg-bus .lg-dlq').textContent);
        assert.match(panel, /Oldest 1 of 2 \(peeked, nothing removed\)/);
        assert.match(panel, /MaxDeliveryCountExceeded · PrismProjectionRequested · Transfers · 10 deliveries/);
        assert.match(panel, /<b>Timeout<\/b>/);
        assert.match(panel, /MT-Fault-ExceptionType\s*System\.TimeoutException/);
        assert.equal(page.document.querySelector('#lg-bus .lg-dlq b'), null);

        view.click();
        assert.equal(page.document.querySelector('#lg-bus .lg-dlq'), null, 'a second click closes it');
        assert.deepEqual(page.scriptErrors, []);
    });

    test('opens on the tab named in the address', async () => {
        const page = await open({}, '#tab=ops&xrange=7d');
        assert.ok(handlers(page).includes('Services'));
        const exc = page.requests.find((r) => r.url.includes('handler=Exceptions'));
        assert.match(exc.url, /range=7d/);
    });

    test('shows exception text as text and links only to https', async () => {
        const page = await open({}, '#tab=ops');
        const section = page.document.getElementById('lg-exceptions');
        assert.equal(section.querySelector('img'), null);
        assert.match(text(page, 'lg-exceptions'), /<img src=x onerror=alert\(1\)>Boom/);
        const links = [...section.querySelectorAll('a')];
        assert.deepEqual(links.map((a) => a.getAttribute('href')), ['https://portal.azure.com/#blade/logs']);
        assert.equal(links[0].getAttribute('rel'), 'noopener noreferrer');
        assert.equal(links[0].getAttribute('target'), '_blank');
        assert.match(text(page, 'lg-exceptions'), /ai-web: No permission · no role/);
        assert.equal(page.document.getElementById('lg-exc-total').textContent, '7 exceptions in 24h');
    });

    test('changing the exceptions range reloads only exceptions', async () => {
        const page = await open({}, '#tab=ops');
        const before = page.requests.length;
        page.document.querySelector('[data-xrange="1h"]').click();
        await settle(page.window, 4);
        const after = page.requests.slice(before);
        assert.deepEqual(after.map((r) => new URL(r.url, 'https://x').searchParams.get('handler')), ['Exceptions']);
        assert.match(after[0].url, /range=1h/);
    });

    test('filters setting changes by tenant and dates', async () => {
        const page = await open({}, '#tab=ops');
        const select = page.document.getElementById('lg-changes-tenant');
        assert.equal(select.options.length, 3);
        select.value = T2;
        page.document.getElementById('lg-changes-from').value = '2026-12-01';
        page.document.getElementById('lg-changes-to').value = '2026-12-15';
        page.document.getElementById('lg-changes-form').dispatchEvent(new page.window.Event('submit', { cancelable: true }));
        await settle(page.window, 4);
        const last = page.requests[page.requests.length - 1].url;
        assert.match(last, /handler=ConfigChanges/);
        assert.match(last, new RegExp('tenantId=' + T2));
        assert.match(last, /from=2026-12-01/);
        assert.match(last, /to=2026-12-15/);
    });

    test('the tenant panel loads the reporting export settings on their own', async () => {
        const page = await open({}, '#tenant=' + T1);
        assert.ok(handlers(page).includes('TenantExport'));
        assert.equal(state(page, 'lg-export'), 'ready');
        assert.match(text(page, 'lg-export'), /Tenant default for undecided fields: Approve first \(inherited\)/);
        assert.match(text(page, 'lg-export'), /Employee Onboarding Export all 4 allowed 3 by default 1 denied 0 waiting Last decision by a@x/);
        assert.match(text(page, 'lg-export'), /Draft form Not in reporting yet/);
    });

    test('a failed export read stays inside its block', async () => {
        const page = await open({ TenantExport: json(502, { error: 'Could not load this tenant\'s reporting export settings.' }) }, '#tenant=' + T1);
        assert.match(text(page, 'lg-export'), /Could not load this tenant's reporting export settings\. Try again/);
        assert.match(text(page, 'lg-detail'), /Employee Onboarding/);
    });
});

// ---------- Azure sign-in (ledger-azure.js) ----------

const AZ_CLIENT = '33333333-3333-4333-8333-333333333333';
const AZ_TENANT = '44444444-4444-4444-8444-444444444444';
const AI_API = '/subscriptions/s1/resourceGroups/rg1/providers/microsoft.insights/components/ai-api';
const SB = '/subscriptions/s1/resourceGroups/rg2/providers/Microsoft.ServiceBus/namespaces/sb1';

function azurePage(configured = true) {
    const attrs = configured
        ? `data-targets-url="/ledger?handler=MonitoringTargets" data-azure-client-id="${AZ_CLIENT}" data-azure-tenant-id="${AZ_TENANT}" data-azure-redirect-url="https://alpha.integration.test/ledger-signin.html"`
        : 'data-targets-url="/ledger?handler=MonitoringTargets"';
    const header = configured
        ? '<span id="lg-azure-error" hidden></span><span id="lg-azure-who" hidden></span><button type="button" id="lg-azure"><span id="lg-azure-label">Sign in to Azure</span></button>'
        : '';
    return PAGE.replace('<div id="ledger" ', `<div id="ledger" ${attrs} `).replace('<span id="lg-env" hidden></span>', '<span id="lg-env" hidden></span>' + header);
}

const TARGETS = {
    applicationInsights: [{ name: 'flexforms-api', resourceId: AI_API }],
    serviceBusResourceId: SB,
    services: [{ key: 'prism', name: 'Prism', roleName: 'flexforms-prism' }, { key: 'api', name: 'FlexForms API', roleName: null }],
    topics: ['flexforms-prism'],
    portalBaseUrl: 'https://portal.azure.com'
};

function table(columns, rows) { return { tables: [{ columns: columns.map((name) => ({ name })), rows }] }; }

/** Answers Log Analytics and Azure Monitor as the signed-in user; <status> overrides every answer. */
function azureAnswers(status = 200) {
    return (url, init) => {
        if (status !== 200) return json(status, { error: { code: 'AuthorizationFailed' } });
        if (url.startsWith('https://management.azure.com' + SB + '/providers/Microsoft.Insights/metrics')) {
            const at = new Date(Math.ceil(Date.now() / 36e5) * 36e5 - 36e5).toISOString();
            return json(200, { value: [
                { name: { value: 'IncomingMessages' }, timeseries: [{ metadatavalues: [{ name: { value: 'entityname' }, value: 'flexforms-prism' }], data: [{ timeStamp: at, total: 9 }] }] },
                { name: { value: 'OutgoingMessages' }, timeseries: [{ metadatavalues: [{ name: { value: 'entityname' }, value: 'flexforms-prism/subscriptions/prism-projector' }], data: [{ timeStamp: at, total: 8 }] }] }] });
        }
        const query = JSON.parse(init.body).query;
        if (query.startsWith('union')) return json(200, table(['cloud_RoleName', 'requests', 'failed', 'exceptions', 'lastSeen'], [['flexforms-prism', 100, 10, 3, NOW]]));
        if (query.includes('take 50')) return json(200, table(['timestamp', 'itemId', 'problemId', 'type', 'outerMessage', 'cloud_RoleName', 'operation_Name', 'operation_Id', 'tenantId'],
            [[NOW, 'item-1', 'prob-1', 'System.Exception', 'Mine from Azure\nsecond line', 'flexforms-api', 'GET /mine', 'op-1', T1]]));
        if (query.includes('top 20 by total')) return json(200, table(['problemId', 'total', 'lastSeen', 'type', 'message', 'roles', 'tenants'],
            [['prob-1', 12, NOW, 'System.Exception', 'Mine from Azure', '["flexforms-api"]', `["${T1}"]`]]));
        if (query.includes('summarize total = count() by bucket')) return json(200, table(['bucket', 'total'], [[new Date(Date.now() - 6e5).toISOString(), 12]]));
        if (query.includes('notifications.service.gov.uk')) return json(200, table(['tenant', 'requests', 'failed', 'p95', 'exceptions', 'notifyFailures'],
            [[T1, 50, 1, 120.4, 0, 0], ['', 7, 0, 10, 0, 0]]));
        if (query.includes('top 10 by p95')) return json(200, table(['name', 'requests', 'failed', 'p95'], [['GET /slow', 6, 0, 3000]]));
        if (query.includes('/tokens/exchange')) return json(200, table(['tenant', 'exchanges', 'refused', 'failed'], [[T1, 40, 2, 0]]));
        if (query.includes('dcountif')) return json(200, table(['clean', 'infected', 'errors'], [[77, 1, 0]]));
        if (query.includes('File is infected')) return json(200, table(['timestamp', 'fileId', 'tenantId', 'malware'], [[NOW, 'f1', T1, 'Win.Test.EICAR']]));
        return json(200, table([], []));
    };
}

/** A stand-in for MSAL: records calls; signed in already when <account> is given. */
function fakeMsal(account = null) {
    const calls = { login: [], silent: [], cleared: 0 };
    class InteractionRequiredAuthError extends Error { constructor(code) { super(code); this.errorCode = code; } }
    let active = account;
    const pca = {
        getActiveAccount: () => active,
        getAllAccounts: () => (active ? [active] : []),
        setActiveAccount: (a) => { active = a; },
        loginPopup: (request) => { calls.login.push(request); active = { name: 'Ada Admin', username: 'ada@example.test' }; return Promise.resolve({ account: active }); },
        acquireTokenSilent: (request) => { calls.silent.push(request.scopes[0]); return Promise.resolve({ accessToken: 'user-token' }); },
        clearCache: () => { calls.cleared++; active = null; return Promise.resolve(); }
    };
    return { calls, pca, install: (w) => { w.msal = { InteractionRequiredAuthError, createStandardPublicClientApplication: (config) => { calls.config = config; return Promise.resolve(pca); } }; } };
}

function openAzure({ msal = fakeMsal(), status = 200, configured = true, hash = '#tab=ops' } = {}) {
    return open({ MonitoringTargets: json(200, TARGETS) }, hash, undefined, {
        page: azurePage(configured), scripts: ['ledger/ledger-azure.js', 'ledger/ledger.js'],
        beforeScripts: configured ? msal.install : undefined, outside: azureAnswers(status)
    });
}

const azureRequests = (page) => page.requests.filter((r) => r.url.startsWith('https://'));

test.describe('azure sign-in', () => {
    test('is not offered when it is not set up, and the page reads only through the API', async () => {
        const page = await openAzure({ configured: false });
        assert.equal(page.document.getElementById('lg-azure'), null);
        assert.equal(page.window.LedgerAzure.configured, false);
        assert.deepEqual(azureRequests(page), []);
        assert.deepEqual(page.scriptErrors, []);
    });

    test('signing in reads the Azure parts of the health tab with the user\'s own token', async () => {
        const msal = fakeMsal();
        const page = await openAzure({ msal });
        assert.equal(page.document.getElementById('lg-azure-label').textContent, 'Sign in to Azure');
        assert.deepEqual(azureRequests(page), [], 'nothing goes to Azure before sign-in');
        assert.equal(msal.calls.config.auth.authority, 'https://login.microsoftonline.com/' + AZ_TENANT);
        assert.equal(msal.calls.config.cache.cacheLocation, 'sessionStorage');

        page.document.getElementById('lg-azure').click();
        await settle(page.window, 12);

        assert.deepEqual([...msal.calls.login[0].scopes], ['https://api.loganalytics.io/Data.Read']);
        assert.deepEqual([...msal.calls.login[0].extraScopesToConsent], ['https://management.azure.com/user_impersonation']);
        assert.equal(page.document.getElementById('lg-azure-label').textContent, 'Sign out of Azure');
        assert.match(page.document.getElementById('lg-azure-who').textContent, /Azure: Ada Admin/);

        const toAzure = azureRequests(page);
        assert.ok(toAzure.length > 0);
        for (const r of toAzure) {
            assert.equal(r.init.headers.Authorization, 'Bearer user-token');
            assert.equal(r.init.credentials, 'omit');
        }
        for (const r of page.requests.filter((x) => x.url.startsWith('/'))) {
            assert.ok(!r.init.headers || !r.init.headers.Authorization, 'the Azure token never goes to Web: ' + r.url);
        }
        assert.ok(toAzure.some((r) => r.url === 'https://api.loganalytics.io/v1' + AI_API + '/query'));

        assert.match(text(page, 'lg-exceptions'), /Mine from Azure/);
        assert.doesNotMatch(text(page, 'lg-exceptions'), /second line/);
        assert.match(text(page, 'lg-services'), /Last hour: 100 req · 10 failed · 3 exceptions/);
        assert.match(text(page, 'lg-bus'), /9 \/ 8 published \/ delivered \(24h\)/);
        assert.match(text(page, 'lg-terrors'), /Transfers 50 1 2\.0% 120 ms 0 0/);
        assert.match(text(page, 'lg-terrors'), /7 requests had no tenant/);
        assert.match(text(page, 'lg-signins'), /Transfers 40 2 0 1 WARN/);
        assert.match(text(page, 'lg-scanning'), /Clean 77/);
        assert.match(text(page, 'lg-scanning'), /Win\.Test\.EICAR/);
        assert.deepEqual(page.scriptErrors, []);
    });

    test('a refused read says the user\'s account was refused and keeps the rest of the section', async () => {
        const page = await openAzure({ msal: fakeMsal({ name: 'Ada Admin', username: 'ada@example.test' }), status: 403 });
        assert.match(text(page, 'lg-exceptions'), /flexforms-api: No permission · Application Insights refused your Azure account \(HTTP 403\)/);
        assert.match(text(page, 'lg-bus'), /Azure Monitor: No permission · Azure Monitor refused your Azure account/);
        assert.match(text(page, 'lg-bus'), /prism-projector 3 2 View 0/, 'queue depths still come from the API');
        assert.deepEqual(page.scriptErrors, []);
    });

    test('a session restored in this tab reads as the user from the start; signing out goes back to the API', async () => {
        const msal = fakeMsal({ name: 'Ada Admin', username: 'ada@example.test' });
        const page = await openAzure({ msal });
        assert.match(text(page, 'lg-exceptions'), /Mine from Azure/);

        page.document.getElementById('lg-azure').click();
        await settle(page.window, 12);
        assert.equal(msal.calls.cleared, 1);
        assert.equal(page.document.getElementById('lg-azure-label').textContent, 'Sign in to Azure');
        assert.match(text(page, 'lg-exceptions'), /Boom/);
        assert.doesNotMatch(text(page, 'lg-exceptions'), /Mine from Azure/);
    });
});

test.describe('azure read rules', () => {
    const page = openPage('<div id="ledger"></div>', ['ledger/ledger-azure.js']);
    const t = page.window.LedgerAzure._test;

    test('tenant rows follow the API thresholds and count untagged requests', () => {
        const names = (id) => (id === T1 ? 'Transfers' : null);
        const shaped = t.tenantRows([
            { tenant: T1, requests: 100, failed: 11, p95: 10, exceptions: 0, notifyFailures: 0 },
            { tenant: T2, requests: 19, failed: 19, p95: null, exceptions: 0, notifyFailures: 1 },
            { tenant: '', requests: 5 }], names);
        assert.equal(shaped.untagged, 5);
        assert.deepEqual(JSON.parse(JSON.stringify(shaped.rows.map((r) => [r.tenantName, r.status]))), [['Transfers', 'Fail'], [T2, 'Warn']]);
        assert.equal(shaped.rows[0].failureRate, 0.11);
    });

    test('hourly series put a subscription\'s deliveries under its topic, in the right hour', () => {
        const now = Date.now();
        const end = Math.ceil(now / 36e5) * 36e5;
        const series = t.hourlySeries([{ metric: 'OutgoingMessages', entity: 'flexforms-prism/subscriptions/x', points: [{ at: end - 36e5, total: 4 }] },
            { metric: 'OutgoingMessages', entity: 'flexforms-prismatic', points: [{ at: end - 36e5, total: 100 }] }], 'OutgoingMessages', 'flexforms-prism', now);
        assert.equal(series.length, 24);
        assert.equal(series[23].value, 4);
        assert.equal(series.reduce((a, p) => a + p.value, 0), 4);
    });

    test('sign-in status, message shortening and portal links match the API', () => {
        assert.equal(t.signInStatus(10, 2, 0, 0), 'Warn');
        assert.equal(t.signInStatus(10, 1, 0, 0), 'Pass');
        assert.equal(t.signInStatus(1, 0, 1, 0), 'Fail');
        assert.equal(t.shorten('a'.repeat(400)).length, 300);
        assert.equal(t.shorten('first\nsecond'), 'first');
        assert.match(t.exceptionDetailsUrl('https://portal.azure.com', AI_API, 'i1', NOW), /^https:\/\/portal\.azure\.com\/#blade\/AppInsightsExtension\/DetailsV2Blade\/DataModel\/.*ComponentId\/.*ai-api/);
        assert.equal(t.exceptionDetailsUrl('https://portal.azure.com', 'not-an-id', 'i1', NOW), null);
    });
});
