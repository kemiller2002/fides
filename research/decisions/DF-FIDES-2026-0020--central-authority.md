---
id: DF-FIDES-2026-0020
title: A central Fides authority with one GitHub App per environment, central sessions, OpenID Connect for applications, server-held GitHub credentials and an Arca gateway
status: accepted
version: 1.0.0
created: 2026-12-22
updated: 2026-12-22
owners:
  - fides
review_cycle: on-trigger
supersedes: []
superseded_by: []
related_documents:
  - research/decisions/DF-FIDES-2026-0004--stateless-exchange.md
  - research/decisions/DF-FIDES-2026-0010--authorization-ownership.md
  - research/decisions/DF-FIDES-2026-0016--shared-echelon-github-app-until-external-users.md
  - research/decisions/DF-FIDES-2026-0019--sealed-refresh-cookie-design.md
  - docs/architecture/CENTRAL-AUTHORITY.md
  - docs/requirements/FIDES-REQUIREMENTS.md
  - docs/hosting/AWS-AUTHORITY.md
tags: [architecture, sso, oidc, sessions, github-app, arca, security]
provenance:
  contributions:
    EXE-20261222T162529379Z-f06412c2:
      operations: [created]
      at: 2026-12-22T17:04:55.000Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
---

# DF-FIDES-2026-0020: Central authority

## Context

The owner directed on 2026-12-22 (issue #51; intake
`2026-12-22-centralized-fides-launch-priority.md`, claimed as
INPUT-c841d5e2973613ed) that Echelon applications sign in through one
centrally deployed Fides and one shared GitHub App per environment, with no
GitHub App per application and no GitHub credential in a browser.

GitHub allows a GitHub App at most ten callback URLs. The stateless exchange
(DF-FIDES-2026-0004) registers one callback per application and hands the
browser GitHub's own user token, whose reach is every repository the person
and the App can reach. That is why DF-FIDES-2026-0016 and FID-DATA-009
require a GitHub App per application before anyone but the owner signs in:
the App boundary was the only boundary between applications.

## Decision

1. **One authority per environment.** Fides is an OpenID Connect provider.
   The environment's GitHub App registers exactly one callback,
   `<issuer>/oauth2/callback`. Applications are public OpenID Connect clients
   registered in the authority's configuration with exact redirect URIs;
   adding one changes Fides configuration only (FID-CEN-001, FID-CEN-002).
2. **Central sessions.** The authority keeps a session per browser behind a
   host-only, HttpOnly, Secure, SameSite=Lax cookie. Applications on any
   domain reach it by a top-level redirect to the authorization endpoint; no
   third-party cookie is involved (FID-CEN-005, FID-CEN-006, FID-CEN-009).
3. **GitHub credentials stay on the server.** GitHub's access and refresh
   tokens are sealed with AES-256-GCM under a key from the secret store and
   kept in the session record. Applications receive Fides's own credentials:
   a five-minute RS256 access token for the gateway, an ID token, and a
   rotating refresh token bound to the client and the session
   (FID-CEN-004, FID-CEN-007, FID-CEN-008).
4. **The gateway is the boundary between applications.** Applications call
   `<issuer>/arca/...` with GitHub REST paths. The gateway derives the
   permitted repositories and actions from the token's registered client,
   refuses everything else without calling GitHub, and calls GitHub with the
   signed-in person's own user token, so GitHub still enforces the
   intersection of the person's rights and the App installation's. It never
   uses an installation token for interactive work (FID-CEN-011 to
   FID-CEN-014). Arca's GitHub adapter already takes its API base from
   configuration, so Arca needs no change: an application points it at the
   gateway and feeds it the Fides access token.
5. **State is one DynamoDB table.** Sessions, pending sign-ins, codes and
   refresh tokens are items with a time to live, keyed by the SHA-256 of the
   secret that finds them. Take-once semantics use a delete that returns the
   old item. No other new AWS service is introduced (FID-CEN-015,
   FID-CEN-018).
6. **Maintained implementations.** Tokens are created and validated with
   Microsoft.IdentityModel.JsonWebTokens; RSA, AES-GCM, HKDF and SHA-256 are
   the .NET base class library's. Fides writes no cryptographic primitive.

## What this revises

| Record | Revision |
|---|---|
| DF-FIDES-2026-0004 (stateless exchange, no session service) | Revised for the central path: the authority is stateful. The stateless exchange remains as shipped and can run beside the authority until it is retired (FID-CEN-016, FID-CEN-020). |
| DF-FIDES-2026-0010 (Fides authenticates; applications and Arca authorize) | Revised: Fides's gateway enforces which repositories and actions an *application* may use. GitHub stays the authority for what a *person* may do; domain authorization stays with applications. |
| DF-FIDES-2026-0016 and FID-DATA-009 (a GitHub App per application before external users) | Proposed to be superseded by server-side application isolation (FID-CEN-012). **Not yet superseded**: both stay in force, and sign-in stays owner-only, until FID-CEN-012 and FID-CEN-013 are verified against a real GitHub App and the owner approves. |
| DF-FIDES-2026-0019 (sealed refresh cookie, wire /v2) | Unchanged for the exchange. The central path does not use it: the browser holds a session cookie that carries no GitHub credential. |

## Why server enforcement can replace the App boundary

Under the exchange an application's browser code holds a GitHub token, so
only GitHub can confine it, and GitHub confines by App. Under the authority
no application holds a GitHub token: every repository operation passes the
gateway, which knows which registered client is asking from a token it
signed itself. A compromised or malicious application can therefore ask
only for its own registered repositories and actions. The person's GitHub
rights still apply underneath, so the gateway can narrow access but cannot
grant any.

## Consequences

- Fides becomes availability-critical for data access, not only sign-in. It
  fails closed: no store, key or GitHub answer means no operation.
- Logout is immediate at the gateway and at refresh; an access token used at
  some other resource server would live up to five minutes.
- An authorization withdrawn at GitHub is refused by GitHub on the next
  operation, and ends the session when GitHub's token is next renewed (at
  most eight hours).
- GitHub's response headers do not pass the gateway; a rate limit is restated
  as `Retry-After` and `x-ratelimit-remaining: 0`. Responses are limited to
  1 MiB by the HTTP port and 6 MB by Lambda.
- Organization-scoped tenant claims (FID-ORG) are not carried by central
  tokens yet; the tenant boundary of this slice is the registered repository
  set of each client.

## Alternatives rejected

- **A GitHub App per application**: the cost the owner's direction removes,
  and bounded by GitHub's limits on a person's patience, not on security.
- **Backend-for-frontend per application**: one more server per application;
  the gateway gives the same custody with one.
- **Signing with KMS asymmetric keys**: stronger key custody, but a KMS call
  per token. Kept as a later hardening; keys are in Secrets Manager with
  rotation by key list.

## Status of evidence

Implemented and verified against the GitHub simulator, an emulated store and
the Lambda function in process. **No live GitHub, AWS or real-browser
evidence exists.** Production use, and any sign-in by a person other than
the owner, remain blocked on that evidence.
