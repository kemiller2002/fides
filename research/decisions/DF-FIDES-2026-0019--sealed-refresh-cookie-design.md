---
id: DF-FIDES-2026-0019
title: Sealed HttpOnly refresh cookie is wire /v2 (protocol 3.0.0); the owner's four questions are answered by timed-out defaults and the build is WI-0064
status: accepted
version: 1.1.0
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
    EXE-20261130T205910610Z-dbdf814c:
      operations: [modified]
      at: 2026-11-30T21:21:11Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Sealed HttpOnly refresh cookie, wire /v2 (WI-0064)"
---

# DF-FIDES-2026-0019 — Sealed refresh cookie design

- **Date:** 2026-11-30
- **Status:** accepted, on the owner's four answers below, which are **timed-out
  defaults** the owner may still override (OWNER-2026-11-30-04, 30-minute rule;
  recorded as OWNER-2026-11-30-05 in `kemiller2002/echelon-organization-administration`,
  `work-queue/DECISIONS.md`). DF-FIDES-2026-0015 (accepted) authorizes the design:
  "design option 2 as Fides 1.0's protocol change". This record holds the
  design's choices and the answers that let it be built. An override changes
  the affected behaviour in a later version; it does not undo what is built.
- **Work items:** WI-0040 (design), WI-0064 (build). Requirement: FID-SES-008.
  Threats: SEC-THR-106, SEC-THR-124, SEC-THR-125.
- **Design:** `docs/architecture/EXCHANGE-PROTOCOL.md` section 7.

## What was done now

Per DF-FIDES-2026-0015 option 1: the client guide states that persistent mode
keeps a six-month refresh token readable by page script, that no application
should enable persistence by default, and that a strict CSP is a condition of
use. The 0.2.0 API is unchanged and has no default persistent mode.

## Choices in the design

| Choice | Decision | Why |
|---|---|---|
| Wire version | New `/v2` paths; document 3.0.0; `/v1` served alongside until every Echelon client is on `/v2`, with at least 90 days' notice | Removing `refreshToken` from responses is incompatible |
| Cookie | `__Secure-fides-<application>`, `Path=/v2`, `Secure; HttpOnly; SameSite=Strict`, host-only | Per-application isolation; narrowest path; `__Host-` needs `Path=/` |
| Sealing | AES-256-GCM, HKDF-SHA256 from operator `sealingKey`, AAD = version, application, cookie name | Platform crypto, no dependency; cookie cannot cross applications |
| Key custody | New operator secret with `current` and `previous`, rotated as DF-FIDES-2026-0017 | Confidentiality key is not the authenticity key or the client secret |
| State | None; exchange stays stateless | DF-FIDES-2026-0004, 0012 |
| CSRF | `SameSite=Strict`, registered `Origin`, `Sec-Fetch-Site`, JSON content type only | Defence in depth; no `GET` endpoints |
| Hosting | Exchange and application must share a registrable domain; an application that does not stays on `/v1` | Browsers withhold cross-site cookies; public-suffix hosts excluded |
| Rejected: encrypt in the client | A key in the page is a key for the attacker | |
| Rejected: backend-for-frontend | DF-FIDES-2026-0012 option 3 stays a separate, larger step | |

## Residual risk accepted by the design

Script in the origin can still call the exchange from the victim's open page
and still reads the eight-hour access token (SEC-THR-106 stays open, reduced from
six months anywhere to the life of the open page). A stolen cookie file is a
bearer credential for the exchange until the provider rotates the token under it
(SEC-THR-125). The design adds no revocation list.

## The owner's questions and the answers that apply

No answer arrived within the 30 minutes the sprint allows (OWNER-2026-11-30-04),
so the recommended default applies to each. The owner can override any of them.

| # | Question | Answer applied | What it changed in the build |
|---|---|---|---|
| 1 | Accept that under v2 `MemoryOnly` no longer ends on reload (the cookie resumes it)? | **No.** `MemoryOnly` sessions do not survive a reload under v2; `MemoryOnly` stays strictly in memory | `MemoryOnly` gets **no cookie**: `retention: memory` returns the refresh token in the body, in memory only, as under `/v1`. This takes the alternative the question named: the refresh token stays script-readable for the life of the page in that mode. Applications that want it out of script's reach in every mode use `SessionScoped` (protocol 7.5) |
| 2 | Is `auth.echelonfoundry.com`, same-site with the Echelon applications, acceptable as the exchange host? | **Yes** | Same-site checked per application against `exchangeOrigin`; an application on another site stays on `/v1` and is `not_found` on `/v2` (protocol 7.4) |
| 3 | Removal of `/v1`: one release of overlap, or longer? | **`/v1` remains until every Echelon client is on `/v2`, with at least 90 days' notice** | `/v1` is untouched and served alongside; no removal date is set (protocol 7.7) |
| 4 | Accept a forced re-sign-in for existing persistent sessions? | **Yes** | A `/v2` client discards a stored `/v1` session and nothing is migrated (protocol 7.7) |

## Consequences

- FID-SES-008 is `implemented-unverified`: the sealed cookie is built and tested
  at the unit, simulated-provider, emulated-host and browser-wasm levels (the
  client under WebAssembly, and the cookie's attributes in a real Chromium); the
  requirement is not verified until the live-provider check (GitHub's rotation
  through the cookie, and refusal of a stolen older cookie) passes. That is open
  work (WI-0066).
- Operators must create the `sealingKey` secret and deploy with the new
  `SealingKeySecretArn` parameter before `/v2` is served; nothing has been
  deployed and no secret created by this work.
- Deviations from the design as first written, all recorded in protocol section 7:
  the sealed plaintext carries `persistent` so the cookie's lifetime survives a
  refresh; `memory` is a third `retention` value (answer 1); same-site is checked
  per application rather than refusing to start (answer 2: an off-site
  application stays on `/v1`); the cookie is deleted on revoke only, not on a
  refused refresh, because a second tab's stale refresh would otherwise delete
  the cookie the first tab just rotated.
- The protocol section's heading no longer says "design only".
