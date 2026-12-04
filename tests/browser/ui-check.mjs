// Real-browser check of the Fides sign-in screens (WI-0031, FID-UX-002..015,
// protocol 7.8 "browser-wasm"). It serves the built site (scripts/build-ui.sh)
// under the content security policy docs/client/UI.md asks applications to
// ship, and a stand-in GitHub authorize page and exchange on another site
// that answer with the exchange core's own bytes (dist/ui-fixture.json,
// written by UiEngineTests). Then it drives Chromium through every flow by
// keyboard, scans each screen with axe-core for WCAG 2.2 A and AA, and checks
// the screens at 320 CSS pixels and at 200% text.
//
// Needs Playwright with Chromium and @axe-core/playwright on NODE_PATH. It
// prints one line per check, then FIDES-UI-BROWSER-OK and exits 0, or names
// the failed checks and exits 1.
import http from "node:http";
import fs from "node:fs";
import path from "node:path";
import { createRequire } from "node:module";

const require = createRequire(import.meta.url);
const { chromium } = require("playwright");
const { AxeBuilder } = require("@axe-core/playwright");

const site = path.resolve(process.argv[2]);
const fixture = JSON.parse(fs.readFileSync(process.argv[3], "utf8"));
const results = [];
const check = (name, condition, detail = "") => {
  results.push({ name, ok: Boolean(condition), detail });
  console.log(`${condition ? "ok  " : "FAIL"} ${name}${condition || !detail ? "" : `: ${detail}`}`);
};

const listen = (handler, host) =>
  new Promise((resolve) => {
    const server = http.createServer(handler);
    server.listen(0, host, () => resolve(server));
  });

// What the stand-ins do next; each scenario sets it.
const behaviour = { provider: "approve", providerDelayMs: 0, token: "answer", tokenDelayMs: 0, configFailures: 0 };
let framedRequests = 0;
const leakedReferers = [];
let configuration = {};
const tokenRequests = [];

const types = { ".html": "text/html", ".js": "text/javascript", ".mjs": "text/javascript", ".css": "text/css", ".svg": "image/svg+xml", ".json": "application/json", ".wasm": "application/wasm", ".dat": "application/octet-stream", ".map": "application/json" };

let exchangeOrigin = "";
const csp = () =>
  [
    "default-src 'none'",
    "script-src 'self' 'wasm-unsafe-eval'",
    "style-src 'self'",
    "img-src 'self'",
    `connect-src 'self' ${exchangeOrigin}`,
    "font-src 'self'",
    "object-src 'none'",
    "base-uri 'none'",
    "form-action 'self'",
    "frame-ancestors 'none'",
    "require-trusted-types-for 'script'",
    "trusted-types 'none'",
  ].join("; ");

const app = await listen((request, response) => {
  const url = new URL(request.url, "http://localhost");
  if (request.headers["sec-fetch-dest"] === "iframe") framedRequests += 1;
  if (/[?&](code|state|error)=/.test(request.headers.referer ?? "")) leakedReferers.push(`${url.pathname} <- ${request.headers.referer}`);
  if (url.pathname === "/fides-ui.json" && behaviour.configFailures > 0) {
    behaviour.configFailures -= 1;
    response.writeHead(503, { "Content-Type": "text/plain", "Cache-Control": "no-store" });
    response.end("Service Unavailable");
    return;
  }
  if (url.pathname === "/fides-ui.json") {
    response.writeHead(200, { "Content-Type": "application/json", "Cache-Control": "no-store" });
    response.end(JSON.stringify(configuration));
    return;
  }
  const relative = decodeURIComponent(url.pathname).replace(/^\/+/, "");
  let file = path.join(site, relative);
  if (!file.startsWith(site) || !path.extname(relative) || !fs.existsSync(file)) file = path.join(site, "index.html");
  response.writeHead(200, { "Content-Type": types[path.extname(file)] ?? "application/octet-stream", "Content-Security-Policy": csp(), "X-Content-Type-Options": "nosniff", "Referrer-Policy": "no-referrer" });
  response.end(fs.readFileSync(file));
}, "localhost");
const appOrigin = `http://localhost:${app.address().port}`;

