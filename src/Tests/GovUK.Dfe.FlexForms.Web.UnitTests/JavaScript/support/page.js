// A page in jsdom with some of the Web's own scripts loaded into it, a fetch stub that records each request, and
// any script error collected so a test can check there were none.
'use strict';

const fs = require('node:fs');
const path = require('node:path');
const { JSDOM, VirtualConsole } = require('jsdom');

const WEB = path.resolve(__dirname, '..', '..', '..', '..', 'GovUK.Dfe.FlexForms.Web');
const SCRIPTS = path.join(WEB, 'wwwroot', 'js');

// jsdom can't navigate or submit forms; tests check what would have been sent instead.
const NOT_IMPLEMENTED = /Not implemented: (HTMLFormElement\.prototype\.(requestSubmit|submit)|navigation)/;

function webFile(...parts) {
    return path.join(WEB, ...parts);
}

/**
 * Loads <body> into jsdom, then runs <scripts> (paths under wwwroot/js) in order, as the page's script tags would.
 * <fetch>(url, init) answers the page's requests; without it every request fails. <beforeScripts>(window) runs first.
 */
function openPage(body, scripts, { fetch, beforeScripts, url = 'https://alpha.integration.test/' } = {}) {
    const scriptErrors = [];
    const consoleErrors = [];
    const virtualConsole = new VirtualConsole();
    virtualConsole.on('jsdomError', (error) => {
        if (!NOT_IMPLEMENTED.test(error.message)) scriptErrors.push(error);
    });
    virtualConsole.on('error', (...args) => consoleErrors.push(args.map(String).join(' ')));

    const dom = new JSDOM(`<!DOCTYPE html><html lang="en"><head></head><body>${body}</body></html>`, {
        url,
        runScripts: 'outside-only',
        pretendToBeVisual: true,
        virtualConsole
    });
    const window = dom.window;

    const requests = [];
    window.fetch = (requestUrl, init) => {
        requests.push({ url: String(requestUrl), init: init || {} });
        return fetch ? Promise.resolve(fetch(String(requestUrl), init || {})) : Promise.reject(new Error('No fetch stub'));
    };
    window.HTMLElement.prototype.scrollIntoView = function () { };

    if (beforeScripts) beforeScripts(window);
    for (const script of scripts) {
        window.eval(fs.readFileSync(path.join(SCRIPTS, script), 'utf8'));
    }

    return { dom, window, document: window.document, requests, scriptErrors, consoleErrors };
}

/** A fetch answer: <status>, and <body> as its JSON. */
function respond(status, body) {
    return { ok: status >= 200 && status < 300, status, statusText: String(status), json: () => Promise.resolve(body) };
}

/** Waits for promises and zero-delay timers the page started. */
async function settle(window, rounds = 3) {
    for (let i = 0; i < rounds; i++) await new Promise((resolve) => window.setTimeout(resolve, 0));
}

/** Waits, up to five seconds, for <predicate> to hold; slow CI runners need the room. */
async function waitFor(window, predicate, what) {
    const until = Date.now() + 5000;
    while (!predicate()) {
        if (Date.now() > until) throw new Error(`Timed out waiting for ${what}`);
        await new Promise((resolve) => window.setTimeout(resolve, 10));
    }
}

function normalise(text) {
    return (text || '').replace(/\s+/g, ' ').trim();
}

module.exports = { openPage, respond, settle, waitFor, normalise, webFile };
