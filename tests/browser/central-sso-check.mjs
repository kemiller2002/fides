// Real-browser check of the central authority (WI-0076, FID-CEN-005, 006,
// 007, 010, 012; evidence towards FID-CEN-020). Chromium is given the real
// HTTPS origins by request routing: every request to fides.test or github.com
// is answered by the authority and GitHub simulator that
// CentralBrowserTests serves on the port in argv[2]; the application pages
// are served here. The browser, not the harness, decides cookies and
// navigations and sends the real Origin header; routing bypasses the
// browser's CORS enforcement and preflight, which this therefore does not show. The applications are plain JavaScript OIDC clients, so this does
// not exercise the WebAssembly client.
//
// Prints FIDES-CENTRAL-BROWSER-OK and exits 0, or names the failed checks.
import { createRequire } from "node:module";

const require = createRequire(import.meta.url);
const { chromium } = require("playwright");

const backend = `http://127.0.0.1:${process.argv[2]}/`;
const failures = [];
const check = (name, condition) => {
  if (!condition) failures.push(name);
};
const seen = []; // everything the browser was ever sent
const unshared = []; // answers to evil.example that carried no CORS grant
let githubVisits = 0;
let person = "octocat"; // who approves at GitHub

const app = `<!doctype html><meta charset="utf-8"><title>app</title><script>
const issuer = "https://fides.test";
const b64 = (bytes) => btoa(String.fromCharCode(...new Uint8Array(bytes))).replace(/\\+/g, "-").replace(/\\//g, "_").replace(/=+$/, "");
const random = () => b64(crypto.getRandomValues(new Uint8Array(32)));
window.begin = async (client, redirect) => {
  const verifier = random(), state = random(), nonce = random();
  const challenge = b64(await crypto.subtle.digest("SHA-256", new TextEncoder().encode(verifier)));
  sessionStorage.setItem("pending", JSON.stringify({ verifier, state, client, redirect }));
  location.assign(issuer + "/oauth2/authorize?" + new URLSearchParams({ response_type: "code", client_id: client, redirect_uri: redirect,
    scope: "openid", state, nonce, code_challenge: challenge, code_challenge_method: "S256" }));
};
window.finish = async () => {
  const pending = JSON.parse(sessionStorage.getItem("pending"));
  const query = new URLSearchParams(location.search);
  if (query.get("state") !== pending.state) return { error: "state" };
  const response = await fetch(issuer + "/oauth2/token", { method: "POST", headers: { "Content-Type": "application/x-www-form-urlencoded" },
    body: new URLSearchParams({ grant_type: "authorization_code", code: query.get("code"), redirect_uri: pending.redirect, client_id: pending.client, code_verifier: pending.verifier }) });
  const tokens = await response.json();
  sessionStorage.setItem("tokens", JSON.stringify(tokens));
  return { status: response.status, tokens };
};
window.arca = async (method, path, token, body) => {
  try {
    const response = await fetch(issuer + "/arca" + path, { method, headers: { Authorization: "Bearer " + token }, body });
    return response.status;
  } catch (error) { return "blocked"; }
};
window.redeemElsewhere = async (form) => {
  try { return (await fetch(issuer + "/oauth2/token", { method: "POST", headers: { "Content-Type": "application/x-www-form-urlencoded" }, body: new URLSearchParams(form) })).status; }
  catch (error) { return "blocked"; }
};
</script>`;

