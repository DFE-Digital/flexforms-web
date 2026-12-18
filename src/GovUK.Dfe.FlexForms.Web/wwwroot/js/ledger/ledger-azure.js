// Ledger: optional "Sign in to Azure". When Ledger:AzureSignIn is set, the SuperAdmin signs in to Microsoft Entra in a
// popup (MSAL, auth code + PKCE, no secret) and this script reads Application Insights and Azure Monitor directly from
// the browser with *their* account, so each person sees what Azure lets them see. Tokens stay in this tab's
// sessionStorage; they are never sent to Web or the API.
//
// The API still answers every section. When signed in, enrich() replaces only the Azure-read parts of its answer
// (telemetry, exceptions, metrics) with the user's own reads, using the same queries and rules as the API's
// LedgerMonitoring code. Anything that fails leaves the API's data in place with the user's error as the source note.
// CSP: no inline script, no innerHTML; reads go to https hosts (connect-src https:).
(function () {
    'use strict';

    var LOGS = 'https://api.loganalytics.io';
    var ARM = 'https://management.azure.com';
    var SCOPES = {
        logs: ['https://api.loganalytics.io/Data.Read'],
        arm: ['https://management.azure.com/user_impersonation']
    };
    var TIMEOUT_MS = 20000;

    // ---------- Queries (kept in step with the API's LedgerMonitoring monitors) ----------

    var Q = {
        // PlatformServicesMonitor.TelemetryQuery
        telemetry:
            'union\n' +
            '    (requests | summarize requests = count(), failed = countif(success == false), lastSeen = max(timestamp) by cloud_RoleName),\n' +
            '    (exceptions | summarize exceptions = count(), lastSeen = max(timestamp) by cloud_RoleName)\n' +
            '| summarize requests = sum(requests), failed = sum(failed), exceptions = sum(exceptions), lastSeen = max(lastSeen) by cloud_RoleName',
        // PlatformExceptionsMonitor
        recent:
            'exceptions\n' +
            '| project timestamp, itemId, problemId, type, outerMessage, cloud_RoleName, operation_Name, operation_Id,\n' +
            '          tenantId = tostring(customDimensions["TenantId"])\n' +
            '| order by timestamp desc\n' +
            '| take 50',
        groups:
            'exceptions\n' +
            '| summarize total = count(), lastSeen = max(timestamp), type = take_any(type), message = take_any(outerMessage),\n' +
            '            roles = make_set(cloud_RoleName, 5), tenants = make_set(tostring(customDimensions["TenantId"]), 10)\n' +
            '            by problemId\n' +
            '| top 20 by total desc',
        series: function (bin) { return 'exceptions\n| summarize total = count() by bucket = bin(timestamp, ' + bin + ')'; },
        // PlatformTenantTelemetryMonitor
        errors:
            'let reqs = requests | extend tenant = tostring(customDimensions["TenantId"]);\n' +
            'let notify = dependencies\n' +
            '    | where success == false and (target contains "notifications.service.gov.uk" or name contains "notifications.service.gov.uk")\n' +
            '    | extend tenant = tostring(customDimensions["TenantId"])\n' +
            '    | summarize notifyFailures = count() by tenant;\n' +
            'let errors = exceptions | extend tenant = tostring(customDimensions["TenantId"]) | summarize exceptions = count() by tenant;\n' +
            'reqs\n' +
            '| summarize requests = count(), failed = countif(success == false), p95 = percentile(duration, 95) by tenant\n' +
            '| join kind=fullouter errors on tenant\n' +
            '| join kind=fullouter notify on tenant\n' +
            '| project tenant = coalesce(tenant, tenant1, tenant2), requests = coalesce(requests, 0), failed = coalesce(failed, 0), p95,\n' +
            '          exceptions = coalesce(exceptions, 0), notifyFailures = coalesce(notifyFailures, 0)',
        slow:
            'requests\n' +
            '| where isnotempty(tostring(customDimensions["TenantId"]))\n' +
            '| summarize requests = count(), failed = countif(success == false), p95 = percentile(duration, 95) by name\n' +
            '| where requests >= 5\n' +
            '| top 10 by p95 desc',
        signIns:
            'requests\n' +
            '| where url contains "/tokens/exchange"\n' +
            '| extend tenant = tostring(customDimensions["TenantId"])\n' +
            '| summarize exchanges = count(), refused = countif(resultCode in ("401", "403")), failed = countif(toint(resultCode) >= 500) by tenant',
        // PlatformScanningMonitor
        outcomes:
            'traces\n' +
            '| where message startswith "File is clean" or message startswith "File is infected" or message startswith "File scan result unknown"\n' +
            '| extend fileId = tostring(customDimensions["FileId"]),\n' +
            '         outcome = case(message startswith "File is infected", "infected", message startswith "File is clean", "clean", "error")\n' +
            '| summarize clean = dcountif(fileId, outcome == "clean"), infected = dcountif(fileId, outcome == "infected"),\n' +
            '            errors = dcountif(fileId, outcome == "error")',
        infected:
            'traces\n' +
            '| where message startswith "File is infected"\n' +
            '| project timestamp, fileId = tostring(customDimensions["FileId"]), tenantId = tostring(customDimensions["TenantId"]),\n' +
            '          malware = tostring(customDimensions["MalwareName"])\n' +
            '| order by timestamp desc\n' +
            '| take 20'
    };

    // ---------- Pure helpers (exported for tests) ----------

    var HOUR = 3600000;

    function AzureReadError(state, message) {
        var e = new Error(message);
        e.state = state;
        return e;
    }

    function iso(ms) { return new Date(ms).toISOString().replace(/\.\d{3}Z$/, 'Z'); }

    function shorten(text, max) {
        max = max || 300;
        if (!text || !String(text).trim()) return null;
        var line = String(text).split('\n')[0].trim();
        return line.length <= max ? line : line.substring(0, max - 1) + '…';
    }

    // The first table of a Log Analytics answer as objects keyed by column name.
    function rowsOf(json) {
        var t = json && json.tables && json.tables[0];
        if (!t) return [];
        var cols = t.columns.map(function (c) { return c.name; });
        return t.rows.map(function (r) {
            var o = {};
            cols.forEach(function (c, i) { o[c] = r[i]; });
            return o;
        });
    }

    function num(v) { var n = Number(v); return isFinite(n) ? n : 0; }
    function isGuid(v) { return typeof v === 'string' && /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(v); }
    function set(v) { return Array.isArray(v) ? v : (typeof v === 'string' ? safeParse(v) : []); }
    function safeParse(s) { try { var v = JSON.parse(s); return Array.isArray(v) ? v : []; } catch (e) { return []; } }

    // One state for several reads of the same kind (as the API's services and scanning monitors combine them).
    function combine(name, results) {
        var failed = results.filter(function (r) { return r.error; });
        if (failed.length === 0) return { name: name, state: 'Ok', detail: null };
        return {
            name: name,
            state: failed.length === results.length ? failed[0].error.state : 'Ok',
            detail: failed.map(function (f) { return f.label + ': ' + f.error.message; }).join(' ')
        };
    }

    function stateOf(name, err) { return { name: name, state: err.state || 'Unavailable', detail: err.message }; }

    var Windows = {
        '1h': { length: HOUR, bucket: 5 * 60000, bin: '5m' },
        '24h': { length: 24 * HOUR, bucket: HOUR, bin: '1h' },
        '7d': { length: 7 * 24 * HOUR, bucket: 24 * HOUR, bin: '1d' }
    };

    // PlatformExceptionsMonitor.Buckets: counts per bucket from the window's start, oldest first.
    function buckets(rowSets, from, to, bucket) {
        var start = from - (from % bucket);
        var count = Math.max(Math.ceil((to - start) / bucket), 1);
        var values = new Array(count).fill(0);
        rowSets.forEach(function (rows) {
            rows.forEach(function (r) {
                if (!r.bucket) return;
                var i = Math.floor((new Date(r.bucket).getTime() - start) / bucket);
                if (i >= 0 && i < count) values[i] += num(r.total);
            });
        });
        return values.map(function (v, i) { return { bucketStartUtc: new Date(start + bucket * i).toISOString(), value: v }; });
    }

    function hourCeiling(ms) { return Math.ceil(ms / HOUR) * HOUR; }

    // LedgerMonitoringAssessment.HourlySeries: 24 hourly points ending at the current hour for one metric and topic.
    function hourlySeries(series, metric, topic, now) {
        var end = hourCeiling(now);
        var values = new Array(24).fill(0);
        var t = topic.toLowerCase();
        series.forEach(function (s) {
            if (s.metric.toLowerCase() !== metric.toLowerCase()) return;
            var entity = (s.entity || '').toLowerCase();
            if (entity !== t && entity.indexOf(t + '/') !== 0) return;
            s.points.forEach(function (p) {
                var index = 23 - Math.floor((end - p.at) / HOUR - 1e-9);
                if (index >= 0 && index < 24) values[index] += Math.round(p.total);
            });
        });
        return values.map(function (v, i) { return { bucketStartUtc: new Date(end + (i - 24) * HOUR).toISOString(), value: v }; });
    }

    // Azure Monitor metrics answer → [{ metric, entity, points: [{ at, total }] }].
    function metricSeries(json) {
        var out = [];
        ((json && json.value) || []).forEach(function (m) {
            var name = m.name && m.name.value;
            (m.timeseries || []).forEach(function (ts) {
                var entity = null;
                (ts.metadatavalues || []).forEach(function (md) {
                    if (md.name && String(md.name.value).toLowerCase() === 'entityname') entity = md.value;
                });
                out.push({
                    metric: name || '', entity: entity,
                    points: (ts.data || []).map(function (p) { return { at: new Date(p.timeStamp).getTime(), total: num(p.total) }; })
                        .filter(function (p) { return isFinite(p.at); })
                });
            });
        });
        return out;
    }

    function parseResourceId(id) {
        var parts = String(id || '').replace(/^\/+|\/+$/g, '').split('/');
        function part(key) {
            for (var i = 0; i < parts.length - 1; i++) if (parts[i].toLowerCase() === key.toLowerCase()) return parts[i + 1];
            return null;
        }
        var sub = part('subscriptions'), rg = part('resourceGroups'), name = parts[parts.length - 1];
        return sub && rg && name ? { subscription: sub, resourceGroup: rg, name: name } : null;
    }

    function exceptionDetailsUrl(portal, resourceId, itemId, timestamp) {
        var r = parseResourceId(resourceId);
        if (!itemId || !r) return null;
        var model = JSON.stringify({ eventId: itemId, timestamp: new Date(timestamp).toISOString(), cosmosEnabled: false });
        var component = JSON.stringify({ Name: r.name, ResourceGroup: r.resourceGroup, SubscriptionId: r.subscription });
        return portal.replace(/\/+$/, '') + '/#blade/AppInsightsExtension/DetailsV2Blade/DataModel/' +
            encodeURIComponent(model) + '/ComponentId/' + encodeURIComponent(component);
    }

    // LedgerMonitoringAssessment.LogsQueryUrl. Null where the browser cannot gzip (no CompressionStream).
    function logsQueryUrl(portal, resourceId, query, from, to) {
        if (typeof CompressionStream === 'undefined' || typeof Response === 'undefined') return Promise.resolve(null);
        var stream = new Blob([new TextEncoder().encode(query)]).stream().pipeThrough(new CompressionStream('gzip'));
        return new Response(stream).arrayBuffer().then(function (buf) {
            var bin = '';
            new Uint8Array(buf).forEach(function (b) { bin += String.fromCharCode(b); });
            var span = new Date(from).toISOString() + '/' + new Date(to).toISOString();
            return portal.replace(/\/+$/, '') + '/#blade/Microsoft_Azure_Monitoring_Logs/LogsBlade/resourceId/' +
                encodeURIComponent(resourceId) + '/source/LogsBlade.AnalyticsShareLinkToQuery/q/' + encodeURIComponent(btoa(bin)) +
                '/timespan/' + encodeURIComponent(span);
        }, function () { return null; });
    }

    var Pass = 'Pass', Warn = 'Warn', Fail = 'Fail';
    var rank = { Fail: 0, Warn: 1 };
    function byStatus(a, b) { return (rank[a.status] !== undefined ? rank[a.status] : 2) - (rank[b.status] !== undefined ? rank[b.status] : 2); }

    // PlatformTenantTelemetryMonitor.TenantRows
    function tenantRows(rows, tenantName) {
        var untagged = 0, out = [];
        rows.forEach(function (r) {
            var requests = num(r.requests);
            if (!isGuid(r.tenant)) { untagged += requests; return; }
            var failed = num(r.failed), notify = num(r.notifyFailures);
            var rate = requests === 0 ? 0 : failed / requests;
            var status = requests >= 20 && rate >= 0.10 ? Fail : (requests >= 20 && rate >= 0.02) || notify > 0 ? Warn : Pass;
            out.push({
                tenantId: r.tenant, tenantName: tenantName(r.tenant) || r.tenant, requests: requests, failedRequests: failed,
                failureRate: Math.round(rate * 10000) / 10000, p95Ms: r.p95 === null || r.p95 === undefined ? null : Math.round(num(r.p95)),
                exceptions: num(r.exceptions), notifyFailures: notify, status: status
            });
        });
        out.sort(function (a, b) {
            return byStatus(a, b) || (b.failedRequests - a.failedRequests) || a.tenantName.localeCompare(b.tenantName, 'en', { sensitivity: 'base' });
        });
        return { rows: out, untagged: untagged };
    }

    // PlatformTenantTelemetryMonitor.ReadSignInsAsync status for one tenant with counts.
    function signInStatus(exchanges, refused, failed, locked) {
        if (failed > 0) return Fail;
        if ((exchanges >= 10 && refused / exchanges >= 0.2) || locked > 0) return Warn;
        return Pass;
    }

    // ---------- Merging the user's reads into the API's section data ----------

    function enrichServices(data, ctx) {
        var resources = ctx.targets.applicationInsights;
        if (!resources.length) return Promise.resolve(data);
        var now = Date.now();
        return Promise.all(resources.map(function (r) {
            return ctx.logs(r.resourceId, Q.telemetry, now - HOUR, now)
                .then(function (rows) { return { label: r.name, rows: rows }; }, function (e) { return { label: r.name, error: e }; });
        })).then(function (reads) {
            var byRole = {};
            reads.forEach(function (read) {
                (read.rows || []).forEach(function (row) {
                    var role = row.cloud_RoleName;
                    if (!role) return;
                    var key = role.toLowerCase(), prev = byRole[key];
                    var seen = row.lastSeen || null;
                    byRole[key] = prev ? {
                        requests: prev.requests + num(row.requests), failedRequests: prev.failedRequests + num(row.failed),
                        exceptions: prev.exceptions + num(row.exceptions),
                        lastSeenUtc: !prev.lastSeenUtc || (seen && seen > prev.lastSeenUtc) ? seen : prev.lastSeenUtc
                    } : { requests: num(row.requests), failedRequests: num(row.failed), exceptions: num(row.exceptions), lastSeenUtc: seen };
                });
            });
            var telemetry = combine('Application Insights', reads);
            var roles = {};
            ctx.targets.services.forEach(function (s) { if (s.roleName) roles[s.key] = s.roleName.toLowerCase(); });
            var services = data.services.map(function (svc) {
                var role = roles[svc.key];
                if (!role) return svc;
                var t = byRole[role] || (telemetry.state === 'Ok' ? { requests: 0, failedRequests: 0, exceptions: 0, lastSeenUtc: null } : svc.telemetry);
                var copy = Object.assign({}, svc, { telemetry: t });
                // Same rule as the API: 5+ failed requests over 5% of the last hour warns a service whose check passed.
                if (t && copy.status === Pass && t.failedRequests >= 5 && t.requests > 0 && t.failedRequests / t.requests > 0.05) copy.status = Warn;
                return copy;
            });
            return Object.assign({}, data, { telemetry: telemetry, services: services });
        });
    }

    function enrichBus(data, ctx) {
        var id = ctx.targets.serviceBusResourceId;
        if (!id) return Promise.resolve(data);
        var now = Date.now(), to = hourCeiling(now);
        return ctx.metrics(id, ['IncomingMessages', 'OutgoingMessages'], to - 24 * HOUR, to).then(function (series) {
            var topics = data.topics.map(function (t) {
                var published = hourlySeries(series, 'IncomingMessages', t.name, now);
                var delivered = hourlySeries(series, 'OutgoingMessages', t.name, now);
                function sum(points) { return points.reduce(function (a, p) { return a + p.value; }, 0); }
                return Object.assign({}, t, {
                    publishedSeries: published, deliveredSeries: delivered,
                    published1h: published[23].value, published24h: sum(published),
                    delivered1h: delivered[23].value, delivered24h: sum(delivered)
                });
            });
            return Object.assign({}, data, { topics: topics, metrics: { name: 'Azure Monitor', state: 'Ok', detail: null } });
        }, function (e) {
            return Object.assign({}, data, { metrics: stateOf('Azure Monitor', e) });
        });
    }

    function enrichExceptions(data, ctx) {
        var resources = ctx.targets.applicationInsights;
        if (!resources.length) return Promise.resolve(data);
        var range = Windows[data.range] ? data.range : '24h';
        var w = Windows[range], to = Date.now(), from = to - w.length;
        var portal = ctx.targets.portalBaseUrl || 'https://portal.azure.com';

        return Promise.all(resources.map(function (r) {
            return Promise.all([
                ctx.logs(r.resourceId, Q.recent, from, to),
                ctx.logs(r.resourceId, Q.groups, from, to),
                ctx.logs(r.resourceId, Q.series(w.bin), from, to)
            ]).then(function (t) { return { label: r.name, resource: r, recent: t[0], groups: t[1], series: t[2] }; },
                function (e) { return { label: r.name, resource: r, error: e }; });
        })).then(function (reads) {
            var ok = reads.filter(function (r) { return !r.error; });
            var sources = reads.map(function (r) { return r.error ? stateOf(r.label, r.error) : { name: r.label, state: 'Ok', detail: null }; });

            var recent = [];
            ok.forEach(function (r) {
                r.recent.forEach(function (row) {
                    var at = row.timestamp || new Date(to).toISOString();
                    var tenantId = isGuid(row.tenantId) ? row.tenantId : null;
                    recent.push({
                        timestampUtc: at, source: r.label, role: row.cloud_RoleName || null, problemId: row.problemId || null,
                        type: row.type || null, message: shorten(row.outerMessage), operation: row.operation_Name || null,
                        operationId: row.operation_Id || null, tenantId: tenantId, tenantName: tenantId ? ctx.tenantName(tenantId) : null,
                        detailsUrl: exceptionDetailsUrl(portal, r.resource.resourceId, row.itemId, at)
                    });
                });
            });
            recent.sort(function (a, b) { return a.timestampUtc < b.timestampUtc ? 1 : -1; });
            recent = recent.slice(0, 50);

            var groups = [];
            ok.forEach(function (r) {
                r.groups.forEach(function (row) {
                    var names = [];
                    set(row.tenants).forEach(function (t) {
                        if (!isGuid(t)) return;
                        var n = ctx.tenantName(t) || t;
                        if (names.indexOf(n) === -1) names.push(n);
                    });
                    groups.push({
                        source: r.label, problemId: row.problemId || null, type: row.type || null, message: shorten(row.message),
                        count: num(row.total), roles: set(row.roles), tenantNames: names, lastSeenUtc: row.lastSeen || new Date(to).toISOString(),
                        detailsUrl: null, _resourceId: r.resource.resourceId
                    });
                });
            });
            groups.sort(function (a, b) { return b.count - a.count; });
            groups = groups.slice(0, 20);

            var total = ok.reduce(function (sum, r) { return sum + r.series.reduce(function (a, row) { return a + num(row.total); }, 0); }, 0);
            var series = buckets(ok.map(function (r) { return r.series; }), from, to, w.bucket);

            return Promise.all(groups.map(function (g) {
                var id = g._resourceId;
                delete g._resourceId;
                if (!g.problemId) return null;
                var q = 'exceptions\n| where problemId == "' + g.problemId.replace(/\\/g, '\\\\').replace(/"/g, '\\"') + '"\n| order by timestamp desc';
                return logsQueryUrl(portal, id, q, from, to).then(function (url) { g.detailsUrl = url; });
            })).then(function () {
                return Object.assign({}, data, {
                    generatedAtUtc: new Date(to).toISOString(), range: range,
                    fromUtc: new Date(from).toISOString(), toUtc: new Date(to).toISOString(),
                    sources: sources, total: total, series: series, groups: groups, recent: recent
                });
            });
        });
    }

    function enrichTenantErrors(data, ctx) {
        var api = ctx.targets.applicationInsights[0];
        if (!api) return Promise.resolve(data);
        var range = Windows[data.range] ? data.range : '24h';
        var to = Date.now(), from = to - Windows[range].length;
        return Promise.all([ctx.logs(api.resourceId, Q.errors, from, to), ctx.logs(api.resourceId, Q.slow, from, to)]).then(function (t) {
            var shaped = tenantRows(t[0], ctx.tenantName);
            var slow = t[1].map(function (r) {
                return { operation: shorten(r.name, 200) || '(unnamed)', requests: num(r.requests), failedRequests: num(r.failed), p95Ms: Math.round(num(r.p95)) };
            });
            return Object.assign({}, data, {
                generatedAtUtc: new Date(to).toISOString(), range: range,
                sources: [{ name: 'Application Insights', state: 'Ok', detail: null }],
                tenants: shaped.rows, slowOperations: slow, untaggedRequests: shaped.untagged
            });
        }, function (e) {
            return Object.assign({}, data, { sources: [stateOf('Application Insights', e)] });
        });
    }

    function enrichSignIns(data, ctx) {
        var api = ctx.targets.applicationInsights[0];
        if (!api) return Promise.resolve(data);
        var to = Date.now();
        return ctx.logs(api.resourceId, Q.signIns, to - 24 * HOUR, to).then(function (rows) {
            var counts = {};
            rows.forEach(function (r) { if (isGuid(r.tenant)) counts[r.tenant.toLowerCase()] = r; });
            var tenants = data.tenants.map(function (t) {
                var c = counts[String(t.tenantId).toLowerCase()] || {};
                var ex = num(c.exchanges), refused = num(c.refused), failed = num(c.failed);
                return Object.assign({}, t, { exchanges: ex, refused: refused, failed: failed, status: signInStatus(ex, refused, failed, num(t.lockedAccounts)) });
            });
            tenants.sort(function (a, b) {
                return byStatus(a, b) || (num(b.refused) - num(a.refused)) || a.tenantName.localeCompare(b.tenantName, 'en', { sensitivity: 'base' });
            });
            return Object.assign({}, data, { telemetry: { name: 'Application Insights', state: 'Ok', detail: null }, tenants: tenants });
        }, function (e) {
            return Object.assign({}, data, { telemetry: stateOf('Application Insights', e) });
        });
    }

    function enrichScanning(data, ctx) {
        var resources = ctx.targets.applicationInsights;
        if (!resources.length) return Promise.resolve(data);
        var to = Date.now(), from = to - 24 * HOUR;
        return Promise.all(resources.map(function (r) {
            return Promise.all([ctx.logs(r.resourceId, Q.outcomes, from, to), ctx.logs(r.resourceId, Q.infected, from, to)])
                .then(function (t) { return { label: r.name, outcomes: t[0], infected: t[1] }; }, function (e) { return { label: r.name, error: e }; });
        })).then(function (reads) {
            var telemetry = combine('Application Insights', reads);
            var ok = reads.filter(function (r) { return !r.error; });
            if (!ok.length) return Object.assign({}, data, { telemetry: telemetry });
            // Both consumers log each result in their own resource: take the largest count, not the sum.
            function max(col) {
                return Math.max.apply(null, ok.map(function (r) { return r.outcomes.reduce(function (a, row) { return a + num(row[col]); }, 0); }));
            }
            var first = {};
            ok.forEach(function (r) {
                r.infected.forEach(function (row) {
                    var key = row.fileId || Math.random().toString(36);
                    var tenantId = isGuid(row.tenantId) ? row.tenantId : null;
                    var item = { timestampUtc: row.timestamp, tenantId: tenantId, tenantName: tenantId ? ctx.tenantName(tenantId) : null, malwareName: shorten(row.malware, 120) };
                    if (!first[key] || item.timestampUtc < first[key].timestampUtc) first[key] = item;
                });
            });
            var recent = Object.keys(first).map(function (k) { return first[k]; })
                .sort(function (a, b) { return a.timestampUtc < b.timestampUtc ? 1 : -1; }).slice(0, 20);
            return Object.assign({}, data, { telemetry: telemetry, clean: max('clean'), infected: max('infected'), errors: max('errors'), recentInfected: recent });
        });
    }

    var enrichers = {
        services: enrichServices, bus: enrichBus, exceptions: enrichExceptions,
        terrors: enrichTenantErrors, signins: enrichSignIns, scanning: enrichScanning
    };

    // ---------- Public object ----------

    var listeners = [];
    var api = {
        configured: false,
        signedIn: false,
        needsSignIn: false,
        accountName: null,
        ready: Promise.resolve(),
        onChange: function (fn) { listeners.push(fn); },
        signIn: function () { return Promise.resolve(); },
        signOut: function () { return Promise.resolve(); },
        enrich: function (key, data) { return Promise.resolve(data); },
        _test: {
            Q: Q, rowsOf: rowsOf, shorten: shorten, buckets: buckets, hourlySeries: hourlySeries, metricSeries: metricSeries,
            tenantRows: tenantRows, signInStatus: signInStatus, combine: combine, exceptionDetailsUrl: exceptionDetailsUrl,
            enrichers: enrichers
        }
    };
    window.LedgerAzure = api;

    function changed() { listeners.forEach(function (fn) { try { fn(api); } catch (e) { /* a listener never breaks sign-in */ } }); }

    var root = document.getElementById('ledger');
    var clientId = root && root.getAttribute('data-azure-client-id');
    var tenantId = root && root.getAttribute('data-azure-tenant-id');
    var redirectUri = root && root.getAttribute('data-azure-redirect-url');
    var targetsUrl = root && root.getAttribute('data-targets-url');
    if (!clientId || !tenantId || !redirectUri || !window.msal || !window.msal.createStandardPublicClientApplication) return;

    api.configured = true;
    var pca = null;
    var targetsPromise = null;

    function account() { return pca && (pca.getActiveAccount() || pca.getAllAccounts()[0]) || null; }

    function setAccount(acc) {
        if (pca && acc) pca.setActiveAccount(acc);
        api.signedIn = !!acc;
        api.accountName = acc ? (acc.name || acc.username) : null;
        if (acc) api.needsSignIn = false;
    }

    api.ready = window.msal.createStandardPublicClientApplication({
        auth: {
            clientId: clientId,
            authority: 'https://login.microsoftonline.com/' + tenantId,
            redirectUri: redirectUri,
            postLogoutRedirectUri: redirectUri
        },
        // This tab only: closing it signs the Ledger out of Azure.
        cache: { cacheLocation: 'sessionStorage' }
    }).then(function (client) {
        pca = client;
        setAccount(account());
        changed();
    }, function () {
        api.configured = false;
        changed();
    });

    api.signIn = function () {
        return api.ready.then(function () {
            if (!pca) throw new Error('Azure sign-in is not available.');
            return pca.loginPopup({ scopes: SCOPES.logs, extraScopesToConsent: SCOPES.arm, prompt: 'select_account' });
        }).then(function (result) {
            setAccount(result.account);
            changed();
        });
    };

    api.signOut = function () {
        return api.ready.then(function () {
            var acc = account();
            setAccount(null);
            changed();
            // Forget this tab's tokens; the Microsoft session itself is left alone (no popup).
            if (pca && acc) return pca.clearCache({ account: acc });
        });
    };

    function token(kind) {
        var acc = account();
        if (!acc) return Promise.reject(AzureReadError('NotConfigured', 'Sign in to Azure to read this with your own account.'));
        return pca.acquireTokenSilent({ scopes: SCOPES[kind], account: acc }).then(function (r) { return r.accessToken; }, function (e) {
            if (e instanceof window.msal.InteractionRequiredAuthError || (e && /interaction_required|login_required|consent_required/.test(e.errorCode || ''))) {
                if (!api.needsSignIn) { api.needsSignIn = true; changed(); }
                throw AzureReadError('Forbidden', 'Your Azure sign-in has expired. Use "Sign in to Azure" again.');
            }
            throw AzureReadError('Unavailable', 'Could not get an Azure token for your account.');
        });
    }

    function call(kind, url, init, what) {
        return token(kind).then(function (accessToken) {
            var controller = new AbortController();
            var timer = setTimeout(function () { controller.abort(); }, TIMEOUT_MS);
            var headers = Object.assign({ 'Authorization': 'Bearer ' + accessToken, 'Accept': 'application/json' }, (init && init.headers) || {});
            return fetch(url, Object.assign({}, init, { headers: headers, signal: controller.signal, credentials: 'omit' })).then(function (res) {
                clearTimeout(timer);
                if (res.status === 401 || res.status === 403)
                    throw AzureReadError('Forbidden', what + ' refused your Azure account (HTTP ' + res.status + '). It needs Reader or Monitoring Reader on the resource.');
                if (res.status === 404) throw AzureReadError('Unavailable', what + ' did not find the resource, or your account cannot see it.');
                if (!res.ok) throw AzureReadError('Unavailable', what + ' answered HTTP ' + res.status + '.');
                return res.json();
            }, function (e) {
                clearTimeout(timer);
                throw AzureReadError('Unavailable', e && e.name === 'AbortError' ? what + ' did not answer in time.' : what + ' could not be read.');
            });
        });
    }

    function logs(resourceId, query, from, to) {
        return call('logs', LOGS + '/v1' + resourceId + '/query', {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({ query: query, timespan: iso(from) + '/' + iso(to) })
        }, 'Application Insights').then(rowsOf);
    }

    function metrics(resourceId, names, from, to) {
        var q = [
            'api-version=2023-10-01',
            'metricnames=' + encodeURIComponent(names.join(',')),
            'aggregation=Total',
            'interval=PT1H',
            'timespan=' + encodeURIComponent(iso(from) + '/' + iso(to)),
            'top=200',
            '$filter=' + encodeURIComponent("EntityName eq '*'")
        ];
        return call('arm', ARM + resourceId + '/providers/Microsoft.Insights/metrics?' + q.join('&'), { method: 'GET' }, 'Azure Monitor').then(metricSeries);
    }

    function targets() {
        if (!targetsPromise) {
            targetsPromise = fetch(targetsUrl, { credentials: 'same-origin', headers: { 'Accept': 'application/json' } }).then(function (res) {
                if (!res.ok || (res.headers.get('content-type') || '').indexOf('application/json') === -1) throw new Error('targets');
                return res.json();
            }).then(function (t) {
                return {
                    applicationInsights: (t.applicationInsights || []).filter(function (r) { return r && r.resourceId; }),
                    serviceBusResourceId: t.serviceBusResourceId || null,
                    services: t.services || [],
                    portalBaseUrl: t.portalBaseUrl || 'https://portal.azure.com'
                };
            }).catch(function (e) { targetsPromise = null; throw e; });
        }
        return targetsPromise;
    }

    // Replaces the Azure-read parts of one section's API answer with reads made as the signed-in user.
    // Never rejects: on any failure the API's answer is returned unchanged.
    api.enrich = function (key, data, ctx) {
        var fn = enrichers[key];
        if (!fn || !data || !api.signedIn) return Promise.resolve(data);
        return targets().then(function (t) {
            return fn(data, { targets: t, logs: logs, metrics: metrics, tenantName: (ctx && ctx.tenantName) || function () { return null; } });
        }).catch(function () { return data; });
    };
})();
