// Checks the offline copy of the documentation site (tools/docs/offline.py) the way a reader meets it: opened from the
// disk (file://) in Edge or Chrome, run headless. A page must show its navbar, an API page its sidebar, the filter of
// that sidebar and a link of it that opens the right page, the code blocks must be highlighted, and the search must find
// a page by a word of its text and say so when it finds none. A script or data file that fails to load, or a script
// error, fails the check.
//
//     node tools/docs/check-offline.mjs artifacts/help
//
// Needs Node 22 or later (the global WebSocket) and Edge or Chrome, found in the usual folders or at the path in the
// environment variable BROWSER. Exit 0 when every check passes, 1 with the failing checks listed.

import { spawn } from "node:child_process";
import { existsSync, mkdtempSync, readFileSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join, resolve } from "node:path";
import { pathToFileURL } from "node:url";

const folder = resolve(process.argv[2] ?? "artifacts/help");
const candidates = [
    process.env.BROWSER,
    "C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe",
    "C:/Program Files/Microsoft/Edge/Application/msedge.exe",
    "C:/Program Files/Google/Chrome/Application/chrome.exe",
    "C:/Program Files (x86)/Google/Chrome/Application/chrome.exe",
].filter(Boolean);
const browser = candidates.find((p) => existsSync(p));
if (!browser) {
    console.error("error: no Edge or Chrome found; set BROWSER to its path");
    process.exit(1);
}

const profile = mkdtempSync(join(tmpdir(), "ocad-help-"));
const child = spawn(
    browser,
    ["--headless", "--disable-gpu", "--remote-debugging-port=0", `--user-data-dir=${profile}`, "about:blank"],
    { stdio: "ignore" },
);

const failures = [];
const check = (ok, what, detail = "") => {
    console.log(`${ok ? "ok  " : "FAIL"} ${what}${detail ? ": " + detail : ""}`);
    if (!ok) failures.push(what);
};
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

async function connect() {
    for (let i = 0; i < 100; i++) {
        try {
            // The browser picks a free port and writes it, first line, to DevToolsActivePort of its profile.
            const port = readFileSync(join(profile, "DevToolsActivePort"), "utf8").split("\n")[0].trim();
            const list = await (await fetch(`http://127.0.0.1:${port}/json/list`)).json();
            const page = list.find((t) => t.type === "page");
            if (page) return page.webSocketDebuggerUrl;
        } catch {
            // the browser is still starting
        }
        await sleep(200);
    }
    throw new Error("the browser did not start");
}

