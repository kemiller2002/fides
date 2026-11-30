// Real-browser check of the sealed refresh cookie's attributes (WI-0064,
// FID-SES-008, protocol 7.8 "browser-wasm"). It serves the exact `Set-Cookie`
// value Fides produced (written by CookieBrowserFixtureTests) from a stand-in
// exchange on one site and drives Chromium from pages on the same site and on
// another, to show what the browser, not Fides, does with those attributes:
//
//  1. HttpOnly: the cookie is absent from document.cookie.
//  2. Same-site credentialed fetch to /v2: the cookie is sent.
//  3. Cross-site credentialed fetch to /v2: the cookie is not sent (SameSite=Strict).
//  4. Path=/v2: the cookie is not sent to /v1.
//  5. A deleting Set-Cookie (Max-Age=0): the cookie is no longer sent.
//
// Needs Playwright with Chromium (PLAYWRIGHT_BROWSERS_PATH, NODE_PATH). It
// prints one verdict line, FIDES-COOKIE-BROWSER-OK, and exits 0, or names the
// failed check and exits 1.
import http from "node:http";
import fs from "node:fs";
import { createRequire } from "node:module";

const require = createRequire(import.meta.url);
const { chromium } = require("playwright");

const fixture = JSON.parse(fs.readFileSync(process.argv[2], "utf8"));
const cookieName = fixture.name;
const failures = [];
const check = (name, condition) => {
  if (!condition) failures.push(name);
};

const seen = []; // what the exchange saw: { path, cookie, site }

function listen(handler) {
  return new Promise((resolve) => {
    const server = http.createServer(handler);
    server.listen(0, "127.0.0.1", () => resolve(server));
  });
}

// The exchange: answers on the host name the page asks for, so "localhost" and
// "127.0.0.1" are two sites. CORS is the exchange's own exact-origin answer.
const exchange = await listen((request, response) => {
  const origin = request.headers.origin;
  const cors = origin ? { "Access-Control-Allow-Origin": origin, "Access-Control-Allow-Credentials": "true", Vary: "Origin" } : {};

  if (request.method === "OPTIONS") {
    response.writeHead(204, { ...cors, "Access-Control-Allow-Methods": "POST, OPTIONS", "Access-Control-Allow-Headers": "content-type" });
    return response.end();
  }

  seen.push({ path: request.url, cookie: request.headers.cookie ?? null, site: request.headers["sec-fetch-site"] ?? null });
  const headers = { ...cors, "Content-Type": "application/json", "Cache-Control": "no-store" };
  if (request.url === "/v2/token") headers["Set-Cookie"] = fixture.setCookie;
  if (request.url === "/v2/revoke") headers["Set-Cookie"] = fixture.deleteCookie;
  response.writeHead(200, headers);
  response.end("{}");
});
const exchangePort = exchange.address().port;

const page = (body) => `<!doctype html><meta charset="utf-8"><body>${body}</body>`;
const app = await listen((request, response) => {
  response.writeHead(200, { "Content-Type": "text/html" });
  response.end(page("app"));
});
const appPort = app.address().port;

const browser = await chromium.launch();
try {
  const context = await browser.newContext();
  const sameSite = await context.newPage();
  // The page lives under /v2 on the cookie's host, so that Path=/v2 hides nothing
  // from it: only HttpOnly keeps the cookie out of document.cookie.
  await sameSite.goto(`http://localhost:${appPort}/v2/app`);

  const call = (path, host = "localhost", credentials = "include") =>
    sameSite.evaluate(
      async ([url, credentials]) => {
        const r = await fetch(url, { method: "POST", credentials, headers: { "Content-Type": "application/json" }, body: "{}" });
        return r.status;
      },
      [`http://${host}:${exchangePort}${path}`, credentials],
    );

  // 1. Sign in: the exchange sets the cookie.
  check("sign-in answered", (await call("/v2/token")) === 200);
  const visible = await sameSite.evaluate(() => document.cookie);
  check("HttpOnly: the cookie is not in document.cookie", !visible.includes(cookieName) && visible === "");
  const stored = await context.cookies();
  const held = stored.find((c) => c.name === cookieName);
  check("the browser stored the cookie", held !== undefined);
  check("stored as HttpOnly", held?.httpOnly === true);
  check("stored as Secure", held?.secure === true);
  check("stored as SameSite=Strict", held?.sameSite === "Strict");
  check("stored with Path=/v2", held?.path === "/v2");

  // 2. Same-site credentialed fetch: sent.
  seen.length = 0;
  await call("/v2/refresh");
  const sameSiteSeen = seen.find((s) => s.path === "/v2/refresh");
  check("same-site fetch sends the cookie", sameSiteSeen?.cookie?.startsWith(`${cookieName}=`) === true);
  check("same-site fetch is Sec-Fetch-Site same-site or same-origin", ["same-site", "same-origin"].includes(sameSiteSeen?.site ?? ""));

  // 2b. Without credentials the browser sends nothing.
  seen.length = 0;
  await call("/v2/refresh", "localhost", "omit");
  check("a fetch without credentials sends no cookie", seen.find((s) => s.path === "/v2/refresh")?.cookie === null);

  // 3. Cross-site: the app on 127.0.0.1 is another site than the exchange's localhost.
  const crossSite = await context.newPage();
  await crossSite.goto(`http://127.0.0.1:${appPort}/`);
  seen.length = 0;
  await crossSite.evaluate(
    async (url) => {
      await fetch(url, { method: "POST", credentials: "include", headers: { "Content-Type": "application/json" }, body: "{}" });
    },
    `http://localhost:${exchangePort}/v2/refresh`,
  );
  const crossSeen = seen.find((s) => s.path === "/v2/refresh");
  check("cross-site fetch reaches the exchange", crossSeen !== undefined);
  check("cross-site fetch carries Sec-Fetch-Site: cross-site", crossSeen?.site === "cross-site");
  check("cross-site fetch does not send the cookie (SameSite=Strict)", crossSeen?.cookie === null);

  // 4. Path=/v2: not sent to /v1.
  seen.length = 0;
  await call("/v1/refresh");
  check("the cookie is not sent to /v1", seen.find((s) => s.path === "/v1/refresh")?.cookie === null);

  // 5. Deletion.
  await call("/v2/revoke");
  check("the deleting Set-Cookie removes it from the jar", !(await context.cookies()).some((c) => c.name === cookieName));
  seen.length = 0;
  await call("/v2/refresh");
  check("after deletion no cookie is sent", seen.find((s) => s.path === "/v2/refresh")?.cookie === null);
} finally {
  await browser.close();
  exchange.close();
  app.close();
}

if (failures.length > 0) {
  console.log(`FIDES-COOKIE-BROWSER-FAILED ${failures.join("; ")}`);
  process.exit(1);
}
console.log(`FIDES-COOKIE-BROWSER-OK ${fixture.browser ?? ""}`);