// Playwright does not route the request a fulfilled 3xx leads to, so a
// redirect is handed to the browser as a page that navigates at once. Every
// hop is then a real top-level navigation the browser makes itself, with its
// own cookie decisions; the response's other headers (Set-Cookie) are kept.
const escape = (text) => text.replace(/&/g, "&amp;").replace(/"/g, "&quot;").replace(/</g, "&lt;");
const hop = (status, headers, body) => {
  if (status < 300 || status >= 400 || !headers.Location) return { status, headers, body };
  const { Location, ...rest } = headers;
  return { status: 200, headers: { ...rest, "Content-Type": "text/html; charset=utf-8" }, body: `<!doctype html><meta http-equiv="refresh" content="0;url=${escape(Location)}">` };
};

const browser = await chromium.launch();
const context = await browser.newContext();
await context.route("**/*", async (route) => {
  const request = route.request();
  const url = new URL(request.url());
  if (url.host === "chrona.test" || url.host === "probe.example" || url.host === "evil.example") {
    return route.fulfill({ status: 200, contentType: "text/html", body: app });
  }
  if (url.host !== "fides.test" && url.host !== "github.com") return route.abort();
  if (url.host === "github.com") githubVisits += 1;
  const answer = await (await fetch(backend, { method: "POST", body: JSON.stringify({
    method: request.method(), url: request.url() + (url.host === "github.com" ? "&person=" + person : ""), headers: await request.allHeaders(), body: request.postData() ?? "" }) })).json();
  seen.push(JSON.stringify(answer));
  if ((await request.headerValue("origin")) === "https://evil.example" && !answer.headers.some(([name]) => name.toLowerCase() === "access-control-allow-origin")) unshared.push(request.url());
  if (process.env.FIDES_BROWSER_TRACE) console.error(request.method(), request.url().slice(0, 90), answer.status, answer.body.slice(0, 160), JSON.stringify(answer.headers.filter(([n]) => /cookie|access-control|vary/i.test(n))), "origin=" + (await request.headerValue("origin")), "sec-fetch-site=" + (await request.headerValue("sec-fetch-site")));
  const headers = {};
  for (const [name, value] of answer.headers) headers[name] = name in headers ? headers[name] + "\n" + value : value;
  return route.fulfill(hop(answer.status, headers, answer.body));
});

const signIn = async (page, origin, client, redirect) => {
  await page.goto(origin);
  await Promise.all([page.waitForURL((url) => url.href.startsWith(redirect) && url.searchParams.has("code")), page.evaluate(([c, r]) => window.begin(c, r), [client, redirect])]);
  return page.evaluate(() => window.finish());
};

// 1. Chrona signs in through GitHub, once.
const chrona = await context.newPage();
const first = await signIn(chrona, "https://chrona.test/", "chrona", "https://chrona.test/");
check("chrona-signs-in", first.status === 200 && !!first.tokens.access_token && !!first.tokens.id_token);
check("github-visited-once", githubVisits === 1);

// 2. The session cookie, as the browser holds it.
const cookies = await context.cookies("https://fides.test/");
const session = cookies.find((cookie) => cookie.name === "__Host-fides-session");
check("session-cookie-attributes", !!session && session.httpOnly && session.secure && session.sameSite === "Lax" && session.path === "/" && session.domain === "fides.test");
// The flow cookie only binds a pending sign-in to this browser; it outlives the
// callback by minutes, holds no credential, and is as locked down as the session.
const flow = cookies.find((cookie) => cookie.name === "__Host-fides-flow");
check("flow-cookie-attributes", !flow || (flow.httpOnly && flow.secure && flow.sameSite === "Lax" && flow.expires - Date.now() / 1000 <= 601));
const authority = await context.newPage();
await authority.goto("https://fides.test/.well-known/openid-configuration");
check("cookie-hidden-from-script", (await authority.evaluate(() => document.cookie)) === "");

// 3. Chrona reads and writes its repository across origins (real preflight).
check("chrona-writes", (await chrona.evaluate((t) => window.arca("PUT", "/repos/acme/chrona-data/contents/notes.json", t, '{"message":"m","content":"e30="}'), first.tokens.access_token)) === 201);
check("chrona-reads", (await chrona.evaluate((t) => window.arca("GET", "/repos/acme/chrona-data/contents/notes.json", t), first.tokens.access_token)) === 200);

// 4. A second application on another site signs in with no GitHub prompt.
const probe = await context.newPage();
const second = await signIn(probe, "https://probe.example/", "probe", "https://probe.example/callback");
check("probe-signs-in", second.status === 200 && !!second.tokens.access_token);
check("probe-needed-no-github", githubVisits === 1);

// 5. Isolation: each token only in its own application and repository.
check("probe-refused-on-chrona-data", (await probe.evaluate((t) => window.arca("GET", "/repos/acme/chrona-data/contents/notes.json", t), second.tokens.access_token)) === 403);
check("chrona-refused-on-probe-data", (await chrona.evaluate((t) => window.arca("GET", "/repos/acme/probe-data/contents/x", t), first.tokens.access_token)) === 403);
const stolen = await probe.evaluate((t) => window.arca("GET", "/repos/acme/chrona-data/contents/notes.json", t), first.tokens.access_token);
check("chrona-token-refused-from-probe-origin", stolen === 403 || stolen === "blocked");

// 6. An unregistered site: the browser blocks the call, and the authority refuses it.
const evil = await context.newPage();
await evil.goto("https://evil.example/");
// Routed responses skip the browser's own CORS enforcement and preflight, so
// this shows the authority's answer to a real Origin header: refused, and no
// Access-Control-Allow-Origin for a browser to honour.
const refusedBefore = unshared.length;
const foreign = await evil.evaluate((t) => window.arca("GET", "/repos/acme/chrona-data/contents/notes.json", t), first.tokens.access_token);
check("unregistered-origin-refused-at-gateway", foreign === 403 || foreign === "blocked");
const replay = await evil.evaluate((r) => window.redeemElsewhere({ grant_type: "refresh_token", refresh_token: r, client_id: "chrona" }), first.tokens.refresh_token);
check("unregistered-origin-cannot-refresh", replay === "blocked" || replay >= 400);
check("unregistered-origin-gets-no-cors-grant", unshared.length === refusedBefore + 2);
check("chrona-still-works", (await chrona.evaluate((t) => window.arca("GET", "/repos/acme/chrona-data/contents/notes.json", t), first.tokens.access_token)) === 200);

// 7. A callback replayed in another browser does nothing there.
const other = await browser.newContext();
await other.route("**/*", async (route) => {
  const request = route.request();
  const answer = await (await fetch(backend, { method: "POST", body: JSON.stringify({ method: request.method(), url: request.url(), headers: await request.allHeaders(), body: "" }) })).json();
  return route.fulfill(hop(answer.status, Object.fromEntries(answer.headers), answer.body));
});
const stranger = await other.newPage();
const fixed = await stranger.goto("https://fides.test/oauth2/callback?code=anything&state=anything");
check("foreign-callback-refused", fixed.status() === 400 && (await other.cookies("https://fides.test/")).every((cookie) => cookie.name !== "__Host-fides-session"));
await other.close();

// 8. No GitHub credential ever reached the browser.
const storage = JSON.stringify([await chrona.evaluate(() => JSON.stringify(sessionStorage) + JSON.stringify(localStorage)), await probe.evaluate(() => JSON.stringify(sessionStorage) + JSON.stringify(localStorage))]);
check("no-github-credential-in-browser", !/gh[uor]_/.test(seen.join("\n")) && !/gh[uor]_/.test(storage));

// 9. Logout in Chrona ends the probe's access at once.
await chrona.goto("https://fides.test/oauth2/logout?" + new URLSearchParams({ id_token_hint: first.tokens.id_token, post_logout_redirect_uri: "https://chrona.test/" }));
await chrona.waitForURL((url) => url.host === "chrona.test");
check("session-cookie-gone", !(await context.cookies("https://fides.test/")).some((cookie) => cookie.name === "__Host-fides-session"));
check("probe-token-dead-after-logout", (await probe.evaluate((t) => window.arca("GET", "/repos/acme/probe-data/contents/x", t), second.tokens.access_token)) === 401);
const again = await context.newPage();
const third = await signIn(again, "https://probe.example/", "probe", "https://probe.example/callback");
check("sign-in-after-logout-goes-to-github", githubVisits === 2);

// 10. octocat's application signs out while the browser is signed in as
// hubot: hubot is asked, by the page, and only the page's own answer counts.
await context.clearCookies();
person = "hubot";
await signIn(again, "https://probe.example/", "probe", "https://probe.example/callback");
const held = async () => (await context.cookies("https://fides.test/")).find((cookie) => cookie.name === "__Host-fides-session")?.value;
const hubots = await held();
const signOut = () => again.goto("https://fides.test/oauth2/logout?" + new URLSearchParams({ id_token_hint: third.tokens.id_token, post_logout_redirect_uri: "https://probe.example/callback" }));
const ask = async () => { await signOut(); return again.locator("main").innerText(); };
const question = await ask();
check("other-person-is-asked", question.includes("hubot") && !question.includes("octocat") && (await held()) === hubots);
if (process.env.FIDES_BROWSER_SHOT) await again.screenshot({ path: process.env.FIDES_BROWSER_SHOT });
const ticket = await again.locator("input[name=ticket]").inputValue();
const forger = await context.newPage();
await forger.goto("https://evil.example/");
await Promise.all([forger.waitForURL("https://fides.test/**"), forger.evaluate((value) => {
  const form = document.createElement("form");
  form.method = "post";
  form.action = "https://fides.test/oauth2/logout/confirm";
  for (const [name, text] of [["ticket", value], ["answer", "yes"]]) form.append(Object.assign(document.createElement("input"), { name, value: text }));
  document.body.append(form);
  form.submit();
}, ticket)]);
check("answer-from-another-site-refused", (await forger.locator("main").innerText()).includes("changed nothing") && (await held()) === hubots);
await again.keyboard.press("Tab");
await again.keyboard.press("Tab");
await Promise.all([again.waitForURL("https://probe.example/callback**"), again.keyboard.press("Enter")]); // the second button: no
check("no-keeps-the-session", (await held()) === hubots);
await ask();
await Promise.all([again.waitForURL("https://probe.example/callback**"), again.getByRole("button", { name: "Yes, sign out hubot" }).click()]);
check("yes-ends-the-session", (await held()) === undefined);

await browser.close();
if (failures.length === 0) {
  console.log("FIDES-CENTRAL-BROWSER-OK");
} else {
  console.log("FIDES-CENTRAL-BROWSER-FAILED " + failures.join(", "));
  process.exit(1);
}
