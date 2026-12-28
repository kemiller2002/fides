---
id: FIDES-CENTRAL-AUTHORITY
title: Central authority
status: accepted
version: 1.0.0
created: 2026-12-22
updated: 2026-12-22
owners:
  - fides
provenance:
  contributions:
    EXE-20261222T162529379Z-f06412c2:
      operations: [created]
      at: 2026-12-22T17:05:09.000Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
---

# Central authority

Decision: [DF-FIDES-2026-0020](../../research/decisions/DF-FIDES-2026-0020--central-authority.md).
Requirements: FID-CEN in [FIDES-REQUIREMENTS.md](../requirements/FIDES-REQUIREMENTS.md).
Deployment: [AWS-AUTHORITY.md](../hosting/AWS-AUTHORITY.md).

Verification status: simulator and in-process only. Nothing here has run
against real GitHub, AWS or a browser (FID-CEN-019, FID-CEN-020), and the
owner-only restriction of DF-FIDES-2026-0016 stays in force until it has.

## Shape

```
application (WASM, any registered origin)
   |  OIDC code + PKCE, top-level redirect          Fides tokens only
   v
Fides authority  <issuer>                             one per environment
   /.well-known/openid-configuration, /oauth2/{authorize,token,userinfo,
   jwks,revoke,logout,logout/confirm}
   /oauth2/callback   <- the one GitHub callback
   /arca/...          <- repository gateway (GitHub REST paths)
   |  GitHub user token (sealed at rest, never leaves the server)
   v
GitHub (one App per environment)
```

- `src/Fides.Authority`: pure `Effect` programs. `Oidc` (provider), `Logout`, `Sessions`
  (central session, GitHub grant custody and renewal), `Gateway` (Arca
  boundary), `Registry` (registered applications and their repository policy),
  `Jose` (RS256), `Records` (store codecs, sealing).
- `src/Fides.Hosting` `Host.handleCentral` and `src/Fides.Hosting.Aws`
  (`DynamoStore`, `Function.startup`) host it. The same Lambda package runs as
  the exchange or as the authority, by configuration.
- `src/Fides.Client` `CentralClient.create` gives an application the same
  `FidesClient` interface as the exchange client.

## What an application holds

A five-minute access token (`aud = <issuer>/arca`, bound to its `client_id` and
the central session), an ID token, and a rotating refresh token, in tab storage.
It never holds a GitHub credential. The browser holds the host-only, HttpOnly
session cookie for the authority's origin, which is what makes the second
application's sign-in silent.

## Outages, sign-out and clocks

- A request the store could not carry out answers 503, and a retry with the
  same refresh token normally works. The person signs in again when the store
  could not take the token back either, or when the request redeemed a sign-in
  code, which works once. `/oauth2/revoke` answers 503 when the
  token may not have been revoked, and `CentralClient.SignOut` then returns
  `RevocationFailed`.
- When logout could not end the central session, the page says that sign-out
  did not finish and offers "Try again". When the browser holds that same
  session, its cookie is cleared all the same, so nobody signs in silently from
  that browser. With `fides_revoke=upstream`, GitHub is asked only once the
  session has ended.
- A renewal answered after its session ended (sign-out here or in another tab,
  or a newer sign-in) is discarded, and the refresh token it brought is revoked.
- The client accepts an ID token up to five minutes past its expiry by the
  browser's clock, and counts the refresh token's lifetime on that clock.

## Who logout signs out

Logout ends the session named by the ID token the application sends (the
hint). The browser may hold a different session by then (FID-CEN-023).

| The browser holds | What logout does |
|---|---|
| The same session, no session, or one that has run out | Ends the hint's session and clears the cookie |
| Another session of the same person | Ends both and clears the cookie. If either could not be ended the answer is 503, and trying again finishes it |
| Another person's session | Ends the hint's session, then asks that person whether to sign them out too. Their session and cookie stay until they say yes |
| A session the store could not read | Ends nothing and changes no cookie; 503 with "Try again" |

- A hint that is missing, forged or not an ID token is refused with 400 and
  changes nothing. An expired hint of any age is accepted: it still proves who
  asks.
- The question names the browser's own GitHub login and the application. It
  does not say who else was signed in.
- The answer is posted to `/oauth2/logout/confirm`. It works once, for as long
  as a pending sign-in (ten minutes by default), and only with the cookie of
  the session it is about. A post from another site is refused.
- Yes and no both return to the application's registered address with its
  `state`. With no address, a page says what happened.
- `fides_logout` in that address is about the hint's person only. It does not
  say how the browser's person answered. `fides_revoke=upstream` never touches
  the browser's person's authorization.
- With `fides_revoke=upstream`, `fides_logout` is `upstream_revoked` when GitHub
  confirmed the withdrawal. If the person has two sessions, either may make it.
  Otherwise it is `upstream_revocation_failed`: this request did not withdraw
  the authorization. That includes a session that had already run out, and a
  repeated request after an earlier one ended the session, even if the earlier
  one did withdraw it.
- `CentralClient.SignOut` returns before any of this, when the browser is sent
  to the authority. Its result is about the application's own refresh token,
  not about the browser's session.
- The audit line's operation is `logout` with the outcome `confirmation_asked`,
  then `logout.confirm` with `signed_out` or `session_kept`.

## How a repository call is decided

1. The access token verifies (signature, issuer, audience, type, expiry).
2. Its session is live (so logout is immediate).
3. The request's `Origin`, when present, belongs to the token's client.
4. The path is an allowlisted repository data operation on a repository the
   client's registration lists, for the action (read or write) it lists.
5. GitHub is called with the person's user token; GitHub's own answer stands.

## Using it from Arca

Set Arca's GitHub `ApiBase` to `<issuer>/arca` and give it the Fides token
provider (`Fides.Arca.TokenBridge.ofClient`). Arca needs no change.

## Registering an application

Add a client to the authority's configuration document and redeploy; no GitHub
change is needed:

```json
{ "clientId": "chrona", "name": "Chrona",
  "redirectUris": ["https://chrona.example/"],
  "postLogoutRedirectUris": ["https://chrona.example/"],
  "resources": [{ "repository": "acme/chrona-data", "actions": ["read", "write"] }] }
```

Two clients may not share an origin. The App must be installed on each listed
repository.

## Known limits of this release

- No tenant claim and no installation-to-organisation validation (FID-CEN-021).
- The gateway buffers responses (API Gateway's payload limit applies), forwards
  no GitHub response headers except rate-limit restatement, and serves only the
  allowlisted families.
- The direct exchange still exists beside the authority (FID-CEN-022).