const cors = { "Access-Control-Allow-Origin": appOrigin, "Access-Control-Allow-Headers": "content-type", "Access-Control-Allow-Methods": "POST", Vary: "Origin" };
const exchange = await listen((request, response) => {
  const url = new URL(request.url, "http://127.0.0.1");
  if (url.pathname === "/login/oauth/authorize") {
    const back = new URL(url.searchParams.get("redirect_uri"));
    back.searchParams.set("state", url.searchParams.get("state"));
    if (behaviour.provider === "deny") back.searchParams.set("error", "access_denied");
    else back.searchParams.set("code", behaviour.provider === "approve" ? "good" : behaviour.provider);
    setTimeout(() => { response.writeHead(302, { Location: back.toString() }); response.end(); }, behaviour.providerDelayMs);
    return;
  }
  if (url.pathname === "/frame") {
    response.writeHead(200, { "Content-Type": "text/html" });
    response.end(`<!doctype html><title>framer</title><iframe id="victim" src="${appOrigin}/sign-in" width="600" height="400"></iframe>`);
    return;
  }
  if (request.method === "OPTIONS") { response.writeHead(204, cors); response.end(); return; }
  let body = "";
  request.on("data", (chunk) => { body += chunk; });
  request.on("end", () => {
    if (url.pathname === "/v1/token") {
      const code = JSON.parse(body).code;
      tokenRequests.push(code);
      if (code === "hang") return; // never answered: the engine's timeout decides
      const [status, text] = code === "good" ? [200, fixture.grant] : code === "denied" ? [403, fixture.denied] : [503, fixture.outage];
      setTimeout(() => { response.writeHead(status, { ...cors, "Content-Type": "application/json" }); response.end(text); }, behaviour.tokenDelayMs);
      return;
    }
    if (url.pathname === "/v1/revoke") { response.writeHead(204, cors); response.end(); return; }
    response.writeHead(404, cors); response.end();
  });
}, "127.0.0.1");
exchangeOrigin = `http://127.0.0.1:${exchange.address().port}`;

const configure = (overrides = {}) => {
  configuration = {
    application: "chrona-test",
    applicationName: "Chrona",
    clientId: "Iv23fixtureclientid",
    redirectUri: `${appOrigin}/auth/callback`,
    exchange: exchangeOrigin,
    authorizeUrl: `${exchangeOrigin}/login/oauth/authorize`,
    privacyUrl: `${appOrigin}/privacy`,
    supportUrl: `${appOrigin}/support`,
    timeoutSeconds: 10,
    ...overrides,
  };
};

const browser = await chromium.launch();
const failures = [];

const screen = (page, name, timeout = 20000) =>
  page.waitForSelector(`main[data-screen="${name}"]`, { timeout }).catch(async (error) => {
    const shown = await page.evaluate(() => document.querySelector("main")?.getAttribute("data-screen")).catch(() => "unknown");
    throw new Error(`expected screen ${name}, showing ${shown}; console: ${failures.slice(-3).join(" | ")}; ${error.message.split("\n")[0]}`);
  });
const focusedHeading = (page) => page.evaluate(() => document.activeElement?.tagName === "H1" ? document.activeElement.textContent.trim() : null);
const announced = (page) => page.locator("p[role=status][aria-live]").textContent();

// axe-core ships target-size (WCAG 2.5.8) disabled; a WCAG 2.2 AA scan turns it on.
const scanner = (page, tags) => new AxeBuilder({ page }).withTags(tags).options({ rules: { "target-size": { enabled: true } } });

