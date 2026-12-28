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
   jwks,revoke,logout}
   /oauth2/callback   <- the one GitHub callback
   /arca/...          <- repository gateway (GitHub REST paths)
   |  GitHub user token (sealed at rest, never leaves the server)
   v
GitHub (one App per environment)
```

- `src/Fides.Authority`: pure `Effect` programs. `Oidc` (provider), `Sessions`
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
  did not finish and offers "Try again". The browser's session cookie is
  cleared all the same, so nobody signs in silently from that browser. With
  `fides_revoke=upstream`, GitHub is asked only once the session has ended.
- A renewal answered after its session ended (sign-out here or in another tab,
  or a newer sign-in) is discarded, and the refresh token it brought is revoked.
- The client accepts an ID token up to five minutes past its expiry by the
  browser's clock, and counts the refresh token's lifetime on that clock.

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
