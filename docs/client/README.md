---
id: FIDES-CLIENT-GUIDE
title: Using the Fides client in an F# WebAssembly application
status: accepted
version: 1.5.0
created: 2026-10-08
updated: 2026-11-30
owners:
  - fides
related_documents:
  - docs/architecture/EXCHANGE-PROTOCOL.md
  - docs/architecture/TRUST-BOUNDARIES.md
  - research/decisions/DF-FIDES-2026-0008--client-mirrors-arca-token-provider-port.md
tags: [client, wasm, arca, limen]
provenance:
  contributions:
    EXE-20261008T093828040Z-3faec4b1:
      operations: [created]
      at: 2026-10-08T09:48:36.832Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Client guide and Arca bridge (WI-0009)"
    EXE-20261008T100753159Z-f178e0ab:
      operations: [modified]
      at: 2026-10-08T10:13:34.923Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Released assets: download, verify and install (WI-0012)"
    EXE-20261008T102052994Z-ff16f8b9:
      operations: [modified]
      at: 2026-10-08T10:23:41.930Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Install Fides through Conditor from echelon-current 1.5.0 (WI-0018)"
    EXE-20261008T103225377Z-c76772c6:
      operations: [modified]
      at: 2026-10-08T10:34:37.041Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Packaged Arca bridge through Conditor's feed (WI-0016)"
    EXE-20261008T103619300Z-cbdf68f0:
      operations: [modified]
      at: 2026-10-08T10:36:30.569Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Point consumers at 0.2.0 (WI-0020)"
    EXE-20261008T105407425Z-ca83ad2d:
      operations: [modified]
      at: 2026-10-08T10:54:07.729Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Point consumers at 0.2.0 (WI-0020)"
    EXE-20261008T110034478Z-24540bc2:
      operations: [modified]
      at: 2026-10-08T11:02:28.438Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "fides 0.2.0 resolves from echelon-current 1.7.0 (WI-0021)"
    EXE-20261130T200606576Z-3717a985:
      operations: [modified]
      at: 2026-11-30T20:10:11.695Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Retention guidance and sealed refresh cookie design (WI-0040)"
    EXE-20261130T205910610Z-dbdf814c:
      operations: [modified]
      at: 2026-11-30T21:21:10Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Sealed HttpOnly refresh cookie, wire /v2 (WI-0064)"
---

# Using the Fides client

`EchelonFoundry.Fides.Client` runs inside a Limen/Forma F# WebAssembly
application. It touches no browser API itself: the host supplies
`ClientPorts` (a `fetch` to the exchange, session and local storage,
navigation, address replacement, a `BroadcastChannel`, the clock and
`crypto.getRandomValues`). The same code runs in tests and in browser-wasm;
CI runs the full flow inside the trimmed WebAssembly runtime
(`scripts/verify-wasm.sh`).

## Installing

Until the packages are on nuget.org, each release ships them as
Sigstore-attested GitHub release assets (DF-FIDES-2026-0006), and
echelon-registry records them: `fides` is an optional project binding in
`echelon-current` 1.5.0 and later (0.2.0 from 1.7.0). Declare it in the application's
`conditor.json`:

```json
{ "id": "fides", "version": "0.2.0", "required": true }
```

and run `conditor upgrade --current` (or `conditor init`). Conditor proves
each package against the registry's sha256 before writing anything, places
it in `vendor/nuget` with a lock, and maps `EchelonFoundry.Fides`,
`EchelonFoundry.Fides.Client` and `EchelonFoundry.Fides.Hosting` to that feed
only. Then reference the packages by exact version:

```xml
<PackageReference Include="EchelonFoundry.Fides.Client" Version="0.2.0" />
```

Anyone can check provenance with
`gh attestation verify <file> --repo kemiller2002/fides`.

## Setting up

```fsharp
open Fides
open Fides.Client

let configuration =
    { Application = "chrona-production"            // as registered with the exchange
      Provider = ProviderId "github"               // configuration only (FID-PRV-004)
      ClientId = "Iv23li..."                       // the GitHub App's public client ID
      RedirectUri = "https://chrona.example/auth/callback" }

let catalog = ProviderCatalog.ofList [ GitHub.provider GitHub.githubDotCom ]
let fides = FidesClient.create configuration catalog ports
```

`ports.PostToExchange path body` must POST `body` to
`https://<exchange domain><path>` with `Content-Type: application/json`, and
return `Failed` rather than throw on a network error.

## Signing in

```fsharp
// On "Sign in with GitHub":
do! fides.SignIn MemoryOnly |> Async.Ignore

// On the callback page (the registered redirect URI):
match! fides.CompleteCallback query with
| CompletedSignIn identity -> // Identity.principal identity (the key), identity.Login (display only)
| outcome -> // CallbackOutcome.code outcome: state_invalid, state_expired, provider_denied, or an exchange refusal
```