try {
    const ws = new WebSocket(await connect());
    await new Promise((r) => (ws.onopen = r));
    let id = 0;
    const pending = new Map();
    const problems = [];
    const requests = new Map();
    ws.onmessage = (m) => {
        const msg = JSON.parse(m.data);
        if (msg.id && pending.has(msg.id)) {
            pending.get(msg.id)(msg);
            pending.delete(msg.id);
        } else if (msg.method === "Runtime.exceptionThrown") {
            problems.push(msg.params.exceptionDetails.exception?.description ?? msg.params.exceptionDetails.text);
        } else if (msg.method === "Runtime.consoleAPICalled" && msg.params.type === "error") {
            problems.push("console.error: " + msg.params.args.map((a) => a.value ?? a.description).join(" "));
        } else if (msg.method === "Network.requestWillBeSent") {
            requests.set(msg.params.requestId, msg.params.request.url);
        } else if (msg.method === "Network.loadingFailed" && !msg.params.canceled) {
            // A script, a data file or a style that did not load; a load cut short by the next navigation is "canceled".
            problems.push(`load failed: ${requests.get(msg.params.requestId) ?? msg.params.requestId} (${msg.params.errorText})`);
        }
    };
    const send = (method, params = {}) =>
        new Promise((r) => {
            const n = ++id;
            pending.set(n, r);
            ws.send(JSON.stringify({ id: n, method, params }));
        });
    const evaluate = async (expression) => {
        const r = await send("Runtime.evaluate", { expression, awaitPromise: true, returnByValue: true });
        return r.result?.result?.value;
    };
    const until = async (expression, what, ms = 20000) => {
        for (let t = 0; t < ms; t += 200) {
            const v = await evaluate(expression);
            if (v) return v;
            await sleep(200);
        }
        check(false, what, "did not appear");
        return undefined;
    };
    const open = async (relative) => {
        await send("Page.navigate", { url: pathToFileURL(join(folder, relative)).href });
        await sleep(500);
    };
    await send("Runtime.enable");
    await send("Page.enable");
    await send("Network.enable");

    // A guide: the navbar menu of the sections, the breadcrumb.
    await open("guides/presenter/plot.html");
    const nav = await until(`document.querySelectorAll('#navbar a.nav-link').length > 0 && document.querySelectorAll('#navbar a.nav-link').length`, "the navbar of a guide");
    check(nav > 0, "the navbar of a guide has entries", String(nav));
    const crumbs = await until(`document.querySelectorAll('#breadcrumb a').length`, "the breadcrumb of a guide");
    check(crumbs > 0, "the breadcrumb of a guide has entries", String(crumbs));
    check(await evaluate(`!document.getElementById('search-query').disabled`), "the search box is on");

    // The search, from a guide: a word of the text of a page, then a word no page has.
    await evaluate(`(() => { const q = document.getElementById('search-query'); q.value = 'plotting'; q.dispatchEvent(new Event('input')); })()`);
    const hits = await until(`document.querySelectorAll('.sr-item').length`, "the results of a search");
    check(hits > 0, "a search for 'plotting' has results", String(hits));
    const titles = await evaluate(`[...document.querySelectorAll('.sr-item .item-title')].map(e => e.textContent.trim())`);
    check((titles ?? []).some((t) => t.startsWith("Plotting to PDF")), "the first results include the plotting guide", JSON.stringify((titles ?? []).slice(0, 3)));
    await evaluate(`(() => { const q = document.getElementById('search-query'); q.value = 'zzzqqqxxx'; q.dispatchEvent(new Event('input')); })()`);
    const none = await until(`document.querySelector('.search-list')?.textContent.includes('No results')`, "the answer to a search with no result");
    check(!!none, "a search for a word no page has says so");

    // An API page: the sidebar, and a link of it.
    await open("api/OpenCAD2D.Affine2.html");
    const entries = await until(`document.querySelectorAll('#toc li').length`, "the sidebar of an API page");
    check(entries > 1, "the sidebar of an API page has entries", String(entries));
    const target = await evaluate(`(() => { const a = [...document.querySelectorAll('#toc a.nav-link[href]')].find(a => !a.href.endsWith('#') && !a.href.includes('#')); return a ? a.href : null; })()`);
    check(!!target, "the sidebar has a link to a page", target ?? "");
    if (target) {
        await evaluate(`[...document.querySelectorAll('#toc a.nav-link[href]')].find(a => a.href === ${JSON.stringify(target)}).click()`);
        const arrived = await until(`window.location.href === ${JSON.stringify(target)} && document.title.length > 0 && document.title`, "the page of the sidebar link");
        check(!!arrived, "a sidebar link opens its page", arrived ?? "");
        const more = await until(`document.querySelectorAll('#toc li').length`, "the sidebar of the page opened");
        check(more > 1, "the page opened has its sidebar too", String(more));
    }

    // The filter of the sidebar: a word of one name leaves fewer entries, and the filter's own entries stay.
    const filtered = await evaluate(`(async () => {
        const input = document.querySelector('#toc form.filter input');
        input.value = 'Affine2';
        input.dispatchEvent(new Event('input', { bubbles: true }));
        for (let i = 0; i < 50; i++) {
            await new Promise((r) => setTimeout(r, 200));
            const n = document.querySelectorAll('#toc li').length;
            if (n > 0 && n < ${entries} / 2) return n;
        }
        return 0;
    })()`);
    check(filtered > 0, "the filter of the sidebar narrows its entries", `${entries} -> ${filtered}`);

    // A code block of a guide is highlighted by the highlighter the page loads.
    await open("guides/presenter/lisp.html");
    const lit = await until(`document.querySelectorAll('pre code.hljs').length`, "the highlighted code of a guide");
    check(lit > 0, "the code blocks of a guide are highlighted", String(lit));

    check(problems.length === 0, "no script error on the pages", problems.slice(0, 3).join(" | "));
    ws.close();
} catch (error) {
    check(false, "the check ran", String(error));
} finally {
    child.kill();
    await sleep(500);
    try {
        rmSync(profile, { recursive: true, force: true });
    } catch {
        // the browser still holds a file of its profile; the folder is in the temporary folder
    }
}

if (failures.length > 0) {
    console.error(`${failures.length} check(s) failed.`);
    process.exit(1);
}
console.log("All checks passed.");