const axe = async (page, label) => {
  const scan = await scanner(page, ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa", "wcag22aa"]).analyze();
  check(`axe WCAG 2.2 AA: ${label}`, scan.violations.length === 0, scan.violations.map((v) => `${v.id} (${v.nodes.length})`).join(", "));
  if (scan.incomplete.length > 0) console.log(`     needs review (${label}): ${scan.incomplete.map((x) => `${x.id}: ${x.nodes.map((n) => n.any.map((a) => a.message).join("/")).join(" ; ")}`).join(" | ")}`);
};

// 320 CSS pixels wide (WCAG 1.4.10) and 200% text (WCAG 1.4.4): no
// horizontal scrolling, and the heading and actions stay visible.
const reflow = async (page, label) => {
  const original = page.viewportSize();
  await page.setViewportSize({ width: 320, height: 640 });
  const narrow = await page.evaluate(() => document.documentElement.scrollWidth);
  check(`320px wide without horizontal scrolling: ${label}`, narrow <= 320, `scrollWidth ${narrow}`);
  await page.setViewportSize({ width: 640, height: 800 });
  await page.evaluate(() => { document.documentElement.style.fontSize = "200%"; });
  const zoomed = await page.evaluate(() => ({
    width: document.documentElement.scrollWidth,
    hidden: [...document.querySelectorAll("main h1, main button, main a.forma-button")].filter((e) => {
      const r = e.getBoundingClientRect();
      return r.width === 0 || r.height === 0 || r.right > document.documentElement.clientWidth + 1;
    }).length,
  }));
  check(`200% text without loss: ${label}`, zoomed.width <= 640 && zoomed.hidden === 0, JSON.stringify(zoomed));
  await page.evaluate(() => { document.documentElement.style.fontSize = ""; });
  await page.setViewportSize(original);
};

// Reduced motion, forced colours and WCAG 1.4.12 text spacing: the spinner
// stops moving, every control keeps a visible edge, and nothing overflows.
const robustness = async (page, label) => {
  await page.emulateMedia({ reducedMotion: "reduce" });
  const moving = await page.evaluate(() => [...document.querySelectorAll(".forma-spinner__indicator")]
    .filter((e) => e.getClientRects().length > 0)
    .map((e) => getComputedStyle(e))
    .filter((c) => c.animationName !== "none" && parseFloat(c.animationDuration) > 0.01 && c.animationPlayState === "running" && c.animationIterationCount === "infinite").length);
  check(`reduced motion stops the spinner: ${label}`, moving === 0, `${moving} still spinning`);
  await page.emulateMedia({ reducedMotion: null, forcedColors: "active" });
  const edgeless = await page.evaluate(() => [...document.querySelectorAll("main button, main a.forma-button")]
    .filter((e) => e.getClientRects().length > 0)
    .filter((e) => { const c = getComputedStyle(e); return c.borderTopStyle === "none" || parseFloat(c.borderTopWidth) === 0; }).length);
  check(`forced colours keep every control's edge: ${label}`, edgeless === 0, `${edgeless} without a border`);
  await page.emulateMedia({ forcedColors: null });
  const spaced = await page.evaluate(() => {
    const style = document.createElement("style");
    style.textContent = "* { line-height: 1.5 !important; letter-spacing: 0.12em !important; word-spacing: 0.16em !important; } p { margin-block-end: 2em !important; }";
    document.head.append(style);
    const clipped = [...document.querySelectorAll("main h1, main p, main button, main a")]
      .filter((e) => e.getClientRects().length > 0 && e.scrollWidth > e.clientWidth + 1 && getComputedStyle(e).overflowX !== "visible").length;
    const width = document.documentElement.scrollWidth;
    style.remove();
    return { clipped, width, viewport: document.documentElement.clientWidth };
  });
  check(`text spacing without loss: ${label}`, spaced.clipped === 0 && spaced.width <= spaced.viewport, JSON.stringify(spaced));
};

// Tabs through the page: focus never lands on a hidden element, and comes
// back round (no keyboard trap).
const tabCycle = async (page, label) => {
  const seen = [];
  let hidden = 0;
  for (let i = 0; i < 25; i += 1) {
    await page.keyboard.press("Tab");
    const info = await page.evaluate(() => {
      const e = document.activeElement;
      if (!e || e === document.body) return { id: "body", visible: true };
      const r = e.getBoundingClientRect();
      const style = getComputedStyle(e);
      return { id: e.outerHTML.slice(0, 60), visible: r.width > 0 && r.height > 0 && style.visibility !== "hidden" };
    });
    if (!info.visible && !info.id.includes("forma-skip-link")) hidden += 1;
    seen.push(info.id);
  }
  const distinct = new Set(seen).size;
  check(`keyboard: no trap and no hidden focus: ${label}`, hidden === 0 && distinct >= 2 && distinct < 25, `distinct ${distinct}, hidden ${hidden}`);
};

const pressOn = async (page, name) => {
  for (let i = 0; i < 30; i += 1) {
    await page.keyboard.press("Tab");
    const text = await page.evaluate(() => document.activeElement?.textContent?.trim() ?? "");
    if (text === name) { await page.keyboard.press("Enter"); return true; }
  }
  return false;
};

// Records, in this tab's session storage, every screen the engine shows and
// when, so waits that end in a navigation can be checked afterwards.
const screenLog = () => {
  const write = (entry) => {
    const log = JSON.parse(sessionStorage.getItem("ui-check-log") ?? "[]");
    log.push({ ...entry, at: performance.timeOrigin + performance.now() });
    sessionStorage.setItem("ui-check-log", JSON.stringify(log));
  };
  document.addEventListener("keydown", (e) => { if (e.key === "Enter") write({ event: "enter" }); }, true);
  document.addEventListener("click", () => write({ event: "click" }), true);
  document.addEventListener("securitypolicyviolation", (e) => write({ violation: e.violatedDirective, blocked: e.blockedURI }));
  new MutationObserver(() => {
    const main = document.querySelector("main");
    if (!main) return;
    const spinner = main.querySelector(".forma-spinner");
    const shown = main.getAttribute("data-screen");
    const last = JSON.parse(sessionStorage.getItem("ui-check-log") ?? "[]").filter((x) => x.screen).at(-1);
    if (shown && last?.screen !== shown) write({ screen: shown, address: location.pathname + location.search, spinner: Boolean(spinner && spinner.getBoundingClientRect().height > 0), label: spinner?.textContent?.trim() ?? "" });
  }).observe(document, { subtree: true, childList: true, attributes: true });
  // The slow notes change by CSS alone, so they are sampled.
  setInterval(() => {
    const note = document.querySelector("main .forma-startup__slow");
    if (note) write({ slow: document.querySelector("main").getAttribute("data-screen"), visible: getComputedStyle(note).visibility === "visible", text: note.textContent });
  }, 250);
};

// The accessibility scans run in contexts that do not enforce the page's
// policy: axe-core injects its own script, which Trusted Types would refuse,
// and a refused scan would report nothing. The policy itself is checked in a
// strict context below, where the engine must still run.
const newPage = async ({ strict = false } = {}) => {
  const context = await browser.newContext({ viewport: { width: 1024, height: 768 }, bypassCSP: !strict });
  await context.addInitScript(screenLog);
  const page = await context.newPage();
  page.on("console", (message) => { if (message.type() === "error") failures.push(message.text()); });
  return page;
};

try {
  // ---- Landing, deep link, keyboard sign-in, callback, account (S1..S4) ----
  configure();
  behaviour.providerDelayMs = 600;
  behaviour.tokenDelayMs = 600;
  let page = await newPage();
  const landing = await page.goto(`${appOrigin}/`);
  check("FID-UX-013 the page carries frame-ancestors 'none'", (landing.headers()["content-security-policy"] ?? "").includes("frame-ancestors 'none'"));
  await screen(page, "landing");
  check("FID-UX-009 focus moves to the landing heading", (await focusedHeading(page))?.startsWith("Fides keeps sign-in"));
  check("FID-UX-004 the logo has its text name beside it", await page.locator("header .forma-app-identity__name").isVisible());
  check("FID-UX-004 purpose, shared data, privacy and support", await page.locator('[data-requirement-id="FID-UX-004"]').isVisible()
    && (await page.locator("text=What signing in shares").count()) === 1
    && (await page.locator("main a", { hasText: "Privacy" }).getAttribute("href")) === `${appOrigin}/privacy`
    && (await page.locator("main a", { hasText: "Support" }).getAttribute("href")) === `${appOrigin}/support`);
  const tokens = await page.evaluate(() => ({
    heading: getComputedStyle(document.querySelector("main h1")).color,
    border: getComputedStyle(document.querySelector("main button")).borderTopColor,
  }));
  check("FID-UX-003 the screens take their colours from the Fides brand manifest", tokens.heading === "rgb(14, 26, 43)" && tokens.border === "rgb(107, 119, 133)", JSON.stringify(tokens));
  await axe(page, "landing");
  await reflow(page, "landing");
  await robustness(page, "landing");
  await tabCycle(page, "landing");

  // A deep link that needs sign-in: the sign-in screen keeps the target.
  await page.goto(`${appOrigin}/account`);
  await screen(page, "sign-in");
  const deepLink = new URL(page.url());
  const carried = JSON.parse(await page.evaluate(() => sessionStorage.getItem("fides.ui.tab")) ?? "{}");
  check("FID-UX-002 a deep link leads to sign-in carrying its target", deepLink.pathname === "/sign-in" && deepLink.searchParams.get("returnTo") === "/account" && carried.returnTo === "/account", `${deepLink.pathname}${deepLink.search} ${JSON.stringify(carried.returnTo)}`);
  check("FID-UX-009 focus moves to the sign-in heading", (await focusedHeading(page)) === "Sign in to Chrona");
  check("FID-UX-009 the live region announces the sign-in screen", (await announced(page)) === "Sign in to Chrona");
  const link = page.locator('[data-requirement-id="FID-UX-005"]');
  const href = await link.getAttribute("href");
  check("FID-UX-013 sign-in is a top-level link to the provider's real address", href.startsWith(`${exchangeOrigin}/login/oauth/authorize?`) && (await link.evaluate((e) => e.tagName)) === "A");
  check("FID-UX-013 the provider's address is shown", (await page.locator("main strong").first().textContent()) === new URL(exchangeOrigin).host);
  await axe(page, "sign-in");
  await reflow(page, "sign-in");

  check("FID-UX-009 sign-in is reachable by keyboard", await pressOn(page, "Sign in with GitHub"));
  await screen(page, "account");
  const log = JSON.parse(await page.evaluate(() => sessionStorage.getItem("ui-check-log")));
  const pressed = log.filter((x) => x.event === "enter").at(-1);
  const redirecting = log.find((x) => x.screen === "redirecting" && x.at >= pressed.at);
  const callback = log.find((x) => x.screen === "callback");
  check("FID-UX-006 the redirecting indicator appears within 100 ms", redirecting && redirecting.spinner && redirecting.at - pressed.at < 100, JSON.stringify(redirecting && redirecting.at - pressed.at));
  check("FID-UX-006 the indicator has an accessible name", redirecting && redirecting.label.length > 10, redirecting?.label);
  check("FID-UX-005 the callback shows its indicator before the application", callback && callback.spinner && log.findIndex((x) => x.screen === "callback") < log.findIndex((x) => x.screen === "account"));
  check("FID-UX-006 no wait is a blank frame", log.filter((x) => ["redirecting", "callback"].includes(x.screen)).every((x) => x.spinner));
  check("FID-UX-005 code and state leave the address bar", !page.url().includes("code=") && !page.url().includes("state="));
  check("FID-UX-002 sign-in returns to the deep link, with no code in the address", new URL(page.url()).pathname === "/account" && !page.url().includes("code"));
  check("FID-UX-005 the person is signed in as GitHub's user", (await page.locator("main strong").textContent()) === "The Octocat");
  check("FID-UX-009 focus moves to the signed-in heading", (await focusedHeading(page))?.startsWith("You are signed in"));
  await axe(page, "signed in");

  // Sign-out by keyboard (S11, S12).
  check("FID-UX-009 sign-out is reachable by keyboard", await pressOn(page, "Sign out"));
  await screen(page, "signed-out");
  check("FID-UX-009 focus moves to the signed-out heading", (await focusedHeading(page)) === "You are signed out");
  await axe(page, "signed out");
  await page.close();

  // ---- An invalid callback (S5): refused before any application content ----
  page = await newPage();
  await page.goto(`${appOrigin}/auth/callback?code=stolen&state=forged`);
  await screen(page, "sign-in-failed");
  check("FID-UX-005 an invalid state is refused before application content", (await page.locator("text=You are signed in").count()) === 0 && !tokenRequests.includes("stolen"));
  check("FID-UX-010 the refusal is shown as an authentication failure", (await page.locator("[data-failure-class]").getAttribute("data-failure-class")) === "authentication");
  check("FID-UX-007 plain wording, a reference and no code", (await focusedHeading(page)) === "Sign-in could not be completed"
    && /^FID-[A-Z0-9]{5}$/.test(await page.locator("main code").textContent())
    && !(await page.locator("main").textContent()).includes("state_invalid"));
  await axe(page, "sign-in could not be completed");
  await reflow(page, "sign-in could not be completed");
  await tabCycle(page, "sign-in could not be completed");
  await page.keyboard.press("Shift+Tab");
  check("FID-UX-007 the recovery action starts sign-in again", await pressOn(page, "Sign in again"));
  await screen(page, "sign-in");
  await page.close();

  // ---- Cancelled at GitHub (S6), denied (S7), outage (S8), timeout ----
  const outcome = async (provider, expected, expectedClass, label) => {
    behaviour.provider = provider;
    const p = await newPage();
    await p.goto(`${appOrigin}/sign-in`);
    await screen(p, "sign-in");
    await p.locator('[data-requirement-id="FID-UX-005"]').click();
    await screen(p, expected, 30000);
    check(`FID-UX-010 ${label} is shown as ${expectedClass}`, (await p.locator("[data-failure-class]").getAttribute("data-failure-class")) === expectedClass);
    return p;
  };
  behaviour.providerDelayMs = 0;
  behaviour.tokenDelayMs = 0;
  page = await outcome("deny", "sign-in-cancelled", "authentication", "cancelling at GitHub");
  await axe(page, "sign-in cancelled");
  await page.close();
  page = await outcome("denied", "not-permitted", "authorization", "repository_access_denied");
  check("FID-UX-010 a denial never offers signing in again", (await page.locator("button", { hasText: "Sign in again" }).count()) === 0 && (await page.locator("button", { hasText: "Go to the start page" }).count()) === 1);
  await axe(page, "not permitted");
  await reflow(page, "not permitted");
  await robustness(page, "not permitted");
  await page.close();
  page = await outcome("unavailable", "service-unavailable", "outage", "provider_unavailable");
  check("FID-UX-010 an outage offers a retry and says it is not the person's fault", (await page.locator("button", { hasText: "Try again" }).count()) === 1 && (await page.locator("main").textContent()).includes("not caused by anything you did"));
  await axe(page, "service unavailable");
  await page.close();
  configure({ timeoutSeconds: 2 });
  page = await outcome("hang", "service-unavailable", "outage", "an exchange that does not answer within the timeout");
  await page.close();

  // ---- Slow waits explain themselves after 3 s (S3 slow, S4 slow) ----
  configure();
  behaviour.provider = "approve";
  behaviour.providerDelayMs = 6000;
  behaviour.tokenDelayMs = 4500;
  page = await newPage();
  await page.goto(`${appOrigin}/sign-in`);
  await screen(page, "sign-in");
  await page.locator('[data-requirement-id="FID-UX-005"]').click({ noWaitAfter: true });
  await screen(page, "callback", 15000);
  const samples = JSON.parse(await page.evaluate(() => sessionStorage.getItem("ui-check-log")));
  const clicked = samples.filter((x) => x.event === "click").at(-1).at;
  const redirectSamples = samples.filter((x) => x.slow === "redirecting");
  const hiddenEarly = redirectSamples.filter((x) => x.at - clicked < 2500).every((x) => !x.visible);
  const shownLate = redirectSamples.filter((x) => x.at - clicked > 3500).some((x) => x.visible);
  check("FID-UX-006 the redirecting wait explains itself only after 3 s", redirectSamples.length > 4 && hiddenEarly && shownLate, `${redirectSamples.length} samples`);
  check("FID-UX-013 the slow redirect shows the provider's real address", redirectSamples.some((x) => x.text.includes(`${exchangeOrigin}/login/oauth/authorize`)));
  const slowNote = () => ({ visible: getComputedStyle(document.querySelector("main .forma-startup__slow")).visibility === "visible" });
  await axe(page, "callback in progress");
  await reflow(page, "callback in progress");
  await robustness(page, "callback in progress");
  await page.waitForTimeout(3300);
  check("FID-UX-006 the callback wait explains itself after 3 s", (await page.evaluate(slowNote)).visible);
  // No target was carried, so sign-in resumes at home.
  await screen(page, "landing", 15000);
  await page.close();
  behaviour.tokenDelayMs = 0;

  // ---- The session-lifetime warning (S13) and re-authentication ----
  configure({ maxLifetimeSeconds: 14, warnBeforeSeconds: 12 });
  behaviour.providerDelayMs = 0;
  page = await newPage();
  await page.goto(`${appOrigin}/account`);
  await screen(page, "sign-in");
  await page.locator('[data-requirement-id="FID-UX-005"]').click();
  await screen(page, "account");
  await page.waitForSelector('[data-requirement-id="FID-UX-015"]', { timeout: 10000 });
  check("FID-UX-015 the warning appears before the session ends, without taking focus", (await focusedHeading(page))?.startsWith("You are signed in"));
  check("FID-UX-009 the warning is announced", (await announced(page)).includes("session ends soon"));
  await axe(page, "expiry warning");
  await reflow(page, "expiry warning");
  check("FID-UX-015 re-authenticate is reachable by keyboard", await pressOn(page, "Sign in again now"));
  await screen(page, "sign-in");
  check("FID-UX-015 re-authentication carries the current route", new URL(page.url()).searchParams.get("returnTo") === "/account");
  await page.locator('[data-requirement-id="FID-UX-005"]').click();
  await screen(page, "account");
  check("FID-UX-015 re-authentication returns to the route", new URL(page.url()).pathname === "/account");
  await page.waitForSelector('main[data-screen="session-expired"]', { timeout: 20000 });
  check("FID-UX-007 the session-expired screen offers sign-in again", (await page.locator("button", { hasText: "Sign in again" }).count()) === 1);
  await axe(page, "session expired");
  check("FID-UX-015 signing in again after expiry is reachable by keyboard", await pressOn(page, "Sign in again"));
  await screen(page, "sign-in");
  check("FID-UX-015 signing in again after expiry carries the route", new URL(page.url()).searchParams.get("returnTo") === "/account", page.url());
  await page.locator('[data-requirement-id="FID-UX-005"]').click();
  await screen(page, "account");
  check("FID-UX-015 signing in again after expiry lands on the route", new URL(page.url()).pathname === "/account" && new URL(page.url()).search === "", page.url());
  await page.close();

  // ---- The configuration fails (S8): the callback query still leaves, and try-again recovers ----
  configure();
  behaviour.configFailures = 1;
  page = await newPage();
  await page.goto(`${appOrigin}/auth/callback?code=stolen&state=forged`);
  await screen(page, "service-unavailable");
  check("FID-UX-005 with the configuration down, code and state still leave the address", !page.url().includes("code=") && !page.url().includes("state=") && new URL(page.url()).pathname === "/auth/callback", page.url());
  const historyLength = await page.evaluate(() => history.length);
  check("FID-UX-007 try-again is reachable by keyboard", await pressOn(page, "Try again"));
  await screen(page, "sign-in-failed");
  check("FID-UX-006 try-again loads the configuration again without navigating", (await page.evaluate(() => history.length)) === historyLength && !tokenRequests.includes("stolen"));
  await page.close();

  // ---- Framing and the content security policy (FID-UX-013, FID-UX-014) ----
  // The frame's document is requested, answered, and refused by the browser:
  // the frame ends on Chromium's error page, never on the sign-in page.
  page = await newPage({ strict: true });
  const before = framedRequests;
  await page.goto(`${exchangeOrigin}/frame`, { waitUntil: "load" });
  const framed = page.frames().find((f) => f !== page.mainFrame());
  check("FID-UX-013 embedding the sign-in page in a frame is blocked", framedRequests > before && framed !== undefined && framed.url().startsWith("chrome-error://"), framed?.url());
  await page.close();

  // ---- One whole flow under the enforced policy (FID-UX-014) ----
  configure();
  behaviour.provider = "approve";
  page = await newPage({ strict: true });
  const strictLanding = await page.goto(`${appOrigin}/account`);
  check("FID-UX-014 the page is served with the policy", (strictLanding.headers()["content-security-policy"] ?? "").includes("require-trusted-types-for 'script'"));
  await screen(page, "sign-in");
  await page.locator('[data-requirement-id="FID-UX-005"]').click();
  await screen(page, "account");
  check("FID-UX-014 under the policy, sign-in and the callback complete", new URL(page.url()).pathname === "/account" && (await page.locator("main strong").textContent()) === "The Octocat");
  await page.locator("button", { hasText: "Sign out" }).click();
  await screen(page, "signed-out");
  const strictLog = JSON.parse(await page.evaluate(() => sessionStorage.getItem("ui-check-log")) ?? "[]");
  const violations = strictLog.filter((x) => x.violation);
  check("FID-UX-014 the WebAssembly engine runs the whole flow with no policy violation", strictLog.some((x) => x.screen === "callback") && violations.length === 0, JSON.stringify(violations.slice(0, 3)));
  check("FID-UX-005 no screen was drawn while code or state was in the address", strictLog.filter((x) => x.screen && x.screen !== "starting").every((x) => !/[?&](code|state)=/.test(x.address)), JSON.stringify(strictLog.filter((x) => x.screen).map((x) => x.address)));

  await page.goto(`${appOrigin}/`);
  await screen(page, "landing");
  const injected = await page.evaluate(async () => {
    try {
      const script = document.createElement("script");
      script.textContent = "window.__fidesInjected = true";
      document.body.append(script);
    } catch { /* Trusted Types refused the assignment */ }
    const inline = document.createElement("div");
    try { inline.innerHTML = "<img src=x onerror=\"window.__fidesInjected = true\">"; document.body.append(inline); } catch { /* refused */ }
    await new Promise((resolve) => setTimeout(resolve, 300));
    return window.__fidesInjected === true;
  });
  check("FID-UX-014 an injected inline script does not run under the policy", !injected);
  await page.close();

  // A seeded defective screen: the scan must see contrast and target-size failures.
  page = await newPage();
  await page.goto(`${appOrigin}/`);
  await screen(page, "landing");
  await page.evaluate(() => {
    const bad = document.createElement("p");
    bad.textContent = "Low contrast text";
    bad.style.color = "#b0b0b0";
    document.querySelector("main section").append(bad);
    // Two touching 8px targets in their own row (the panel's stack gap would
    // otherwise space them far enough apart for the spacing exception).
    const row = document.createElement("div");
    row.style.cssText = "display:flex;gap:0";
    for (const label of ["x", "y"]) {
      const tiny = document.createElement("button");
      tiny.textContent = label;
      tiny.style.cssText = "width:8px;height:8px;padding:0;min-block-size:0;min-inline-size:0;font-size:6px;border:0;margin:0";
      row.append(tiny);
    }
    document.querySelector("main section").append(row);
  });
  const seeded = await scanner(page, ["wcag2aa", "wcag22aa"]).analyze();
  const ids = seeded.violations.map((v) => v.id);
  check("FID-UX-008 the scan detects a seeded contrast failure", ids.includes("color-contrast"), ids.join(","));
  check("FID-UX-008 the scan detects a seeded target-size failure", ids.includes("target-size"), ids.join(","));
  await page.close();

  const unexpected = failures.filter((text) => !text.includes("Refused to frame") && !text.includes("frame-ancestors") && !text.includes("Trusted") && !text.includes("Content Security Policy") && !text.includes("Failed to load resource"));
  check("FID-UX-005 no request carried the callback query as its Referer", leakedReferers.length === 0, leakedReferers.slice(0, 2).join(" | "));
  check("no unexpected console errors", unexpected.length === 0, unexpected.slice(0, 3).join(" | "));
} catch (error) {
  check("the check ran to the end", false, String(error?.stack ?? error));
} finally {
  await browser.close();
  app.close();
  exchange.close();
}

const failed = results.filter((r) => !r.ok);
console.log(`${results.length - failed.length} of ${results.length} checks passed`);
if (failed.length === 0) {
  console.log("FIDES-UI-BROWSER-OK");
  process.exit(0);
}
console.log(`FIDES-UI-BROWSER-FAILED: ${failed.map((r) => r.name).join("; ")}`);
process.exit(1);