`CompleteCallback` consumes the pending sign-in and removes `code` and
`state` from the address bar whatever the outcome.

## Identity: principal, authentication time, recovery (FID-IDN-003, FID-IDN-010, FID-IDN-008)

**Key people by the principal.** `Identity.principal identity` is
`Some principal`, and `Principal.value` is the text `github:<subject>`
(`<subject>` is GitHub's numeric account id). It is the only key an
application uses for users, memberships and audit; never key data by `Login`
or `Name`, which change. A login rename keeps the principal, a reused login
with a new subject is a new principal, and another provider's equal subject
is a different principal. Fides never links principals of different
providers, and never by e-mail (FID-IDN-006, deferred until a second provider
exists); the identity carries no e-mail at all.

**Require recent authentication for sensitive actions.**
`identity.AuthenticatedAt` is the instant of the person's last interactive
sign-in, on the browser's clock (the instant the client sent the
`/v1/token` request, as for token deadlines, FID-REL-006). A refresh keeps
it: a session refreshed for months is not recent. Ask
`Identity.authenticatedWithin maxAge now identity`, which fails closed: an
unknown time (a session stored before this field existed) and a time in the
future are not recent. When it is false, start a fresh `SignIn` before the
action and do not proceed on the old session.

**Account recovery is GitHub's.** Recovering a GitHub account restores
access to every Fides application that person had authorized, and Fides
cannot detect a recovered or taken-over GitHub account: the sign-in proves
only that someone controlled the GitHub account at that time. An application
that needs more assurance than that (for example before deleting data or
changing membership) must require recent authentication as above. Fides
implements no password, passkey or second factor of its own while GitHub is
the only provider; GitHub's own two-factor authentication and passkeys apply
at its sign-in. Error screens say the same: "If you cannot sign in to
GitHub, recover your GitHub account with GitHub; Fides cannot do that for
you" (UI requirements, S5 and S10).

## Retention (FID-CLI-002)

| Mode | Where tokens live | How to choose it |
|---|---|---|
| `MemoryOnly` (default) | Memory; gone on reload | `SignIn MemoryOnly` |
| `SessionScoped` | This tab's session storage | `SignIn SessionScoped` |
| `Persistent consent` | Local storage, across restarts | Only after showing the person what it means: `PersistenceConsent.givenAfter disclosureText` |

`SignOut` is the clear-token action: it clears every store first, tells the
other tabs, then revokes the token at GitHub through the exchange.

### Risk statement for persistent retention (FID-SES-008, DF-FIDES-2026-0015)

**`Persistent` keeps a six-month refresh token in local storage, where any
script running in your application's origin can read it.** One injected script
(a cross-site-scripting flaw, a malicious dependency) is then enough to copy it
and keep reading and writing the person's repositories for up to six months,
long after the page is closed and whatever the eight-hour access token does.
No browser storage mode protects a token from script in the same origin;
`MemoryOnly` and `SessionScoped` only shorten how long a copied token lives.

- **No persistence by default.** The client never chooses `Persistent` for you:
  there is no default argument, `Persistent` cannot be constructed without a
  `PersistenceConsent`, and the examples here sign in with `MemoryOnly`. Do not turn persistence on by default, do not
  offer it on shared or unmanaged devices, and prefer `SessionScoped` or
  `MemoryOnly` unless people sign in often enough to make that costly.
- **Ship a strict Content Security Policy** (FID-UX-014): `script-src 'self'`
  with hashes or nonces only (no inline or third-party script),
  `object-src 'none'`, `base-uri 'none'`, and Trusted Types where the browser
  supports them. This is a condition of using Fides, not an option; it is the
  main defence for every retention mode.
- **Say what persistence means** in the disclosure text you pass to
  `PersistenceConsent.givenAfter`, including that sign-out ends it.
- **What shipped for this: the sealed refresh cookie (`/v2`).** See the next
  section. It is opt-in per application, needs an exchange on your own site, and
  does not change `FidesClient.create` or `createWith`.

## The sealed refresh cookie, wire `/v2` (FID-SES-008, protocol 3.0.0)

`FidesClient.createCookieSession policy configuration catalog ports` is the same
client speaking `/v2`. The exchange puts the refresh token in an `HttpOnly`,
`Secure`, `SameSite=Strict` cookie that page script cannot read, so an injected
script can no longer copy a six-month refresh token and use it elsewhere. It can
still call the exchange from the open page and still reads the eight-hour access
token (SEC-THR-106 is reduced, not closed); a strict CSP stays a condition of use.

