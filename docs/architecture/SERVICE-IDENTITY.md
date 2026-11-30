---
id: FIDES-SERVICE-IDENTITY
title: Service identity contract
status: accepted
version: 1.0.0
created: 2026-11-30
updated: 2026-11-30
owners:
  - fides
related_documents:
  - research/decisions/DF-FIDES-2026-0014--service-identities.md
  - docs/architecture/EXCHANGE-PROTOCOL.md
  - docs/security/THREAT-MODEL.md
  - docs/requirements/FIDES-REQUIREMENTS.md
tags: [service-identity, installation-token, github-app, audit]
provenance:
  contributions:
    EXE-20261130T201337119Z-8d1ade66:
      operations: [created]
      at: 2026-11-30T20:19:52.559Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Service identity contract (WI-0039)"
---

# Service identity contract

Background work (imports, scheduled jobs, CI, a future server-side enforcement
point) must not borrow a person's user-to-server token: it expires, carries the
person's reach and attributes the action to the person (SEC-THR-120). Per
DF-FIDES-2026-0014 option A, a service acts as a GitHub App **installation**,
with a token its own runtime mints from the App's private key. Fides defines the
contract; it does not host the key. Code: `src/Fides/ServiceIdentity.fs`.
Requirements: FID-SVC-001..004.

## 1. Principal kinds (FID-SVC-001)

| Kind | Principal text | Type |
|---|---|---|
| `User` | `github:583231` | `Principal` |
| `Installation` | `github-installation:42` | `ServicePrincipal` |
| `Bot` | `github-bot:7` | `ServicePrincipal` |

`PrincipalKind` has the cases of Arca 0.7's `IdentityKind` (a test compares the
names). A service principal is a distinct type, created only from a positive
numeric id, and its text can never be a person's: `Principal.create` refuses a
provider id ending `-installation` or `-bot`. `PrincipalText.kind` classifies a
text. At the untyped edge `ServiceCredential.accept` takes only a `ghs_`
installation token and refuses a user-to-server token (`ghu_`), refresh token,
or personal access token by name; in typed code `InstallationToken` and
`AccessToken` are different secret kinds, so one cannot be passed for the other.

## 2. Minting in the service's own runtime (FID-SVC-002)

```text
service runtime                                   GitHub
  holds App private key (own secret store)
  ServiceToken.mint ──► JWT (RS256, iss = App id, iat -60 s, exp +9 min)
                    ──► POST /app/installations/{id}/access_tokens ──►
                    ◄── 201 {token, expires_at (1 h), permissions, repositories}
```

- `ServiceToken.mint` is an `Effect`: it asks for a clock and one HTTP request, so
  a service runs it with its own runtime (`Fides.Hosting.Runtime.run` works; no
  secret-read effect is used, the key arrives as `ServiceIdentity`).
- The public exchange never mints installation tokens (option B was rejected: it
  would become an installation-token oracle). The exchange's sources, host and
  adapter do not mention the service module or an App key, and the module is
  compiled after the exchange; a test enforces both, and the exchange answers any
  installation-token path `not_found`.
- A key that is not a usable RSA key is `key_unusable` before any request;
  GitHub rejecting the JWT is `key_rejected`.
- The module sits in the core assembly because the contract is pure; it can be
  split into its own package if a consumer must not carry it.

## 3. Least privilege (FID-SVC-003)

A service declares each `Operation` with the `Scope` it needs: repositories
(always named, never "all") and permissions (GitHub's names, `read` or `write`).
`mint` takes the scope actually requested and refuses, **before calling GitHub**,
anything the operation did not declare: a repository not declared, a permission
not declared, `write` over a declared `read`, or a repository outside the
installation owner. A narrower request is allowed. The request body names exactly
the requested repositories and permissions. If GitHub answers with a token that
reaches more than was requested, the token is discarded (`scope_widened`).

`TokenCache` is a pure value the caller holds. It returns a token only for the
exact principal and scope it was minted for, never within five minutes of expiry,
never after it, and drops expired entries whenever a token is stored. A wider
token is never served for a narrower request.

## 4. Audit (FID-SVC-004)

Every mint is audited whatever the outcome (`minted`, `scope_refused`,
`key_rejected`, ...), and `ServiceAudit.performed grant action outcome at`
records any action done with a grant, always carrying the grant's principal. The
record has no field a token could occupy. `ServiceAudit.line` renders one JSON
line: `principal`, `principalKind`, `operation`, `action`, `repositories`,
`permissions`, `outcome`, `at`, `correlationId` (FID-OPS-007 shape). Writing the
line to a log is the service's job.

## 5. Verified and open

| Claim | Level | Where |
|---|---|---|
| Kinds, principal separation, user-token refusal, scope checks, cache, audit | unit | `tests/Fides.Tests/ServiceIdentityTests.fs` |
| JWT shape (RS256, issuer, lifetime) and token flow | simulated-provider | same file; the simulator verifies the signature with the public key |
| Real GitHub accepts the JWT, narrows tokens as requested, expires them in an hour | **open** | WI-0065, needs an App private key |
| A service runtime in a deployment (secret store, rotation, logging) | **open** | per service; not in this repository |

Operator action for WI-0065: create or reuse a GitHub App for the service,
install it on the target owner, and store its private key in the service's own
secret store. The key must never be given to the exchange.
