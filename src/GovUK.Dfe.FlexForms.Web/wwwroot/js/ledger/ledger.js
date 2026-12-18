// Ledger: SuperAdmin platform dashboard (/ledger). Read-only.
// Every section loads its own JSON handler with its own loading and error state, so a slow
// database or a failing call never blocks the rest of the page. The API caches one shared
// cross-tenant snapshot; "Refresh" asks it for a fresh one (refresh=true).
// CSP: no inline handlers and no innerHTML with data; every node is built with textContent.
(function () {
    'use strict';

    var root = document.getElementById('ledger');
    if (!root) return;

    var urls = {
        overview: root.getAttribute('data-overview-url'),
        tenants: root.getAttribute('data-tenants-url'),
        tenant: root.getAttribute('data-tenant-url'),
        health: root.getAttribute('data-health-url'),
        messaging: root.getAttribute('data-messaging-url'),
        services: root.getAttribute('data-services-url'),
        exceptions: root.getAttribute('data-exceptions-url'),
        changes: root.getAttribute('data-changes-url'),
        exportSettings: root.getAttribute('data-export-url'),
        deadLetters: root.getAttribute('data-deadletters-url'),
        prism: root.getAttribute('data-prism-url'),
        scanning: root.getAttribute('data-scanning-url'),
        expiries: root.getAttribute('data-expiries-url'),
        signIns: root.getAttribute('data-signins-url'),
        tenantErrors: root.getAttribute('data-tenanterrors-url'),
        versions: root.getAttribute('data-versions-url')
    };

    var state = {
        range: '7d',      // 24h, 7d, 30d or custom
        from: null,       // custom range, yyyy-MM-dd (UTC days, both included)
        to: null,
        tenants: null,
        overview: null,
        selectedId: null,
        search: '',
        hover: -1,
        tab: 'tenants',   // tenants or ops
        opsLoaded: false,
        xrange: '24h',    // exceptions: 1h, 24h or 7d
        trange: '24h',    // errors by tenant: 1h, 24h or 7d
        changes: { tenantId: '', from: '', to: '' }
    };

    var controllers = {};

    // Optional Azure sign-in (ledger-azure.js): reads the Azure parts of some sections as the signed-in user.
    var azure = window.LedgerAzure || { configured: false, signedIn: false, enrich: function (k, d) { return Promise.resolve(d); } };
    var azureCtx = {
        tenantName: function (id) {
            var list = (state.tenants && state.tenants.tenants) || [];
            var lower = String(id).toLowerCase();
            for (var i = 0; i < list.length; i++) if (String(list[i].tenantId).toLowerCase() === lower) return list[i].tenantName;
            return null;
        }
    };
    var tip = document.getElementById('lg-tip');
    var refreshButton = document.getElementById('lg-refresh');

    // ---------- DOM helpers ----------

    function h(tag, attrs, children) {
        var el = document.createElement(tag);
        if (attrs) {
            Object.keys(attrs).forEach(function (k) {
                var v = attrs[k];
                if (v === null || v === undefined || v === false) return;
                if (k === 'text') el.textContent = v;
                else if (k === 'class') el.className = v;
                else if (k.indexOf('on') === 0) el.addEventListener(k.substring(2), v);
                else el.setAttribute(k, v === true ? '' : v);
            });
        }
        (children || []).forEach(function (c) {
            if (c === null || c === undefined || c === false) return;
            el.appendChild(typeof c === 'string' || typeof c === 'number' ? document.createTextNode(String(c)) : c);
        });
        return el;
    }

    var SVG_NS = 'http://www.w3.org/2000/svg';
    function s(tag, attrs) {
        var el = document.createElementNS(SVG_NS, tag);
        Object.keys(attrs || {}).forEach(function (k) { el.setAttribute(k, attrs[k]); });
        return el;
    }

    function section(id) { return document.getElementById(id); }
    function body(id) { return section(id).querySelector('.lg-body'); }
    function setState(id, value) { section(id).setAttribute('data-state', value); }
    function clear(el) { while (el.firstChild) el.removeChild(el.firstChild); }

    function fmt(n) { return (n === null || n === undefined) ? '–' : Number(n).toLocaleString('en-GB'); }
    function plural(n, one, many) { return fmt(n) + ' ' + (n === 1 ? one : many); }

    function ago(iso) {
        if (!iso) return 'Never';
        var secs = Math.max(0, (Date.now() - new Date(iso).getTime()) / 1000);
        if (secs < 60) return 'Just now';
        if (secs < 3600) return Math.round(secs / 60) + ' min ago';
        if (secs < 86400) return Math.round(secs / 3600) + ' h ago';
        return Math.round(secs / 86400) + ' d ago';
    }

    function time(iso) {
        return new Date(iso).toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit', second: '2-digit' });
    }

    function bytes(n) {
        if (!n) return '0 B';
        var units = ['B', 'KB', 'MB', 'GB', 'TB'], i = 0;
        while (n >= 1024 && i < units.length - 1) { n /= 1024; i++; }
        return (i === 0 || n >= 10 || n % 1 === 0 ? Math.round(n) : n.toFixed(1)) + ' ' + units[i];
    }

    function statusLabel(st) { return st === 'Fail' ? 'Critical' : st === 'Warn' ? 'Warning' : 'OK'; }

    // ---------- Loading ----------

    // Fetches one section. A newer request for the same key aborts the older one.
    function fetchJson(key, url) {
        if (controllers[key]) controllers[key].abort();
        var controller = new AbortController();
        controllers[key] = controller;

        return fetch(url, {
            credentials: 'same-origin',
            headers: { 'Accept': 'application/json' },
            signal: controller.signal
        }).then(function (res) {
            var type = res.headers.get('content-type') || '';
            if (type.indexOf('application/json') === -1) {
                // A sign-in redirect returns HTML.
                throw new Error('Your session may have expired. Reload the page to sign in again.');
            }
            return res.json().then(function (data) {
                if (!res.ok) throw new Error((data && data.error) || ('Request failed (HTTP ' + res.status + ')'));
                return data;
            });
        }).finally(function () {
            if (controllers[key] === controller) delete controllers[key];
        });
    }

    function withQuery(url, params) {
        var parts = [];
        Object.keys(params).forEach(function (k) {
            if (params[k] !== undefined && params[k] !== null && params[k] !== false)
                parts.push(encodeURIComponent(k) + '=' + encodeURIComponent(params[k]));
        });
        return parts.length ? url + (url.indexOf('?') === -1 ? '?' : '&') + parts.join('&') : url;
    }

    function load(opts) {
        // A section this page does not render (an older layout) is skipped, not an error.
        if (!section(opts.id)) return Promise.resolve();
        var hasData = section(opts.id).getAttribute('data-state') !== 'loading'
            && body(opts.id).childNodes.length > 0;
        setState(opts.id, hasData ? 'refreshing' : 'loading');

        return fetchJson(opts.key, opts.url).then(function (data) {
            return azure.enrich(opts.key, data, azureCtx);
        }).then(function (data) {
            opts.render(data);
            setState(opts.id, 'ready');
        }, function (err) {
            if (err && err.name === 'AbortError') return;
            showError(opts.id, err, opts.retry);
            if (opts.failed) opts.failed();
        });
    }

    function showError(id, err, retry) {
        var target = body(id);
        clear(target);
        target.appendChild(h('div', { class: 'lg-error', role: 'alert' }, [
            h('span', { text: err && err.message ? err.message : 'Could not load this section.' }),
            h('button', { type: 'button', class: 'lg-btn', onclick: retry }, ['Try again'])
        ]));
        setState(id, 'ready');
    }

    function loadHealth(refresh) {
        return load({
            id: 'lg-health', key: 'health',
            url: withQuery(urls.health, { refresh: refresh }),
            render: renderHealth,
            retry: function () { loadHealth(true); }
        });
    }

    // One request feeds two sections (KPI tiles and chart).
    function loadOverview(refresh) {
        ['lg-overview', 'lg-chart'].forEach(function (id) {
            setState(id, body(id).childNodes.length ? 'refreshing' : 'loading');
        });
        var params = state.range === 'custom'
            ? { from: state.from, to: state.to, refresh: refresh }
            : { range: state.range, refresh: refresh };
        return fetchJson('overview', withQuery(urls.overview, params))
            .then(function (data) {
                state.overview = data;
                // Show the sections before drawing so the chart can measure its width.
                setState('lg-overview', 'ready'); renderKpis(data);
                setState('lg-chart', 'ready'); renderChart();
            }, function (err) {
                if (err && err.name === 'AbortError') return;
                ['lg-overview', 'lg-chart'].forEach(function (id) {
                    showError(id, err, function () { loadOverview(true); });
                });
            });
    }

    function loadTenants(refresh) {
        setState('lg-alerts', body('lg-alerts').childNodes.length ? 'refreshing' : 'loading');
        return load({
            id: 'lg-tenants', key: 'tenants',
            url: withQuery(urls.tenants, { refresh: refresh }),
            render: function (data) {
                state.tenants = data;
                renderTenants();
                renderAlerts();
                fillTenantFilter();
                setState('lg-alerts', 'ready');
                document.getElementById('lg-updated').textContent = 'Data from ' + time(data.generatedAtUtc);
            },
            retry: function () { loadTenants(true); },
            failed: function () {
                var target = body('lg-alerts');
                clear(target);
                target.appendChild(h('div', { class: 'lg-muted lg-small', text: 'Checks need the tenant list, which did not load.' }));
                setState('lg-alerts', 'ready');
            }
        });
    }

    function loadDetail(refresh) {
        if (!state.selectedId) { setState('lg-detail', 'empty'); return Promise.resolve(); }
        var id = state.selectedId;
        if (section('lg-detail').getAttribute('data-state') === 'empty') clear(body('lg-detail'));
        state.exportRefresh = !!refresh;   // the export block re-reads reporting on a manual Refresh too
        return load({
            id: 'lg-detail', key: 'detail',
            url: withQuery(urls.tenant, { id: id, refresh: refresh }),
            render: renderDetail,
            retry: function () { loadDetail(true); }
        });
    }

    function refreshAll() {
        refreshButton.disabled = true;
        // Only the visible tab (plus the health strip) is refreshed. Each tab's calls run in parallel;
        // the API shares one snapshot (tenants tab) or one cached read per monitor (Platform health tab).
        var work = state.tab === 'ops'
            ? [loadHealth(true), loadOps(true)]
            : [loadHealth(true), loadOverview(true), loadTenants(true), loadDetail(true)];
        Promise.all(work).finally(function () { refreshButton.disabled = false; });
    }

    // ---------- Health strip ----------

    function chip(status, label, note, title) {
        return h('span', { class: 'lg-chip', title: title }, [
            h('span', { class: 'lg-dot is-' + status, 'aria-hidden': 'true' }),
            h('span', { text: label }),
            note ? h('span', { class: 'lg-muted', text: note }) : null,
            h('span', { class: 'lg-visually-hidden', text: '(' + statusLabel(status) + ')' })
        ]);
    }

    function renderHealth(data) {
        var env = document.getElementById('lg-env');
        env.textContent = data.environment || '';
        env.hidden = !data.environment;

        var target = body('lg-health');
        clear(target);
        target.appendChild(chip('Pass', 'API', data.apiVersion ? 'v' + data.apiVersion : null));
        target.appendChild(chip('Pass', 'Config', data.configSource + ' · ' + plural(data.tenantCount, 'tenant', 'tenants'),
            data.lastCatalogueRefreshUtc ? 'Catalogue refreshed ' + ago(data.lastCatalogueRefreshUtc) : null));

        (data.databases || []).forEach(function (db) {
            var status = !db.reachable ? 'Fail' : 'Pass';
            var note;
            if (!db.reachable) note = db.error || 'Unreachable';
            else {
                note = db.latencyMs + ' ms';
                if (db.pendingOutboxMessages !== null && db.pendingOutboxMessages !== undefined) {
                    note += ' · outbox ' + fmt(db.pendingOutboxMessages);
                    var oldestMins = db.oldestOutboxMessageUtc ? (Date.now() - new Date(db.oldestOutboxMessageUtc).getTime()) / 60000 : 0;
                    if (oldestMins > 15) status = 'Warn';
                }
                // Every tenant database must have every migration: a pending one means a database was missed.
                if (db.pendingMigrations) {
                    note += ' · ' + plural(db.pendingMigrations, 'migration', 'migrations') + ' pending';
                    status = 'Warn';
                }
            }
            target.appendChild(chip(status, db.label, note, (db.tenantNames || []).join(', ') + (db.lastMigration ? ' · latest migration ' + db.lastMigration : '')));
        });
    }

    // ---------- KPIs ----------

    function delta(current, previous) {
        if (!previous) return current ? { text: 'New this period', cls: '' } : { text: 'No change', cls: '' };
        var pct = Math.round(((current - previous) / previous) * 100);
        if (pct === 0) return { text: 'Same as previous', cls: '' };
        return { text: (pct > 0 ? '▲ ' : '▼ ') + Math.abs(pct) + '% vs previous', cls: pct > 0 ? 'is-up' : 'is-down' };
    }

    function kpi(label, value, note, cls) {
        return h('div', { class: 'lg-kpi' }, [
            h('div', { class: 'lg-kpi-label', text: label }),
            h('div', { class: 'lg-kpi-value lg-num', text: value }),
            h('div', { class: 'lg-kpi-note ' + (cls || ''), text: note })
        ]);
    }

    function renderKpis(o) {
        var target = body('lg-overview');
        clear(target);
        var created = delta(o.applicationsCreated, o.previousApplicationsCreated);
        var submitted = delta(o.applicationsSubmitted, o.previousApplicationsSubmitted);
        var unavailable = (o.unavailableTenants || []).length;
        target.appendChild(h('div', { class: 'lg-kpis' }, [
            kpi('Tenants', fmt(o.tenantCount), unavailable ? unavailable + ' could not be read' : 'All readable', unavailable ? 'is-down' : ''),
            kpi('Active members', fmt(o.activeMemberCount), 'Across all tenants'),
            kpi('Tenant admins', fmt(o.tenantAdminCount), 'Active Admin memberships'),
            kpi('Live templates', fmt(o.liveTemplateCount), 'of ' + fmt(o.templateCount) + ' templates'),
            kpi('Apps created', fmt(o.applicationsCreated), created.text, created.cls),
            kpi('Apps submitted', fmt(o.applicationsSubmitted), submitted.text, submitted.cls)
        ]));
        if (unavailable) {
            target.appendChild(h('div', { class: 'lg-warnline', text: 'Numbers leave out: ' + o.unavailableTenants.join(', ') + '.' }));
        }
    }

    // ---------- Chart ----------

    function bucketLabel(iso, range) {
        var d = new Date(iso);
        if (range === '24h') return d.toLocaleString('en-GB', { weekday: 'short', hour: '2-digit', minute: '2-digit' });
        if (range === 'custom') return d.toLocaleDateString('en-GB', { weekday: 'short', day: 'numeric', month: 'short', year: 'numeric', timeZone: 'UTC' });
        return d.toLocaleDateString('en-GB', { weekday: 'short', day: 'numeric', month: 'short' });
    }

    function niceMax(v) {
        if (v <= 4) return 4;
        var p = Math.pow(10, Math.floor(Math.log10(v)));
        var m = v / p;
        return (m <= 1 ? 1 : m <= 2 ? 2 : m <= 5 ? 5 : 10) * p;
    }

    function renderChart() {
        var o = state.overview;
        var target = body('lg-chart');
        clear(target);
        if (!o) return;
        var series = o.series || [];
        var range = o.range;

        var wrap = h('div', { class: 'lg-chart', tabindex: '0', role: 'img',
            'aria-label': 'Applications created and submitted per ' + (range === '24h' ? 'hour' : 'day') + '. Use the arrow keys to read each point.' });
        target.appendChild(wrap);

        var width = Math.max(200, wrap.clientWidth || 700), height = 220, left = 36;
        var plotW = width - left;
        var max = niceMax(Math.max.apply(null, [1].concat(series.map(function (p) { return Math.max(p.created, p.submitted); }))));
        var n = series.length;
        var X = function (i) { return left + (n <= 1 ? plotW / 2 : (i / (n - 1)) * plotW); };
        var Y = function (v) { return height - 1 - (v / max) * (height - 12); };

        var svg = s('svg', { viewBox: '0 0 ' + width + ' ' + height, 'aria-hidden': 'true' });
        [0, 0.25, 0.5, 0.75, 1].forEach(function (f) {
            var y = Y(max * f);
            svg.appendChild(s('line', { x1: left, x2: width, y1: y, y2: y, class: f === 0 ? 'lg-base' : 'lg-grid' }));
            var label = s('text', { x: left - 8, y: y + 4, 'text-anchor': 'end', class: 'lg-ylab' });
            label.textContent = fmt(Math.round(max * f));
            svg.appendChild(label);
        });

        function points(key) { return series.map(function (p, i) { return X(i).toFixed(1) + ',' + Y(p[key]).toFixed(1); }).join(' '); }
        if (n > 0) {
            svg.appendChild(s('path', {
                d: 'M' + X(0) + ',' + Y(0) + ' L' + points('created').split(' ').join(' L') + ' L' + X(n - 1) + ',' + Y(0) + ' Z',
                fill: 'var(--lg-c1)', 'fill-opacity': '0.12'
            }));
            svg.appendChild(s('polyline', { points: points('created'), fill: 'none', stroke: 'var(--lg-c1)', 'stroke-width': '2', 'stroke-linejoin': 'round' }));
            svg.appendChild(s('polyline', { points: points('submitted'), fill: 'none', stroke: 'var(--lg-c2)', 'stroke-width': '2', 'stroke-linejoin': 'round' }));
        }
        var cross = s('line', { x1: 0, x2: 0, y1: 0, y2: height, class: 'lg-cross', opacity: '0' });
        var dotC = s('circle', { r: '4', fill: 'var(--lg-c1)', stroke: 'var(--lg-card)', 'stroke-width': '2', opacity: '0' });
        var dotS = s('circle', { r: '4', fill: 'var(--lg-c2)', stroke: 'var(--lg-card)', 'stroke-width': '2', opacity: '0' });
        svg.appendChild(cross); svg.appendChild(dotC); svg.appendChild(dotS);
        wrap.appendChild(svg);

        function show(i) {
            state.hover = i;
            if (i < 0 || i >= n) {
                [cross, dotC, dotS].forEach(function (e) { e.setAttribute('opacity', '0'); });
                tip.hidden = true;
                return;
            }
            var p = series[i], x = X(i);
            cross.setAttribute('x1', x); cross.setAttribute('x2', x); cross.setAttribute('opacity', '1');
            dotC.setAttribute('cx', x); dotC.setAttribute('cy', Y(p.created)); dotC.setAttribute('opacity', '1');
            dotS.setAttribute('cx', x); dotS.setAttribute('cy', Y(p.submitted)); dotS.setAttribute('opacity', '1');
            clear(tip);
            tip.appendChild(h('div', { class: 'lg-tip-title', text: bucketLabel(p.bucketStartUtc, range) }));
            tip.appendChild(h('div', { class: 'lg-tip-row' }, [h('span', { class: 'lg-swatch lg-c1' }), h('span', { class: 'lg-num', text: fmt(p.created) }), ' created']));
            tip.appendChild(h('div', { class: 'lg-tip-row' }, [h('span', { class: 'lg-swatch lg-c2' }), h('span', { class: 'lg-num', text: fmt(p.submitted) }), ' submitted']));
            tip.hidden = false;
            var rect = svg.getBoundingClientRect();
            var px = rect.left + (x / width) * rect.width;
            var tw = tip.offsetWidth;
            tip.style.left = Math.min(window.innerWidth - tw - 8, Math.max(8, px - tw / 2)) + 'px';
            tip.style.top = (rect.top - tip.offsetHeight - 8 < 8 ? rect.top + 8 : rect.top - tip.offsetHeight - 8) + 'px';
        }

        var hits = h('div', { class: 'lg-hits' });
        hits.style.left = left + 'px';
        hits.style.marginLeft = (n > 1 ? -(plotW / (n - 1)) / 2 : 0) + 'px';
        hits.style.right = (n > 1 ? -(plotW / (n - 1)) / 2 : 0) + 'px';
        series.forEach(function (_, i) {
            hits.appendChild(h('div', { onmouseenter: function () { show(i); } }));
        });
        hits.addEventListener('mouseleave', function () { show(-1); });
        wrap.appendChild(hits);

        wrap.addEventListener('keydown', function (e) {
            if (e.key === 'ArrowRight' || e.key === 'ArrowLeft') {
                e.preventDefault();
                var next = state.hover < 0 ? (e.key === 'ArrowRight' ? 0 : n - 1) : state.hover + (e.key === 'ArrowRight' ? 1 : -1);
                show(Math.max(0, Math.min(n - 1, next)));
            } else if (e.key === 'Escape') show(-1);
        });
        wrap.addEventListener('blur', function () { show(-1); });

        if (n > 0) {
            var axis = h('div', { class: 'lg-axis' }, [
                h('span', { text: bucketLabel(series[0].bucketStartUtc, range) }),
                h('span', { text: range === '24h' ? 'This hour' : range === 'custom' ? bucketLabel(series[n - 1].bucketStartUtc, range) : 'Today' })
            ]);
            axis.style.left = left + 'px';
            wrap.appendChild(axis);
        }

        // Table view of the same numbers for screen readers.
        // Wrapped: a table ignores the 1px box, and a long range would stretch the page.
        var table = h('table', null, [
            h('caption', { text: 'Applications per ' + (range === '24h' ? 'hour' : 'day') }),
            h('thead', null, [h('tr', null, [h('th', { text: 'Period' }), h('th', { text: 'Created' }), h('th', { text: 'Submitted' })])]),
            h('tbody', null, series.map(function (p) {
                return h('tr', null, [h('td', { text: bucketLabel(p.bucketStartUtc, range) }), h('td', { text: fmt(p.created) }), h('td', { text: fmt(p.submitted) })]);
            }))
        ]);
        target.appendChild(h('div', { class: 'lg-visually-hidden' }, [table]));
    }

    // ---------- Tenants ----------

    function sparkline(values) {
        var svg = s('svg', { viewBox: '0 0 200 36', preserveAspectRatio: 'none', class: 'lg-spark', 'aria-hidden': 'true' });
        var max = Math.max.apply(null, [1].concat(values || []));
        var n = (values || []).length;
        if (n > 1) {
            svg.appendChild(s('polyline', {
                points: values.map(function (v, i) { return (i / (n - 1) * 200).toFixed(1) + ',' + (34 - v / max * 30).toFixed(1); }).join(' '),
                fill: 'none', stroke: 'var(--lg-c1)', 'stroke-width': '2', 'vector-effect': 'non-scaling-stroke'
            }));
        }
        return svg;
    }

    function matches(t) {
        if (!state.search) return true;
        var q = state.search.toLowerCase();
        return t.tenantName.toLowerCase().indexOf(q) !== -1
            || (t.hostnames || []).some(function (x) { return x.toLowerCase().indexOf(q) !== -1; });
    }

    function renderTenants() {
        var target = body('lg-tenants');
        clear(target);
        if (!state.tenants) return;
        var list = (state.tenants.tenants || []).filter(matches);
        if (!list.length) {
            target.appendChild(h('div', { class: 'lg-nores', text: state.search ? 'No tenant matches "' + state.search + '".' : 'No tenants in the catalogue.' }));
            return;
        }
        var grid = h('div', { class: 'lg-cards' });
        list.forEach(function (t) {
            var stats = t.dataAvailable
                ? [
                    h('span', null, [h('b', { class: 'lg-num', text: fmt(t.activeMemberCount) }), ' members']),
                    h('span', null, [h('b', { class: 'lg-num', text: fmt(t.tenantAdminCount) }), ' admins']),
                    h('span', null, [h('b', { class: 'lg-num', text: fmt(t.liveTemplateCount) }), '/' + fmt(t.templateCount) + ' live']),
                    h('span', null, [h('b', { class: 'lg-num', text: fmt(t.applicationsLast30Days) }), ' apps (30d)'])
                ]
                : [h('span', { class: 'lg-muted', text: 'Database could not be read' })];
            grid.appendChild(h('button', {
                type: 'button',
                class: 'lg-tcard' + (t.tenantId === state.selectedId ? ' is-on' : ''),
                'aria-pressed': t.tenantId === state.selectedId ? 'true' : 'false',
                onclick: function () { select(t.tenantId); }
            }, [
                h('span', { class: 'lg-tcard-head' }, [
                    h('strong', { text: t.tenantName }),
                    h('span', { class: 'lg-status is-' + t.status, text: statusLabel(t.status) })
                ]),
                h('span', { class: 'lg-host', text: (t.hostnames && t.hostnames[0]) || 'No hostname',
                    title: (t.hostnames || []).join(', ') || null }),
                h('span', { class: 'lg-stats' }, stats),
                sparkline(t.dailyApplicationsLast14Days),
                h('span', { class: 'lg-muted lg-small', text: 'Last activity ' + ago(t.lastActivityUtc).toLowerCase() })
            ]));
        });
        target.appendChild(grid);
    }

    function renderAlerts() {
        var target = body('lg-alerts');
        clear(target);
        var rows = [];
        (state.tenants && state.tenants.tenants || []).forEach(function (t) {
            (t.issues || []).forEach(function (i) { rows.push({ tenant: t, issue: i }); });
        });
        rows.sort(function (a, b) {
            var rank = function (x) { return x.issue.severity === 'Fail' ? 0 : 1; };
            return rank(a) - rank(b) || a.tenant.tenantName.localeCompare(b.tenant.tenantName);
        });
        if (!rows.length) {
            target.appendChild(h('div', { class: 'lg-allclear' }, [h('span', { class: 'lg-dot is-Pass' }), 'All checks pass for every tenant.']));
            return;
        }
        var list = h('div', { class: 'lg-alerts' });
        rows.forEach(function (r) {
            list.appendChild(h('button', { type: 'button', class: 'lg-alert', title: r.issue.detail, onclick: function () { select(r.tenant.tenantId); } }, [
                h('span', { class: 'lg-badge is-' + r.issue.severity, text: r.issue.severity === 'Fail' ? 'CRIT' : 'WARN' }),
                h('span', null, [
                    h('div', { class: 'lg-alert-title', text: r.issue.title }),
                    h('div', { class: 'lg-alert-meta', text: r.tenant.tenantName + ' · ' + r.issue.detail })
                ])
            ]));
        });
        target.appendChild(list);
    }

    function select(id) {
        state.selectedId = id;
        updateHash();
        renderTenants();
        loadDetail(false);
        if (window.innerWidth < 960) section('lg-detail').scrollIntoView({ behavior: 'smooth', block: 'start' });
    }

    // ---------- Custom date range ----------

    var DAY = 864e5;
    var MAX_DAYS = 366;

    function todayUtc() { return new Date().toISOString().slice(0, 10); }
    function addDays(day, n) { return new Date(Date.parse(day + 'T00:00:00Z') + n * DAY).toISOString().slice(0, 10); }
    function isDay(value) { return /^\d{4}-\d{2}-\d{2}$/.test(value || '') && !isNaN(Date.parse(value + 'T00:00:00Z')); }
    function spanDays(from, to) { return Math.round((Date.parse(to + 'T00:00:00Z') - Date.parse(from + 'T00:00:00Z')) / DAY) + 1; }

    function dayLabel(day, withYear) {
        return new Date(day + 'T00:00:00Z').toLocaleDateString('en-GB',
            withYear ? { day: 'numeric', month: 'short', year: 'numeric', timeZone: 'UTC' } : { day: 'numeric', month: 'short', timeZone: 'UTC' });
    }

    /** Null when from..to is a range the API accepts, otherwise what to tell the user. */
    function validateRange(from, to) {
        if (!isDay(from) || !isDay(to)) return 'Enter both a from and a to date.';
        if (from > to) return 'The from date must be on or before the to date.';
        if (to > todayUtc()) return 'The to date cannot be in the future.';
        if (spanDays(from, to) > MAX_DAYS) return 'Choose a range of ' + MAX_DAYS + ' days or fewer.';
        return null;
    }

    var customForm = document.getElementById('lg-custom');
    var customPill = document.getElementById('lg-custom-pill');
    var fromInput = document.getElementById('lg-from');
    var toInput = document.getElementById('lg-to');
    var customError = document.getElementById('lg-custom-error');

    function showCustomPanel(open) {
        customForm.hidden = !open;
        customPill.setAttribute('aria-expanded', open ? 'true' : 'false');
        if (open) {
            var today = todayUtc();
            fromInput.max = today;
            toInput.max = today;
            fromInput.value = state.from || addDays(today, -89);
            toInput.value = state.to || today;
            customError.hidden = true;
            fromInput.focus();
        }
    }

    function markPills() {
        Array.prototype.forEach.call(document.querySelectorAll('.lg-pill[data-range]'), function (x) {
            var on = x.getAttribute('data-range') === state.range;
            x.classList.toggle('is-on', on);
            x.setAttribute('aria-pressed', on ? 'true' : 'false');
        });
        customPill.textContent = state.range === 'custom'
            ? dayLabel(state.from, state.from.slice(0, 4) !== state.to.slice(0, 4)) + ' – ' + dayLabel(state.to, true)
            : 'Custom';
    }

    function applyCustom(from, to) {
        var error = validateRange(from, to);
        if (error) {
            customError.textContent = error;
            customError.hidden = false;
            return;
        }
        state.range = 'custom';
        state.from = from;
        state.to = to;
        showCustomPanel(false);
        markPills();
        updateHash();
        loadOverview(false);
    }

    function updateHash() {
        var parts = [];
        if (state.range === 'custom') parts.push('from=' + state.from, 'to=' + state.to);
        else if (state.range !== '7d') parts.push('range=' + state.range);
        if (state.selectedId) parts.push('tenant=' + state.selectedId);
        if (state.tab === 'ops') parts.push('tab=ops');
        if (state.xrange !== '24h') parts.push('xrange=' + state.xrange);
        if (history.replaceState) history.replaceState(null, '', parts.length ? '#' + parts.join('&') : location.pathname + location.search);
    }

    function readHash() {
        var params = {};
        location.hash.replace(/^#/, '').split('&').forEach(function (pair) {
            var i = pair.indexOf('=');
            if (i > 0) params[pair.substring(0, i)] = decodeURIComponent(pair.substring(i + 1));
        });
        if (/^[0-9a-f-]{36}$/i.test(params.tenant || '')) state.selectedId = params.tenant;
        if (params.tab === 'ops') state.tab = 'ops';
        if (params.xrange === '1h' || params.xrange === '7d') state.xrange = params.xrange;
        if (params.from && params.to && !validateRange(params.from, params.to)) {
            state.range = 'custom';
            state.from = params.from;
            state.to = params.to;
        } else if (params.range === '24h' || params.range === '30d') {
            state.range = params.range;
        }
    }

    // ---------- Detail ----------

    /**
     * "Open admin": posts to this page, which asks the API for a single-use code and sends the new tab to the
     * tenant's own host, where the code signs this SuperAdmin in (whatever that tenant's sign-in method is).
     */
    function handoffForm(d) {
        var tokenInput = document.querySelector('#lg-handoff input[name="__RequestVerificationToken"]');
        return h('form', {
            class: 'lg-admin-form', method: 'post', target: '_blank', rel: 'noopener noreferrer',
            action: location.pathname + '?handler=Handoff'
        }, [
            h('input', { type: 'hidden', name: 'tenantId', value: d.tenantId }),
            h('input', { type: 'hidden', name: '__RequestVerificationToken', value: tokenInput ? tokenInput.value : '' }),
            h('button', { type: 'submit', class: 'lg-admin-link' },
                ['Open ' + d.tenantName + ' admin', h('span', { 'aria-hidden': 'true', text: '↗' }),
                 h('span', { class: 'lg-visually-hidden', text: ' (opens in a new tab)' })])
        ]);
    }

    function bars(items) {
        var max = Math.max.apply(null, [1].concat(items.map(function (x) { return x.count; })));
        return h('div', { class: 'lg-bars' }, items.map(function (x) {
            var fill = h('span', { class: 'lg-fill' });
            fill.style.width = (x.count / max * 100) + '%';
            if (!x.count) fill.style.minWidth = '0';
            return h('div', { class: 'lg-barrow' }, [
                h('span', { class: 'lg-barlabel', text: x.label, title: x.label }),
                h('span', { class: 'lg-track' }, [fill]),
                h('span', { class: 'lg-num', text: fmt(x.count) })
            ]);
        }));
    }

    function block(title, content) {
        return h('div', null, [h('div', { class: 'lg-sub', text: title }), content]);
    }

    function renderDetail(d) {
        var target = body('lg-detail');
        clear(target);
        var files = (d.filesByValidationStatus || []).reduce(function (a, x) { return a + x.count; }, 0);
        var wrap = h('div', { class: 'lg-detail' }, [
            h('div', null, [
                h('div', { class: 'lg-muted lg-small', text: 'Tenant detail' }),
                h('div', { class: 'lg-detail-name', text: d.tenantName }),
                h('div', { class: 'lg-detail-id', text: d.tenantId }),
                (d.hostnames || []).length ? handoffForm(d) : null,
                h('div', { class: 'lg-admin-note', text: (d.hostnames || []).length
                    ? 'Opens on ' + d.hostnames[0] + ', signed in as you with SuperAdmin access. Recorded in both tenants\' audit.'
                    : 'No hostname is mapped, so there is no admin link.' })
            ]),
            h('dl', { class: 'lg-facts' }, [
                h('div', null, [h('dt', { text: 'Sign-in' }), h('dd', { text: d.interactiveAuthScheme || 'Not set' })]),
                h('div', null, [h('dt', { text: 'Database' }), h('dd', { text: (d.hasIsolatedDatabase ? 'Isolated' : 'Shared') + (d.dataAvailable ? '' : ' · unreadable') })]),
                h('div', null, [h('dt', { text: 'Files' }), h('dd', { text: fmt(files) + ' · ' + bytes(d.fileStorageBytes) + (d.filesPendingScanOverThirtyMinutes ? ' · ' + fmt(d.filesPendingScanOverThirtyMinutes) + ' stuck' : '') })]),
                h('div', null, [h('dt', { text: 'Inactive members' }), h('dd', { text: fmt(d.inactiveMemberCount) })]),
                h('div', { class: 'lg-span2' }, [h('dt', { text: 'Hostnames' }), h('dd', { text: (d.hostnames || []).join(', ') || 'None' })])
            ])
        ]);

        if (d.dataAvailable) {
            if ((d.membersByRole || []).length) wrap.appendChild(block('Members by role', bars(d.membersByRole)));
            wrap.appendChild(block('Applications by status', bars(d.applicationsByStatus || [])));
            if (files) wrap.appendChild(block('Files by scan result', bars(d.filesByValidationStatus || [])));
            var templates = d.templates || [];
            wrap.appendChild(block('Templates', templates.length
                ? h('table', { class: 'lg-table' }, [
                    h('thead', null, [h('tr', null, [h('th', { text: 'Name' }), h('th', { text: 'Version' }), h('th', { class: 'lg-r', text: 'Open apps' })])]),
                    h('tbody', null, templates.map(function (t) {
                        return h('tr', null, [
                            h('td', null, [t.name, t.isLive ? ' ' : null, t.isLive ? h('span', { class: 'lg-tag', text: 'Live' }) : null]),
                            h('td', { class: 'lg-num', text: (t.latestVersion || '–') + (t.versionCount > 1 ? ' (' + t.versionCount + ')' : '') }),
                            h('td', { class: 'lg-r lg-num', text: fmt(t.openApplications) })
                        ]);
                    }))
                ])
                : h('div', { class: 'lg-muted lg-small', text: 'No templates.' })));
        }

        // Loaded on its own: it calls reporting (Prism) once per template, so it must not hold up the rest of the panel.
        var exportHolder = h('div', { class: 'lg-export', id: 'lg-export', 'data-state': 'loading' }, [
            h('div', { class: 'lg-loading' }, [h('span', { class: 'lg-spinner', 'aria-hidden': 'true' }), 'Reading export settings from reporting…']),
            h('div', { class: 'lg-body' })
        ]);
        wrap.appendChild(block('Reporting export (Prism)', exportHolder));

        wrap.appendChild(block('Config checks', h('ul', { class: 'lg-checks' }, (d.checks || []).map(function (c) {
            return h('li', null, [
                h('span', { class: 'lg-check-icon is-' + c.status, 'aria-label': statusLabel(c.status), text: c.status === 'Pass' ? '✓' : c.status === 'Warn' ? '!' : '✕' }),
                h('span', null, [h('div', { text: c.label }), c.status !== 'Pass' && c.detail ? h('div', { class: 'lg-check-detail', text: c.detail }) : null])
            ]);
        }))));

        target.appendChild(wrap);
        loadExport(d.tenantId, state.exportRefresh);
    }

    // ---------- Platform health tab ----------

    var MODE = { ApproveFirst: 'Approve first', ExportAll: 'Export all', Inherit: 'Inherit' };
    var SOURCE_STATE = { NotConfigured: 'Not set up', Forbidden: 'No permission', Unavailable: 'Unavailable', Ok: 'OK' };

    function safeUrl(u) { return typeof u === 'string' && /^https:\/\//i.test(u) ? u : null; }

    function outLink(url, label) {
        var href = safeUrl(url);
        if (!href) return null;
        return h('a', { href: href, target: '_blank', rel: 'noopener noreferrer', class: 'lg-out' },
            [label, h('span', { 'aria-hidden': 'true', text: ' ↗' }), h('span', { class: 'lg-visually-hidden', text: ' (opens in a new tab)' })]);
    }

    // A source that is not OK (or OK with a note) gets one line saying why.
    function sourceNote(src) {
        if (!src || (src.state === 'Ok' && !src.detail)) return null;
        var cls = src.state === 'Ok' ? 'lg-srcnote' : 'lg-srcnote is-' + src.state;
        return h('div', { class: cls, role: src.state === 'Ok' ? null : 'note' }, [
            h('strong', { text: src.name + ': ' + (SOURCE_STATE[src.state] || src.state) }),
            src.detail ? ' · ' + src.detail : ''
        ]);
    }

    function dateTime(iso) {
        if (!iso) return '–';
        return new Date(iso).toLocaleString('en-GB', { day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit' });
    }

    function sparkPair(a, b) {
        var svg = s('svg', { viewBox: '0 0 200 36', preserveAspectRatio: 'none', class: 'lg-spark', 'aria-hidden': 'true' });
        var all = (a || []).concat(b || []).map(function (p) { return p.value; });
        var max = Math.max.apply(null, [1].concat(all));
        [[a, 'var(--lg-c1)'], [b, 'var(--lg-c2)']].forEach(function (pair) {
            var pts = pair[0] || [];
            if (pts.length < 2) return;
            svg.appendChild(s('polyline', {
                points: pts.map(function (p, i) { return (i / (pts.length - 1) * 200).toFixed(1) + ',' + (34 - p.value / max * 30).toFixed(1); }).join(' '),
                fill: 'none', stroke: pair[1], 'stroke-width': '2', 'vector-effect': 'non-scaling-stroke'
            }));
        });
        return svg;
    }

    function showTab(tab, focus) {
        state.tab = tab === 'ops' ? 'ops' : 'tenants';
        Array.prototype.forEach.call(document.querySelectorAll('.lg-tab'), function (b) {
            var on = b.getAttribute('data-tab') === state.tab;
            b.classList.toggle('is-on', on);
            b.setAttribute('aria-selected', on ? 'true' : 'false');
            b.setAttribute('tabindex', on ? '0' : '-1');
            if (on && focus) b.focus();
        });
        document.getElementById('lg-panel-tenants').hidden = state.tab !== 'tenants';
        document.getElementById('lg-panel-ops').hidden = state.tab !== 'ops';
        updateHash();
        // The Platform health tab reads Azure and the linked services, so it only loads once someone opens it.
        if (state.tab === 'ops' && !state.opsLoaded) { state.opsLoaded = true; loadOps(false); }
        if (state.tab === 'tenants' && state.overview) renderChart();
        scheduleAuto();
    }

    function loadOps(refresh) {
        return Promise.all([loadServices(refresh), loadBus(refresh), loadExceptions(refresh), loadTenantErrors(refresh),
            loadSignIns(refresh), loadScanning(refresh), loadPrism(refresh), loadExpiries(refresh), loadVersions(refresh), loadChanges()]);
    }

    // "Update every minute": while the Platform health tab is visible, re-read it. Without refresh=true the API
    // answers from its one-minute cache, so this costs the outside services nothing extra.
    var autoTimer = null;
    function scheduleAuto() {
        if (autoTimer) { clearInterval(autoTimer); autoTimer = null; }
        var box = document.getElementById('lg-auto');
        if (state.tab !== 'ops' || !box || !box.checked) return;
        autoTimer = setInterval(function () {
            if (document.visibilityState === 'hidden') return;
            loadHealth(false);
            loadServices(false); loadBus(false); loadExceptions(false);
        }, 60000);
    }

    // ----- Services -----

    function loadServices(refresh) {
        return load({ id: 'lg-services', key: 'services', url: withQuery(urls.services, { refresh: refresh }),
            render: renderServices, retry: function () { loadServices(true); } });
    }

    function renderServices(data) {
        var target = body('lg-services');
        clear(target);
        document.getElementById('lg-services-note').textContent = 'Checked ' + time(data.generatedAtUtc);
        var grid = h('div', { class: 'lg-svcs' });
        (data.services || []).forEach(function (svc) {
            var t = svc.telemetry;
            var facts = [];
            if (svc.latencyMs !== null && svc.latencyMs !== undefined) facts.push(svc.latencyMs + ' ms');
            if (svc.version) facts.push('v' + svc.version);
            grid.appendChild(h('div', { class: 'lg-svc is-' + svc.status }, [
                h('div', { class: 'lg-svc-head' }, [
                    h('span', { class: 'lg-dot is-' + svc.status, 'aria-hidden': 'true' }),
                    h('strong', { text: svc.name }),
                    h('span', { class: 'lg-status is-' + svc.status, text: svc.status === 'Unknown' ? 'Unknown' : statusLabel(svc.status) })
                ]),
                svc.description ? h('div', { class: 'lg-muted lg-small', text: svc.description }) : null,
                h('div', { class: 'lg-svc-detail', text: svc.detail || '' }),
                facts.length ? h('div', { class: 'lg-small lg-num', text: facts.join(' · ') }) : null,
                t ? h('div', { class: 'lg-small lg-svc-tel' }, [
                    h('span', { class: 'lg-muted', text: 'Last hour: ' }),
                    fmt(t.requests) + ' req · ' + fmt(t.failedRequests) + ' failed · ' + fmt(t.exceptions) + ' exceptions',
                    h('span', { class: 'lg-muted', text: ' · seen ' + ago(t.lastSeenUtc).toLowerCase() })
                ]) : null
            ]));
        });
        target.appendChild(grid);
        var note = sourceNote(data.telemetry);
        if (note) target.appendChild(note);
    }

    // ----- Service Bus -----

    function loadBus(refresh) {
        return load({ id: 'lg-bus', key: 'bus', url: withQuery(urls.messaging, { refresh: refresh }),
            render: renderBus, retry: function () { loadBus(true); } });
    }

    function renderBus(data) {
        var target = body('lg-bus');
        clear(target);
        document.getElementById('lg-bus-ns').textContent = data.namespace || '';
        [data.queues, data.metrics].forEach(function (src) { var n = sourceNote(src); if (n) target.appendChild(n); });
        if (data.queues && data.queues.state === 'NotConfigured') return;

        // When the queue read failed the API still lists the topics, with no data and a pass status.
        // Show them as not read, so a refused read never looks like healthy, empty topics.
        var unread = !data.queues || data.queues.state !== 'Ok';
        var list = h('div', { class: 'lg-topics' });
        (data.topics || []).forEach(function (t) {
            if (unread) { list.appendChild(unreadTopic(t)); return; }
            var subs = t.subscriptions || [];
            var dead = subs.reduce(function (a, x) { return a + x.deadLetterMessages; }, 0);
            var active = subs.reduce(function (a, x) { return a + x.activeMessages; }, 0);
            var head = h('div', { class: 'lg-topic-head' }, [
                h('span', { class: 'lg-dot is-' + t.status, 'aria-hidden': 'true' }),
                h('div', { class: 'lg-topic-name' }, [
                    h('strong', { class: 'lg-num', text: t.name }),
                    t.purpose ? h('div', { class: 'lg-muted lg-small', text: t.purpose }) : null
                ]),
                h('div', { class: 'lg-topic-figs lg-small' }, [
                    h('span', null, [h('b', { class: 'lg-num', text: fmt(active) }), ' waiting']),
                    h('span', { class: dead ? 'is-down' : '' }, [h('b', { class: 'lg-num', text: fmt(dead) }), ' dead-lettered']),
                    t.published24h !== null && t.published24h !== undefined
                        ? h('span', null, [h('b', { class: 'lg-num', text: fmt(t.published24h) }), ' / ', h('b', { class: 'lg-num', text: fmt(t.delivered24h) }), ' published / delivered (24h)'])
                        : null,
                    // A full topic refuses new messages, so its size against the limit is worth seeing.
                    t.maxSizeInBytes
                        ? h('span', { class: t.sizeInBytes / t.maxSizeInBytes >= 0.7 ? 'is-down' : '' }, [
                            h('b', { class: 'lg-num', text: Math.round(t.sizeInBytes / t.maxSizeInBytes * 100) + '%' }), ' full (' + bytes(t.sizeInBytes) + ' of ' + bytes(t.maxSizeInBytes) + ')'])
                        : null
                ]),
                (t.publishedSeries || []).length ? sparkPair(t.publishedSeries, t.deliveredSeries) : null,
                h('span', { class: 'lg-status is-' + t.status, text: !t.exists ? 'Missing' : statusLabel(t.status) })
            ]);
            var table = subs.length
                ? h('table', { class: 'lg-table' }, [
                    h('caption', { class: 'lg-visually-hidden', text: 'Subscriptions on ' + t.name }),
                    h('thead', null, [h('tr', null, [
                        h('th', { text: 'Subscription' }), h('th', { class: 'lg-r', text: 'Waiting' }), h('th', { class: 'lg-r', text: 'Dead-letter' }),
                        h('th', { class: 'lg-r', text: 'Transfer DLQ' }), h('th', { text: 'Last used' }), h('th', { text: 'Status' })])]),
                    h('tbody', null, subs.map(function (x) {
                        var row = h('tr', null, [
                            h('td', { class: 'lg-num', text: x.name }),
                            h('td', { class: 'lg-r lg-num', text: fmt(x.activeMessages) }),
                            h('td', { class: 'lg-r lg-num' + (x.deadLetterMessages ? ' is-down' : '') }, [
                                fmt(x.deadLetterMessages),
                                x.deadLetterMessages ? h('button', { type: 'button', class: 'lg-link-btn lg-small', 'aria-label': 'View dead letters of ' + x.name,
                                    onclick: function () { toggleDeadLetters(row, t.name, x.name, 6); } }, [' View']) : null
                            ]),
                            h('td', { class: 'lg-r lg-num', text: fmt(x.transferDeadLetterMessages) }),
                            h('td', { text: x.lastAccessedUtc ? ago(x.lastAccessedUtc) : '–' }),
                            h('td', null, [
                                h('span', { class: 'lg-badge is-' + x.status, text: x.status === 'Fail' ? 'CRIT' : x.status === 'Warn' ? 'WARN' : 'OK' }),
                                // Nothing has read it for weeks: a leftover to delete, not an outage.
                                x.abandoned ? h('span', { class: 'lg-badge is-Unknown', title: 'Nothing has read this subscription for a long time. Delete it if nothing needs it.', text: 'ABANDONED' }) : null
                            ])
                        ]);
                        return row;
                    }))
                ])
                : h('div', { class: 'lg-muted lg-small', text: t.exists ? 'No subscriptions: nothing reads this topic.' : 'This topic is not in the namespace.' });
            list.appendChild(h('div', { class: 'lg-topic' }, [head, table]));
        });
        target.appendChild(list);
    }

    function unreadTopic(t) {
        var head = h('div', { class: 'lg-topic-head' }, [
            h('span', { class: 'lg-dot is-Unknown', 'aria-hidden': 'true' }),
            h('div', { class: 'lg-topic-name' }, [
                h('strong', { class: 'lg-num', text: t.name }),
                t.purpose ? h('div', { class: 'lg-muted lg-small', text: t.purpose }) : null
            ]),
            h('div', { class: 'lg-topic-figs lg-small' }, [
                h('span', null, [h('b', { class: 'lg-num', text: '–' }), ' waiting']),
                h('span', null, [h('b', { class: 'lg-num', text: '–' }), ' dead-lettered']),
                t.published24h !== null && t.published24h !== undefined
                    ? h('span', null, [h('b', { class: 'lg-num', text: fmt(t.published24h) }), ' / ', h('b', { class: 'lg-num', text: fmt(t.delivered24h) }), ' published / delivered (24h)'])
                    : null
            ]),
            (t.publishedSeries || []).length ? sparkPair(t.publishedSeries, t.deliveredSeries) : null,
            h('span', { class: 'lg-status is-Unknown', text: 'Not read' })
        ]);
        return h('div', { class: 'lg-topic' }, [head,
            h('div', { class: 'lg-muted lg-small', text: 'Queue depths and subscriptions could not be read. See the Service Bus message above.' })]);
    }

    // ----- Exceptions -----

    function loadExceptions(refresh) {
        return load({ id: 'lg-exceptions', key: 'exceptions', url: withQuery(urls.exceptions, { range: state.xrange, refresh: refresh }),
            render: renderExceptions, retry: function () { loadExceptions(true); } });
    }

    function excBars(series, range) {
        var wrap = h('div', { class: 'lg-xbars', role: 'img', 'aria-label': 'Exceptions per ' + (range === '1h' ? '5 minutes' : range === '7d' ? 'day' : 'hour') });
        var max = Math.max.apply(null, [1].concat(series.map(function (p) { return p.value; })));
        series.forEach(function (p) {
            var bar = h('span', { class: 'lg-xbar', title: (range === '7d' ? new Date(p.bucketStartUtc).toLocaleDateString('en-GB', { weekday: 'short', day: 'numeric', month: 'short' }) : time(p.bucketStartUtc)) + ': ' + fmt(p.value) });
            bar.style.height = Math.max(p.value ? 6 : 2, p.value / max * 100) + '%';
            if (!p.value) bar.classList.add('is-zero');
            wrap.appendChild(bar);
        });
        return wrap;
    }

    function renderExceptions(data) {
        var target = body('lg-exceptions');
        clear(target);
        var answered = (data.sources || []).some(function (x) { return x.state === 'Ok'; });
        document.getElementById('lg-exc-total').textContent = answered ? plural(data.total, 'exception', 'exceptions') + ' in ' + data.range : '';
        (data.sources || []).forEach(function (src) { var n = sourceNote(src); if (n) target.appendChild(n); });
        if (!answered) return;

        target.appendChild(excBars(data.series || [], data.range));

        var groups = data.groups || [];
        var recent = data.recent || [];
        var groupList = groups.length
            ? h('ol', { class: 'lg-xlist' }, groups.map(function (g) {
                return h('li', null, [
                    h('div', { class: 'lg-xrow' }, [
                        h('b', { class: 'lg-num lg-xcount', text: fmt(g.count) + '×' }),
                        h('span', { class: 'lg-xtype', text: g.type || g.problemId || 'Exception' }),
                        h('div', { class: 'lg-grow' }),
                        outLink(g.detailsUrl, 'Logs')
                    ]),
                    g.message ? h('div', { class: 'lg-xmsg', text: g.message }) : null,
                    h('div', { class: 'lg-muted lg-small', text: [
                        (g.roles || []).join(', '),
                        (g.tenantNames || []).length ? 'Tenants: ' + g.tenantNames.join(', ') : null,
                        'last ' + ago(g.lastSeenUtc).toLowerCase(),
                        g.source
                    ].filter(Boolean).join(' · ') })
                ]);
            }))
            : h('div', { class: 'lg-allclear' }, [h('span', { class: 'lg-dot is-Pass' }), 'No exceptions in this range.']);

        var recentList = recent.length
            ? h('ol', { class: 'lg-xlist' }, recent.map(function (e) {
                return h('li', null, [
                    h('div', { class: 'lg-xrow' }, [
                        h('span', { class: 'lg-num lg-muted', text: dateTime(e.timestampUtc) }),
                        h('span', { class: 'lg-xtype', text: e.type || 'Exception' }),
                        h('div', { class: 'lg-grow' }),
                        outLink(e.detailsUrl, 'Details')
                    ]),
                    e.message ? h('div', { class: 'lg-xmsg', text: e.message }) : null,
                    h('div', { class: 'lg-muted lg-small', text: [e.role, e.operation, e.tenantName, e.source].filter(Boolean).join(' · ') })
                ]);
            }))
            : h('div', { class: 'lg-muted lg-small', text: 'Nothing recent.' });

        target.appendChild(h('div', { class: 'lg-xcols' }, [
            h('div', null, [h('div', { class: 'lg-sub', text: 'Most frequent' }), groupList]),
            h('div', null, [h('div', { class: 'lg-sub', text: 'Latest' }), recentList])
        ]));
    }

    function markXPills() {
        Array.prototype.forEach.call(document.querySelectorAll('.lg-pill[data-xrange]'), function (b) {
            var on = b.getAttribute('data-xrange') === state.xrange;
            b.classList.toggle('is-on', on);
            if (on) b.setAttribute('aria-pressed', 'true'); else b.removeAttribute('aria-pressed');
        });
    }

    // ---------- Maintenance views ----------
    // Each reads its own API endpoint, which caches for a minute or more, so opening the tab costs one call each.

    function badge(status, text) {
        return h('span', { class: 'lg-badge is-' + status, text: text || (status === 'Fail' ? 'CRIT' : status === 'Warn' ? 'WARN' : status === 'Unknown' ? '–' : 'OK') });
    }

    function grid(caption, heads, rows) {
        return h('table', { class: 'lg-table' }, [
            h('caption', { class: 'lg-visually-hidden', text: caption }),
            h('thead', null, [h('tr', null, heads.map(function (c) {
                return h('th', { class: c.charAt(0) === '>' ? 'lg-r' : null, text: c.charAt(0) === '>' ? c.substring(1) : c });
            }))]),
            h('tbody', null, rows)
        ]);
    }

    function cell(text, right) { return h('td', { class: right ? 'lg-r lg-num' : null, text: text === null || text === undefined ? '–' : String(text) }); }
    function note(id, text) { var n = document.getElementById(id + '-note'); if (n) n.textContent = text || ''; }
    function empty(text) { return h('div', { class: 'lg-muted lg-small', text: text }); }
    function minutes(m) {
        if (m === null || m === undefined) return '–';
        if (m < 60) return m + ' min';
        if (m < 1440) return Math.round(m / 60) + ' h';
        return Math.round(m / 1440) + ' d';
    }

    // ----- Errors by tenant -----

    function loadTenantErrors(refresh) {
        return load({ id: 'lg-terrors', key: 'terrors', url: withQuery(urls.tenantErrors, { range: state.trange, refresh: refresh }),
            render: renderTenantErrors, retry: function () { loadTenantErrors(true); } });
    }

    function renderTenantErrors(data) {
        var target = body('lg-terrors');
        clear(target);
        (data.sources || []).forEach(function (src) { var n = sourceNote(src); if (n) target.appendChild(n); });
        var answered = (data.sources || []).some(function (x) { return x.state === 'Ok'; });
        note('lg-terrors', answered ? 'Checked ' + time(data.generatedAtUtc) : '');
        if (!answered) return;
        var rows = data.tenants || [];
        target.appendChild(rows.length
            ? grid('Errors by tenant', ['Tenant', '>Requests', '>Failed', '>Failure rate', '>p95', '>Exceptions', '>Notify failures', 'Status'],
                rows.map(function (r) {
                    return h('tr', null, [cell(r.tenantName), cell(fmt(r.requests), true), cell(fmt(r.failedRequests), true),
                        cell((r.failureRate * 100).toFixed(1) + '%', true), cell(r.p95Ms === null || r.p95Ms === undefined ? null : fmt(r.p95Ms) + ' ms', true),
                        cell(fmt(r.exceptions), true), cell(fmt(r.notifyFailures), true), h('td', null, [badge(r.status)])]);
                }))
            : empty('No tagged requests in this range yet.'));
        if (data.untaggedRequests) {
            target.appendChild(empty(fmt(data.untaggedRequests) + ' requests had no tenant (before the tenant tag was deployed, or before a tenant was resolved).'));
        }
        var slow = data.slowOperations || [];
        if (slow.length) {
            target.appendChild(h('h3', { class: 'lg-h3', text: 'Slowest operations (p95)' }));
            target.appendChild(grid('Slowest operations', ['Operation', '>Requests', '>Failed', '>p95'], slow.map(function (o) {
                return h('tr', null, [cell(o.operation), cell(fmt(o.requests), true), cell(fmt(o.failedRequests), true), cell(fmt(o.p95Ms) + ' ms', true)]);
            })));
        }
    }

    function markTPills() {
        Array.prototype.forEach.call(document.querySelectorAll('.lg-pill[data-trange]'), function (b) {
            var on = b.getAttribute('data-trange') === state.trange;
            b.classList.toggle('is-on', on);
            if (on) b.setAttribute('aria-pressed', 'true'); else b.removeAttribute('aria-pressed');
        });
    }

    // ----- Sign-ins -----

    function loadSignIns(refresh) {
        return load({ id: 'lg-signins', key: 'signins', url: withQuery(urls.signIns, { refresh: refresh }),
            render: renderSignIns, retry: function () { loadSignIns(true); } });
    }

    function renderSignIns(data) {
        var target = body('lg-signins');
        clear(target);
        note('lg-signins', 'Checked ' + time(data.generatedAtUtc));
        [data.telemetry, data.locks].forEach(function (src) { var n = sourceNote(src); if (n) target.appendChild(n); });
        var rows = data.tenants || [];
        target.appendChild(grid('Sign-ins by tenant', ['Tenant', '>Token exchanges', '>Refused', '>Failed', '>Locked accounts', 'Status'],
            rows.map(function (r) {
                return h('tr', null, [cell(r.tenantName), cell(fmt(r.exchanges), true), cell(fmt(r.refused), true), cell(fmt(r.failed), true),
                    cell(fmt(r.lockedAccounts), true), h('td', null, [badge(r.status)])]);
            })));
        var locks = data.recentLocks || [];
        if (locks.length) {
            target.appendChild(h('h3', { class: 'lg-h3', text: 'Recent Test Auth locks' }));
            target.appendChild(grid('Recent Test Auth locks', ['Tenant', 'Account', 'Locked', 'By'], locks.map(function (l) {
                return h('tr', null, [cell(l.tenantName), cell(l.maskedEmail), cell(dateTime(l.lockedUtc)), cell(l.lockedBy)]);
            })));
        }
    }

    // ----- File scanning -----

    function loadScanning(refresh) {
        return load({ id: 'lg-scanning', key: 'scanning', url: withQuery(urls.scanning, { refresh: refresh }),
            render: renderScanning, retry: function () { loadScanning(true); } });
    }

    function renderScanning(data) {
        var target = body('lg-scanning');
        clear(target);
        note('lg-scanning', 'Checked ' + time(data.generatedAtUtc));
        [data.telemetry, data.engine].forEach(function (src) { var n = sourceNote(src); if (n) target.appendChild(n); });
        var d = data.definitions;
        var defsStatus = d ? d.status : 'Unknown';
        target.appendChild(h('div', { class: 'lg-kpis' }, [
            kpi('Clean', fmt(data.clean), 'files scanned clean'),
            kpi('Infected', fmt(data.infected), 'uploads rejected', data.infected ? 'is-down' : ''),
            kpi('Scan errors', fmt(data.errors), 'result unknown', data.errors ? 'is-down' : ''),
            kpi('Waiting', fmt(data.requestsWaiting), 'scan requests queued', data.requestsWaiting > 50 ? 'is-down' : ''),
            kpi('Virus definitions', d && d.signatureDateUtc ? ago(d.signatureDateUtc) : '–',
                d ? [d.engineVersion ? 'ClamAV ' + d.engineVersion : null, d.signatureVersion ? 'db ' + d.signatureVersion : null].filter(Boolean).join(' · ') + ' · ' + statusLabel(defsStatus) : 'not reported',
                defsStatus === 'Pass' ? '' : 'is-down')
        ]));
        var recent = data.recentInfected || [];
        if (recent.length) {
            target.appendChild(h('h3', { class: 'lg-h3', text: 'Recent infected uploads' }));
            target.appendChild(grid('Recent infected uploads', ['When', 'Tenant', 'Detected'], recent.map(function (r) {
                return h('tr', null, [cell(dateTime(r.timestampUtc)), cell(r.tenantName || r.tenantId), cell(r.malwareName)]);
            })));
        }
    }

    // ----- Reporting (Prism) -----

    function loadPrism(refresh) {
        return load({ id: 'lg-prism', key: 'prism', url: withQuery(urls.prism, { refresh: refresh }),
            render: renderPrism, retry: function () { loadPrism(true); } });
    }

    function renderPrism(data) {
        var target = body('lg-prism');
        clear(target);
        note('lg-prism', data.projectorVersion ? 'Projector v' + data.projectorVersion + ' · contract v' + data.contractVersion : '');
        var n0 = sourceNote(data.state); if (n0) target.appendChild(n0);
        if (!data.state || data.state.state !== 'Ok') return;
        target.appendChild(grid('Reporting freshness by tenant', ['Tenant', '>Applications', '>In reporting', '>Behind by', '>Outdated', 'Status'],
            (data.tenants || []).map(function (t) {
                return h('tr', null, [cell(t.tenantName + (t.excluded ? ' (excluded)' : '')), cell(fmt(t.applications), true),
                    cell(fmt(t.projectedApplications), true), cell(minutes(t.lagMinutes), true), cell(fmt(t.outdatedProjections), true),
                    h('td', null, [t.excluded ? badge('Unknown', 'SKIP') : badge(t.status)])]);
            })));
        var ops = data.operations || [];
        if (ops.length) {
            target.appendChild(h('h3', { class: 'lg-h3', text: 'Backfills and reconciliations' }));
            target.appendChild(grid('Backfills', ['Started', 'Kind', 'Tenant', 'Status', '>Scanned', '>Queued', 'Error'], ops.map(function (o) {
                return h('tr', null, [cell(dateTime(o.createdUtc)), cell(o.kind), cell(o.tenantName || (o.tenantId ? o.tenantId : 'All')),
                    h('td', null, [badge(o.status === 'Failed' ? 'Fail' : o.status === 'Completed' ? 'Pass' : 'Warn', o.status.toUpperCase())]),
                    cell(fmt(o.applicationsScanned), true), cell(fmt(o.messagesEnqueued), true), cell(o.error)]);
            })));
        }
    }

    // ----- Expiry dates -----

    var EXPIRY_KIND = { Certificate: 'Certificate', ClientSecret: 'Client secret', DataProtectionKey: 'Data Protection key' };

    function loadExpiries(refresh) {
        return load({ id: 'lg-expiries', key: 'expiries', url: withQuery(urls.expiries, { refresh: refresh }),
            render: renderExpiries, retry: function () { loadExpiries(true); } });
    }

    function renderExpiries(data) {
        var target = body('lg-expiries');
        clear(target);
        note('lg-expiries', 'Checked ' + time(data.generatedAtUtc));
        (data.sources || []).forEach(function (src) { var n = sourceNote(src); if (n) target.appendChild(n); });
        var items = data.items || [];
        target.appendChild(items.length
            ? grid('Expiry dates', ['What', 'Name', 'Detail', 'Expires', '>Days left', 'Status'], items.map(function (i) {
                return h('tr', null, [cell(EXPIRY_KIND[i.kind] || i.kind), cell(i.name), cell(i.detail),
                    cell(i.expiresUtc ? new Date(i.expiresUtc).toLocaleDateString('en-GB', { day: 'numeric', month: 'short', year: 'numeric' }) : null),
                    cell(fmt(i.daysLeft), true), h('td', null, [badge(i.status)])]);
            }))
            : empty('Nothing with an expiry date was found.'));
    }

    // ----- Versions -----

    function loadVersions(refresh) {
        return load({ id: 'lg-versions', key: 'versions', url: withQuery(urls.versions, { refresh: refresh }),
            render: renderVersions, retry: function () { loadVersions(true); } });
    }

    function renderVersions(data) {
        var target = body('lg-versions');
        clear(target);
        note('lg-versions', data.drift ? 'Drift found' : 'No drift');
        target.appendChild(grid('Versions', ['Component', 'Version', 'From', 'Status', 'Note'], (data.rows || []).map(function (r) {
            return h('tr', null, [cell(r.component), cell(r.version), cell(r.source), h('td', null, [badge(r.status)]), cell(r.detail)]);
        })));
    }

    // ----- Dead-letter peek -----

    function toggleDeadLetters(row, topic, sub, columns) {
        var next = row.nextSibling;
        if (next && next.classList && next.classList.contains('lg-dlq-row')) { next.parentNode.removeChild(next); return; }
        var panel = h('div', { class: 'lg-dlq', 'aria-live': 'polite' }, [h('div', { class: 'lg-loading' }, [h('span', { class: 'lg-spinner', 'aria-hidden': 'true' }), 'Peeking dead letters…'])]);
        row.parentNode.insertBefore(h('tr', { class: 'lg-dlq-row' }, [h('td', { colspan: String(columns) }, [panel])]), row.nextSibling);
        fetchJson('dlq:' + topic + '/' + sub, withQuery(urls.deadLetters, { topic: topic, subscription: sub, take: 10 }))
            .then(function (data) { renderDeadLetters(panel, data); }, function (err) {
                if (err && err.name === 'AbortError') return;
                clear(panel);
                panel.appendChild(h('div', { class: 'lg-error', role: 'alert', text: err && err.message ? err.message : 'Could not read the dead letters.' }));
            });
    }

    function renderDeadLetters(panel, data) {
        clear(panel);
        var n0 = sourceNote(data.state); if (n0) panel.appendChild(n0);
        var msgs = data.messages || [];
        panel.appendChild(h('div', { class: 'lg-muted lg-small', text: 'Oldest ' + msgs.length + ' of ' + fmt(data.deadLetterMessages) +
            ' (peeked, nothing removed). E-mail addresses, tokens and signed URLs are hidden.' }));
        msgs.forEach(function (m) {
            var props = Object.keys(m.properties || {});
            panel.appendChild(h('details', { class: 'lg-dlq-msg' }, [
                h('summary', null, [
                    h('span', { class: 'lg-num', text: dateTime(m.enqueuedUtc) }), ' · ',
                    h('strong', { text: m.reason || 'No reason given' }),
                    m.messageType ? ' · ' + m.messageType : '',
                    m.tenantName ? ' · ' + m.tenantName : '',
                    ' · ' + plural(m.deliveryCount, 'delivery', 'deliveries')
                ]),
                m.errorDescription ? h('p', { class: 'lg-small', text: m.errorDescription }) : null,
                props.length ? h('dl', { class: 'lg-dlq-props lg-small' }, props.reduce(function (a, k) {
                    return a.concat([h('dt', { text: k }), h('dd', { text: m.properties[k] })]);
                }, [])) : null,
                m.bodyPreview ? h('pre', { class: 'lg-dlq-body', text: m.bodyPreview }) : null,
                h('div', { class: 'lg-muted lg-small', text: 'Sequence ' + m.sequenceNumber + (m.messageId ? ' · id ' + m.messageId : '') + ' · ' + bytes(m.bodyBytes) })
            ]));
        });
    }

    // ----- Setting changes -----

    function loadChanges() {
        var c = state.changes;
        return load({ id: 'lg-changes', key: 'changes',
            url: withQuery(urls.changes, { tenantId: c.tenantId || null, from: c.from || null, to: c.to || null }),
            render: renderChanges, retry: function () { loadChanges(); } });
    }

    function fillTenantFilter() {
        var select = document.getElementById('lg-changes-tenant');
        if (!select || !state.tenants) return;
        var current = select.value;
        while (select.options.length > 1) select.remove(1);
        (state.tenants.tenants || []).forEach(function (t) {
            select.appendChild(h('option', { value: t.tenantId, text: t.tenantName }));
        });
        select.value = current;
    }

    function renderChanges(data) {
        var target = body('lg-changes');
        clear(target);
        var rows = data.changes || [];
        if (!rows.length) {
            target.appendChild(h('div', { class: 'lg-muted lg-small', text: 'No setting changes match.' }));
            return;
        }
        target.appendChild(h('div', { class: 'lg-scroll' }, [h('table', { class: 'lg-table' }, [
            h('caption', { class: 'lg-visually-hidden', text: 'Tenant setting changes, newest first' }),
            h('thead', null, [h('tr', null, ['When', 'Tenant', 'Setting', 'Target', 'Change', 'Who', 'Details'].map(function (x) { return h('th', { text: x }); }))]),
            h('tbody', null, rows.map(function (r) {
                return h('tr', null, [
                    h('td', { class: 'lg-nowrap', title: new Date(r.changedAtUtc).toISOString() }, [dateTime(r.changedAtUtc), h('div', { class: 'lg-muted', text: ago(r.changedAtUtc) })]),
                    h('td', { text: r.tenantName }),
                    h('td', null, [h('span', { class: 'lg-num', text: r.category }), r.wasSecret ? h('span', { class: 'lg-tag lg-tag-secret', text: 'Secret' }) : null]),
                    h('td', { text: r.target }),
                    h('td', { text: r.action }),
                    h('td', { text: r.actorEmail }),
                    h('td', { class: 'lg-muted', text: r.details || '' })
                ]);
            }))
        ])]));
        if (data.hasMore) target.appendChild(h('div', { class: 'lg-muted lg-small lg-more', text: 'Showing the newest ' + rows.length + '. Narrow the tenant or dates to see older changes.' }));
    }

    // ----- Tenant reporting export (in the tenant panel) -----

    function loadExport(tenantId, refresh) {
        var holder = document.getElementById('lg-export');
        if (!holder || !urls.exportSettings) return Promise.resolve();
        return load({ id: 'lg-export', key: 'export', url: withQuery(urls.exportSettings, { id: tenantId, refresh: refresh }),
            render: function (data) { if (state.selectedId === data.tenantId) renderExport(data); },
            retry: function () { loadExport(tenantId, true); } });
    }

    function renderExport(data) {
        var target = body('lg-export');
        clear(target);
        var note = sourceNote(data.state);
        if (note) target.appendChild(note);
        if (data.state && data.state.state !== 'Ok') return;

        var set = data.tenantDefaultSet === 'Inherit' ? ' (inherited)' : '';
        target.appendChild(h('div', { class: 'lg-small' }, [
            h('span', { class: 'lg-muted', text: 'Tenant default for undecided fields: ' }),
            h('strong', { text: (MODE[data.tenantDefaultMode] || data.tenantDefaultMode || 'Unknown') + set }),
            data.tenantDefaultDecidedBy ? h('span', { class: 'lg-muted', text: ' · set by ' + data.tenantDefaultDecidedBy + (data.tenantDefaultDecidedAt ? ' ' + ago(data.tenantDefaultDecidedAt).toLowerCase() : '') }) : null
        ]));

        var rows = data.templates || [];
        if (!rows.length) {
            target.appendChild(h('div', { class: 'lg-muted lg-small', text: 'No templates.' }));
            return;
        }
        // A list rather than a table: the detail panel is too narrow for six columns.
        target.appendChild(h('ul', { class: 'lg-xlist' }, rows.map(function (t) {
            if (!t.inReporting) {
                return h('li', null, [
                    h('div', { class: 'lg-xhead' }, [h('strong', { text: t.name })]),
                    h('div', { class: 'lg-muted', text: t.error || 'Not in reporting yet (nothing projected).' })
                ]);
            }
            var source = t.defaultSource === 'Template' ? '' : ' · ' + (t.defaultSource === 'Tenant' ? 'tenant' : 'built-in');
            var count = function (n, label, title, warn) {
                return h('span', { class: warn && n ? 'is-warn' : null, title: title }, [h('b', { class: 'lg-num', text: fmt(n) }), ' ' + label]);
            };
            return h('li', null, [
                h('div', { class: 'lg-xhead' }, [
                    h('strong', { text: t.name }),
                    h('span', { class: 'lg-muted', text: (MODE[t.defaultMode] || t.defaultMode || '–') + source })
                ]),
                h('div', { class: 'lg-xcounts' }, [
                    count(t.allowedFields, 'allowed', 'Allowed by an author'),
                    count(t.allowedByDefaultFields, 'by default', 'Exported because the default is Export all'),
                    count(t.deniedFields, 'denied', 'Denied by an author'),
                    count(t.unclassifiedFields, 'waiting', 'Not exported until someone allows them (Approve first)', true)
                ]),
                t.lastDecidedBy ? h('div', { class: 'lg-muted', text: 'Last decision by ' + t.lastDecidedBy + ' ' + ago(t.lastDecidedAt).toLowerCase() }) : null
            ]);
        })));
    }

    // ---------- Wiring ----------

    Array.prototype.forEach.call(document.querySelectorAll('.lg-pill[data-range]'), function (b) {
        b.addEventListener('click', function () {
            var range = b.getAttribute('data-range');
            if (range === 'custom') {
                // Opens the date picker; the range changes only on Apply.
                showCustomPanel(customForm.hidden);
                return;
            }
            showCustomPanel(false);
            state.range = range;
            markPills();
            updateHash();
            loadOverview(false);
        });
    });

    customForm.addEventListener('submit', function (e) {
        e.preventDefault();
        applyCustom(fromInput.value, toInput.value);
    });

    Array.prototype.forEach.call(customForm.querySelectorAll('[data-preset]'), function (b) {
        b.addEventListener('click', function () {
            var preset = b.getAttribute('data-preset');
            var today = todayUtc();
            var from = preset === 'ytd' ? today.slice(0, 4) + '-01-01' : addDays(today, -(Number(preset) - 1));
            fromInput.value = from;
            toInput.value = today;
            applyCustom(from, today);
        });
    });

    customForm.addEventListener('keydown', function (e) {
        if (e.key === 'Escape') { showCustomPanel(false); customPill.focus(); }
    });

    document.getElementById('lg-search').addEventListener('input', function (e) {
        state.search = e.target.value.trim();
        renderTenants();
    });

    refreshButton.addEventListener('click', refreshAll);

    var tabs = Array.prototype.slice.call(document.querySelectorAll('.lg-tab'));
    tabs.forEach(function (b, i) {
        b.addEventListener('click', function () { showTab(b.getAttribute('data-tab')); });
        b.addEventListener('keydown', function (e) {
            if (e.key !== 'ArrowRight' && e.key !== 'ArrowLeft') return;
            e.preventDefault();
            var next = tabs[(i + (e.key === 'ArrowRight' ? 1 : tabs.length - 1)) % tabs.length];
            showTab(next.getAttribute('data-tab'), true);
        });
    });

    Array.prototype.forEach.call(document.querySelectorAll('.lg-pill[data-trange]'), function (b) {
        b.addEventListener('click', function () {
            state.trange = b.getAttribute('data-trange');
            markTPills();
            loadTenantErrors(false);
        });
    });

    Array.prototype.forEach.call(document.querySelectorAll('.lg-pill[data-xrange]'), function (b) {
        b.addEventListener('click', function () {
            state.xrange = b.getAttribute('data-xrange');
            markXPills();
            updateHash();
            loadExceptions(false);
        });
    });

    var changesForm = document.getElementById('lg-changes-form');
    if (changesForm) {
        changesForm.addEventListener('submit', function (e) {
            e.preventDefault();
            state.changes = {
                tenantId: document.getElementById('lg-changes-tenant').value,
                from: document.getElementById('lg-changes-from').value,
                to: document.getElementById('lg-changes-to').value
            };
            loadChanges();
        });
    }

    var autoBox = document.getElementById('lg-auto');
    if (autoBox) autoBox.addEventListener('change', scheduleAuto);

    // ---------- Azure sign-in ----------

    var azureButton = document.getElementById('lg-azure');
    var azureLabel = document.getElementById('lg-azure-label');
    var azureWho = document.getElementById('lg-azure-who');
    var azureError = document.getElementById('lg-azure-error');

    function renderAzure() {
        if (!azureButton) return;
        azureButton.hidden = !azure.configured;
        azureButton.disabled = false;
        var signedIn = azure.signedIn && !azure.needsSignIn;
        azureLabel.textContent = azure.needsSignIn ? 'Sign in to Azure again' : signedIn ? 'Sign out of Azure' : 'Sign in to Azure';
        azureButton.setAttribute('aria-pressed', signedIn ? 'true' : 'false');
        azureButton.classList.toggle('is-on', signedIn);
        if (azureWho) {
            azureWho.hidden = !azure.signedIn;
            azureWho.textContent = azure.signedIn ? 'Azure: ' + azure.accountName : '';
            azureWho.title = azure.signedIn ? 'Application Insights and Azure Monitor are read with this account.' : '';
        }
    }

    // Sections whose Azure reads change with the sign-in.
    function reloadAzureSections() {
        if (state.opsLoaded) loadOps(false);
    }

    if (azureButton && azure.configured) {
        azureButton.addEventListener('click', function () {
            azureButton.disabled = true;
            if (azureError) azureError.hidden = true;
            var signingIn = !azure.signedIn || azure.needsSignIn;
            (signingIn ? azure.signIn() : azure.signOut()).then(reloadAzureSections, function (err) {
                // A closed popup is not an error worth a banner; anything else is shown briefly.
                var code = err && (err.errorCode || '');
                if (code !== 'user_cancelled' && azureError) {
                    azureError.textContent = 'Azure sign-in did not finish. ' + (err && err.message ? err.message.split('\n')[0] : '');
                    azureError.hidden = false;
                }
            }).finally(renderAzure);
        });
        azure.onChange(renderAzure);
        // A session restored from this tab's storage reads with the user's account from the start.
        var wasSignedIn = azure.signedIn;
        azure.ready.then(function () { if (azure.signedIn && !wasSignedIn) reloadAzureSections(); renderAzure(); });
    }
    renderAzure();

    var resizeTimer;
    window.addEventListener('resize', function () {
        clearTimeout(resizeTimer);
        resizeTimer = setTimeout(function () { if (state.overview) renderChart(); }, 150);
    });

    readHash();
    markPills();
    markXPills();

    // First load: every section starts at once and fills in as its data arrives.
    loadHealth(false);
    loadOverview(false);
    loadTenants(false);
    if (state.selectedId) loadDetail(false);
    if (state.tab === 'ops') showTab('ops');
})();