| Mode | Access token | Refresh token | Survives a reload |
|---|---|---|---|
| `MemoryOnly` | memory | memory (as under `/v1`; **no cookie**) | no |
| `SessionScoped` | tab session storage | the cookie (a session cookie) | yes, in that tab |
| `Persistent consent` | local storage | the cookie (lives as long as the refresh token) | yes |

- **`MemoryOnly` stays strictly in memory** (the owner's decision, DF-FIDES-2026-0019):
  nothing resumes it after a reload, so it needs no cookie, and its refresh token is
  script-readable for the life of the page. If you want the refresh token out of
  script's reach in every mode, use `SessionScoped`.
- **`PostToExchange` must send credentials on `/v2` paths**: in the browser,
  `fetch(url, { method: "POST", credentials: "include", headers: { "Content-Type": "application/json" }, body })`.
  Without it the browser neither stores nor sends the cookie. Cookies and the
  exchange's CORS answers only work when the exchange is **same-site** with your
  application (for example `auth.<your domain>` for `app.<your domain>`); an
  application on another site stays on `/v1` and gets `not_found` from `/v2`.
- **No migration.** A stored `/v1` session (a real refresh token in tab or device
  storage) is discarded on first run of a `/v2` client and the person signs in
  again. The stored `/v2` session holds the access token and a non-secret marker,
  never a refresh token.
- **A lost or unreadable cookie is `expired`**, not `revoked`: the exchange answers
  `cookie_missing` or `cookie_invalid` and the person signs in again. Sign-out
  deletes the cookie through `/v2/revoke`; if the exchange cannot be reached the
  cookie cannot be deleted from script (it is `HttpOnly`) and lapses on its own.
- **`/v1` stays** until every Echelon client is on `/v2`, with at least 90 days'
  notice, so nothing here forces a move.

## Session limits and tabs (FID-SES-001, FID-SES-002, FID-SES-003)

A GitHub refresh token lasts about six months. An application that wants a
shorter session builds its client with a policy:

```fsharp
let policy =
    SessionPolicy.create (Some(TimeSpan.FromHours 12.)) (Some(TimeSpan.FromMinutes 30.))
    |> Result.defaultWith failwith

let fides = FidesClient.createWith policy configuration catalog ports
```

`FidesClient.create` is `createWith SessionPolicy.unlimited`. Limits must be
positive, and the idle timeout cannot exceed the maximum lifetime.

- **Maximum lifetime** runs from `Identity.AuthenticatedAt` (the person's
  sign-in, on the browser's clock). A refresh never extends it. At the
  instant it elapses the token provider answers `expired`, the stores are
  cleared and no refresh is attempted; a `401` reported then does not refresh
  either. The refresh token's own expiry still applies, so the effective limit
  is the shorter of the two.
- **Idle timeout** runs from the later of the last token request (not a page
  load, not a reported `401`) and the sign-in. For `Persistent` sessions the
  instant is kept in local storage, so activity in any tab of the application
  counts for all of them; `SessionScoped` and `MemoryOnly` sessions are
  per tab. Nothing extra is stored when no idle timeout is set.
- **Fail closed.** A session stored without an authentication time (before
  protocol 2.1.0) cannot satisfy a maximum lifetime and expires; so does a
  sign-in or activity time later than the clock reads (the clock moved back).
  The person signs in again.

**Refresh across tabs.** Before calling the exchange a tab takes a lease on
the key `fides.<application>.refresh-lock` in local storage, whatever the
retention mode (it holds only an owner and an end time, never a token, and is
removed afterwards). With the lock held it re-reads the stored session and, if
a sibling already rotated the grant, uses that instead of calling the exchange,
so two tabs needing a refresh at once make one call. A tab that cannot get the
lock within about 25 seconds does not refresh: the token provider answers
`provider_unavailable` (`refresh_lock_unavailable`) and keeps the session.

**What the lock cannot promise.** Browser storage has no compare-and-swap, so
the lease is write, wait, read back (`RefreshLockTiming.Settle`, 50 ms by
default): it excludes siblings only while that wait exceeds a sibling's gap
between reading the lock free and writing its own claim. A tab that dies
holding it blocks siblings for at most the 20-second lease, and a lease that
runs out during a very slow refresh can overlap a sibling's. The lock narrows
the race; it does not remove it. The backstops are unchanged: a refresh token
already seen rotated is never presented again, and a refused refresh first
adopts a newer session a sibling stored (FID-SES-006). `MemoryOnly` and
`SessionScoped` tabs hold separate grants, so the lock only orders their
refreshes. A Web Locks port through Limen would replace the lease, and a
real-browser run of two tabs is open work (WI-0054).

**Sign out everywhere (FID-SES-010, protocol 2.3).** `SignOut` ends the
session in every tab of this application and revokes its one token.
`SignOutEverywhere()` instead asks the exchange (`POST /v1/revoke-grant`) to
revoke the person's whole grant for the GitHub App at GitHub, so every token
they hold for it stops working, **in every application that shares the App**
(today all of Echelon). Show that before offering it, for example: "This signs
you out of every Echelon application on every device."

It first obtains a live access token (refreshing if needed), clears the session
from every store and tells the other tabs (`signed_out`) exactly as `SignOut`
does, then calls the exchange. The result is `RevokedAtProvider` when GitHub
confirmed. `RevocationFailed code` means the revocation was **not confirmed**
(an outage, a refusal, no usable token): this device is signed out, but the
grant may still be live elsewhere, so tell the person and offer to retry from a
fresh sign-in. `NothingToRevoke` means there was no session. Other applications
learn at their next refresh or API call; there is no push. It needs the
deployed exchange to be 2.3.0 (an older one answers `not_found`, reported as
`RevocationFailed "not_found"`).

**A refresh that answers after sign-out.** If the session ends, here or in
another tab, or the person signs in again while a refresh is on its way, the
answer is discarded: it never restores the ended session or replaces the newer
one, and the client revokes the tokens it brought. The one exception is a `/v2`
session kept in the cookie when there is already a newer sign-in: revoking would
delete the cookie the newer session needs, so the discarded access token, which
nothing holds any more, runs out by itself.

Two rare cases with two tabs are not covered, and cost one new sign-in. A tab
whose refresh is on its way does not notice that another tab signed in again
without signing out first, so its answer can replace that newer session in
device storage. And under `/v2`, a tab that discards a late answer does not know
of a newer sign-in made in another tab, so its revocation also deletes the
cookie they share.

## Organizations and switching (FID-ORG-001..003, FID-ORG-007, FID-DATA-003)

An application that serves several organizations lists them as `tenants` in its
exchange configuration (an organization's numeric id and its repositories as
`owner/name`; never a name, never a folder). Fides derives who belongs to which
from GitHub with the person's own token at every sign-in, refresh and switch;
it stores nothing, and nothing the browser sends can add a membership.

```fsharp
client.Tenancy ()                       // Some { Memberships = ...; Active = ... } or None
client.OnOrganizationChanged (fun key -> dropCachesAndViews key)
let! result = client.SwitchOrganization organizationKey
```

- `Tenancy` is a view, not an authority. `Active` holds the tenant the exchange
  issued, with the operator's repositories for it. Use `Tenancy.permits view
  repository` before reaching a repository; with no active tenant nothing is
  permitted. The application hands Arca only those repositories.
- With one eligible organization it is active after sign-in; with several none
  is, until the person chooses.
- A URL segment, query value or form field naming an organization is a request:
  `Tenancy.requested view text` accepts it as a candidate only if it names one
  of the person's memberships, and `SwitchOrganization` still asks the exchange.
  `NotPermitted` means no request was made at all.
- `SwitchOrganization` clears the active organization first, whatever the
  answer, and calls `OnOrganizationChanged` with `None`, so a refused switch
  leaves no data of the previous organization. Drop organization-scoped data,
  caches and views in that handler. It is also called after a successful switch,
  when a refresh ended the active membership, when a sibling tab switched (for
  sessions kept in a store), and at sign-out.
- A refresh that finds the person in no organization the application serves
  ends the session as `revoked`; one that finds only the active organization
  gone keeps the session with no active organization.
- Memory-only tabs hold separate sessions, so a switch in one tab does not reach
  another.

## Session states (FID-CLI-003)

`fides.State()` is one of `SignedOut`, `SigningIn`, `SignedIn identity`,
`Expired`, `Revoked`, `ProviderUnavailable`. Pass messages from the
`BroadcastChannel` to `fides.Receive`; they say only what happened, never a
token, and a tab still confirms with the provider before acting.

## Handing Arca its token provider (FID-CLI-001, ARCA-AUTH-001)

`fides.TokenProvider` has the shape of Arca's port,
`unit -> Async<Result<AccessToken, TokenUnavailable>>`, with the same four
failures as `Arca.TokenUnavailable`. Arca never references Fides; an
application that uses both references `EchelonFoundry.Fides.Arca`, which
depends on `EchelonFoundry.Arca.Core` 0.7.1 (installed by Conditor from its
verified release-asset feed, like Fides itself):

```fsharp
open Fides.Arca

let arcaTokens: Arca.TokenProvider = TokenBridge.ofClient fides
```

When Arca reports a `401` for the token, call `fides.ReportUnauthorized()`.
The client then makes one refresh attempt: a new token continues the session,
a refused refresh grant ends it as `revoked` (stores cleared, other tabs
told), and an outage keeps it as `provider_unavailable` without ever handing
out the rejected token again (FID-SES-005, FID-REL-010). Call it once per
`401`; do not loop on it.
