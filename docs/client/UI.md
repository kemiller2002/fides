---
id: FIDES-UI-GUIDE
title: Hosting the Fides sign-in screens
status: draft
version: 0.1.0
created: 2026-12-04
updated: 2026-12-04
owners:
  - fides
related_documents:
  - docs/client/README.md
  - docs/requirements/UI-REQUIREMENTS-AND-SCREENS.md
  - docs/requirements/FIDES-REQUIREMENTS.md
tags: [client, ui, limen, forma, csp, wasm]
provenance:
  contributions:
    EXE-20261204T202639913Z-49fbaf46:
      operations: [created]
      at: 2026-12-04T21:03:25.000Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Fides UI on Forma and Limen (WI-0031)"
    EXE-20261204T212322022Z-c0e0e67a:
      operations: [modified]
      at: 2026-12-04T21:36:43.751Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Review fixes on fides#48: callback query removal, Referrer-Policy (WI-0073)"
---

# Hosting the Fides sign-in screens

The sign-in screens (WI-0031, FID-UX-002..015) are a static site: a pure F#
Limen engine (`src/Fides.UI`) published to .NET WebAssembly
(`src/Fides.UI.Wasm`), Limen's `BrowserKernel`, Forma's CSS and the Fides
brand. `scripts/build-ui.sh` builds it into `dist/ui`;
`scripts/verify-ui-browser.sh` runs it in Chromium against the simulated
exchange and GitHub. The screens and their wording are specified in
[`UI-REQUIREMENTS-AND-SCREENS.md`](../requirements/UI-REQUIREMENTS-AND-SCREENS.md).

## 1. What the site needs from its host

- **The origin root.** Assets are addressed from `/` (`/app.js`,
  `/_framework/dotnet.js`, `/vendor/...`) because the callback is served at
  `/auth/callback` and the policy below forbids `<base>`. Serve the site at
  the root of its own origin; a sub-path is not supported yet.
- **A fallback to `index.html`** for every path without a file extension
  (`/`, `/sign-in`, `/auth/callback`, `/account`), so a deep link or the
  provider's redirect loads the same page. The engine decides the screen.
- **`/fides-ui.json`**, served by the deployment (it is not in the build):

  ```json
  {
    "application": "chrona",
    "applicationName": "Chrona",
    "clientId": "Iv1.0123456789abcdef",
    "redirectUri": "https://chrona.example/auth/callback",
    "exchange": "https://auth.chrona.example",
    "authorizeUrl": "https://github.com/login/oauth/authorize",
    "privacyUrl": "https://chrona.example/privacy",
    "supportUrl": "https://chrona.example/support",
    "timeoutSeconds": 15,
    "maxLifetimeSeconds": 28800,
    "warnBeforeSeconds": 300
  }
  ```

  Nothing in it is secret. Every address must be absolute `https` (plain
  `http` is accepted only on loopback, for local tests); a file that is missing
  or does not decode shows the "service unavailable" screen and sign-in does
  not begin. The last three fields
  are optional: the timeout defaults to 15 s, the warning to 5 minutes before
  the maximum lifetime, and without `maxLifetimeSeconds` no warning is shown.
- **The exchange must allow the site's origin** for `POST /v1/token` and
  `POST /v1/revoke` (CORS), and the site's `connect-src` must name the
  exchange.

## 2. The response policy (FID-UX-013, FID-UX-014)

Every HTML response, the callback above all, carries this policy. It is the
one `tests/browser/ui-check.mjs` serves, and the screens are verified to work
under it:

```text
Content-Security-Policy:
  default-src 'none';
  script-src 'self' 'wasm-unsafe-eval';
  style-src 'self';
  img-src 'self';
  connect-src 'self' https://auth.chrona.example;
  font-src 'self';
  object-src 'none';
  base-uri 'none';
  form-action 'self';
  frame-ancestors 'none';
  require-trusted-types-for 'script';
  trusted-types 'none'
X-Content-Type-Options: nosniff
Referrer-Policy: no-referrer
```

- `frame-ancestors 'none'`: the sign-in and callback screens cannot be framed
  (clickjacking, RFC 9700 section 4.15). Do not relax it for these routes,
  even when the rest of an application is embeddable.
- `script-src 'self' 'wasm-unsafe-eval'`: no inline or third-party script;
  WebAssembly compilation is the only extra permission the runtime needs. Do
  not add `'unsafe-inline'` or `'unsafe-eval'`. The pages contain no inline
  script or style, so no hashes or nonces are needed.
- `object-src 'none'` and `base-uri 'none'`, as FID-UX-014 requires.
- Trusted Types are enforced with no policy at all (`trusted-types 'none'`):
  neither the Limen kernel nor the screens write HTML from strings.
- `connect-src` names the exchange's origin and nothing else.
- `Referrer-Policy: no-referrer`: the callback's address carries `code` and
  `state` until the engine replaces it, so no request the page makes in the
  meantime (the runtime, the configuration file) may send it as `Referer`.

`frame-ancestors` only works as a response header, never in a `<meta>` tag.
The policy is the main control against script in the origin reading
whatever the client retains (DF-FIDES-2026-0015), so check it on each
consuming deployment before production: fetch the callback URL and compare
its headers with the block above.

## 3. Top-level navigation to the provider

Sign-in is an ordinary link to the provider's authorization address, opened
in the same tab: no iframe, pop-up or embedded web view. The sign-in screen
and the slow-redirect note show the provider's host (`github.com`), so the
person can check the address bar before entering a password (FID-UX-013,
SEC-THR-121).

On the callback, `code` and `state` are replaced out of the address bar and
the history entry in the engine's first response, before the configuration
loads and before any engine-drawn screen: only the static start-up indicator
in `index.html` can be on screen while they are still in the address, during
the time the WebAssembly runtime takes to load. If the runtime fails to load
or is refused, `app.js` drops the query itself (FID-UX-005). The query never
leaves the browser as a `Referer`, because of the `Referrer-Policy` below.

## 4. Brand

The site carries the Fides brand manifest (`ui/fides.brand.json`), compiled
and contrast-checked by Forma's own brand compiler at build time. An
application that hosts the screens under its own brand supplies its own
manifest and sets `data-forma-brand` on `<html>`; Forma itself stays
brand-neutral (FID-UX-003).

## 5. What the browser keeps

Between the page that sends the person to GitHub and the callback page, the
pending sign-in (state, PKCE verifier) and the route to return to are held
in the tab's `sessionStorage` under `fides.ui.tab`, as an opaque record the
engine writes and reads. It holds no identity and no token: re-authenticating
as somebody else returns only to the route (FID-UX-015). The callback
consumes the pending sign-in, so a replayed callback is refused.
