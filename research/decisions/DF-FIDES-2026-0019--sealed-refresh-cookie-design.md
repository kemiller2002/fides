---
id: DF-FIDES-2026-0019
title: Sealed HttpOnly refresh cookie is designed as wire /v2 (protocol 3.0.0); nothing is implemented until the owner answers four questions
status: draft
version: 1.0.0
created: 2026-11-30
updated: 2026-11-30
owners:
  - fides
review_cycle: on-trigger
supersedes: []
superseded_by: []
related_documents:
  - research/decisions/DF-FIDES-2026-0015--browser-token-retention.md
  - docs/architecture/EXCHANGE-PROTOCOL.md
  - docs/security/THREAT-MODEL.md
  - docs/requirements/FIDES-REQUIREMENTS.md
tags: [client, tokens, browser, security, protocol]
provenance:
  contributions:
    EXE-20261130T200606576Z-3717a985:
      operations: [created]
      at: 2026-11-30T20:10:10.926Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Sealed refresh cookie design (WI-0040)"
---

# DF-FIDES-2026-0019 — Sealed refresh cookie design

- **Date:** 2026-11-30
- **Status:** draft (a proposal; not accepted). DF-FIDES-2026-0015 (accepted) authorizes the design
  only: "design option 2 as Fides 1.0's protocol change". This record holds the
  design's choices and the questions that gate building it. It changes no
  released behaviour.
- **Work item:** WI-0040. Requirement: FID-SES-008. Threats: SEC-THR-106,
  SEC-THR-124, SEC-THR-125.
- **Design:** `docs/architecture/EXCHANGE-PROTOCOL.md` section 7.

## What was done now

Per DF-FIDES-2026-0015 option 1: the client guide states that persistent mode
keeps a six-month refresh token readable by page script, that no application
should enable persistence by default, and that a strict CSP is a condition of
use. The 0.2.0 API is unchanged and has no default persistent mode.

## Choices in the design

| Choice | Decision | Why |
|---|---|---|
| Wire version | New `/v2` paths; document 3.0.0; `/v1` served alongside for one release | Removing `refreshToken` from responses is incompatible |
| Cookie | `__Secure-fides-<application>`, `Path=/v2`, `Secure; HttpOnly; SameSite=Strict`, host-only | Per-application isolation; narrowest path; `__Host-` needs `Path=/` |
| Sealing | AES-256-GCM, HKDF-SHA256 from operator `sealingKey`, AAD = version, application, cookie name | Platform crypto, no dependency; cookie cannot cross applications |
| Key custody | New operator secret with `current` and `previous`, rotated as DF-FIDES-2026-0017 | Confidentiality key is not the authenticity key or the client secret |
| State | None; exchange stays stateless | DF-FIDES-2026-0004, 0012 |
| CSRF | `SameSite=Strict`, registered `Origin`, `Sec-Fetch-Site`, JSON content type only | Defence in depth; no `GET` endpoints |
| Hosting | Exchange and applications must share a registrable domain; start-up refuses otherwise | Browsers withhold cross-site cookies; public-suffix hosts excluded |
| Rejected: encrypt in the client | A key in the page is a key for the attacker | |
| Rejected: backend-for-frontend | DF-FIDES-2026-0012 option 3 stays a separate, larger step | |

## Residual risk accepted by the design

Script in the origin can still call the exchange from the victim's open page
and still reads the eight-hour access token (SEC-THR-106 stays open, reduced from
six months anywhere to the life of the open page). A stolen cookie file is a
bearer credential for the exchange until the provider rotates the token under it
(SEC-THR-125). The design adds no revocation list.

## Questions for the owner (they gate implementation)

1. **Retention semantics.** Accept that under v2 `MemoryOnly` no longer ends on
   reload (the session cookie resumes it)? The alternative, refusing a cookie in
   `MemoryOnly`, leaves the refresh token script-readable in that mode and
   removes most of the benefit. Recommendation: accept, in the major version.
2. **Same-site hosting.** Is `auth.echelonfoundry.com` (same registrable domain
   as every Echelon application) acceptable as the exchange host for all
   applications? If any application lives on another domain, it stays on `/v1`.
3. **Removal of `/v1`.** One release of overlap, or longer for applications that
   cannot move to a same-site exchange?
4. **Existing persistent sessions.** Accept forced re-sign-in on first run of a v2
   client (nothing is migrated)? Recommendation: accept.

## Consequences

- FID-SES-008 is `implemented-unverified` for what is built (guide, no default),
  and the sealed cookie is carried by the follow-up work item that names it.
- Building it needs: the answers above, the `sealingKey` secret in the AWS
  template and deployment script, the credentials-aware CORS and fetch change in
  the client, and tests at every level in protocol section 7.8, including a real
  browser and live GitHub.
- On acceptance, this record becomes `accepted` (the decision schema has no "proposed" status, so it is `draft` until then) and the protocol section's
  heading drops "design only".
