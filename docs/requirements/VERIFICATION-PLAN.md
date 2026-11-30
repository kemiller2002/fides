---
id: FIDES-VERIFICATION-PLAN
title: Fides Dokimos verification plan
status: draft
version: 0.1.0
created: 2026-11-09
updated: 2026-11-09
owners:
  - fides
related_documents:
  - docs/requirements/FIDES-REQUIREMENTS.md
  - docs/requirements/TRACEABILITY-MATRIX.md
  - .dokimos/policy.json
tags: [verification, dokimos, testing]
provenance:
  contributions:
    EXE-20261109T142541284Z-a3f0d18d:
      operations: [created]
      at: 2026-11-09T14:44:51.456Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Fides requirements expansion and security architecture review (WI-0022)"
    EXE-20261130T212719493Z-e379989e:
      operations: [modified]
      at: 2026-11-30T21:31:23.751Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Dokimos requirement verification and Praxis requirement catalogue (WI-0034)"
---

# Fides verification plan

How every requirement is verified, by which kind of test, and how Dokimos
gates it.

## 1. Verification levels

| Level | What runs | Proves | Never proves |
|---|---|---|---|
| `document` | A test reads a repository document | The definition exists | Behaviour |
| `unit` | Pure functions and the client against `FakeBrowser` | Fides's logic | Any platform or provider behaviour |
| `integration` | Several components or the CI pipeline together | Wiring | Provider behaviour |
| `simulated-provider` | The exchange and client against Fides's own GitHub simulator (`tests/Fides.Acceptance/GitHubSimulator.fs`) | Fides's handling of every provider answer it models | That GitHub answers that way |
| `emulated-host` | The built Lambda `bootstrap` against an emulated Runtime API, and the function over real HTTP | The deployable artefact's wiring | AWS itself |
| `browser-wasm` | The client in the trimmed browser-wasm runtime under Node (`scripts/verify-wasm.sh`) | The client in the real runtime | A real browser's storage, CSP or tabs |
| `live-provider` | Against real GitHub with a test App, on demand | Provider assumptions | — |
| `manual-accessibility` | Recorded keyboard, screen-reader and audit sessions | Accessibility in practice | — |

**Rule (FID-TEST-004):** a requirement whose `Levels required` includes
`live-provider` cannot be `implemented-verified` until a live test ran.
Today no live test exists: 26 requirements need `live-provider` and none
has it, so none of them is `implemented-verified`.

## 2. Gates in CI

| Gate | Where | Fails when |
|---|---|---|
| Requirement accounting (existing) | `RequirementsTraceabilityTests` | A requirement is neither planned by open work nor verified; a test claims an undeclared requirement |
| Catalogue structure (FID-TEST-003) | `RequirementsCatalogueTests` | A field is missing or a value not allowed; a dependency is dangling; a statement is not normative |
| Status honesty (FID-TEST-004) | `RequirementsCatalogueTests` | `implemented-verified` without a test or below a required level; `missing` while a test claims it; not verified and not planned; a P0 security requirement without an adversarial test |
| Matrix freshness (FID-TEST-005) | `RequirementsCatalogueTests` | `TRACEABILITY-MATRIX.md` differs from the catalogue |
| Acceptance catalogue (FID-TEST-001) | `AcceptanceCatalogueTests` | An issue #1 category, refusal code or session state has no scenario |
| Adapter conformance (FID-TEST-002) | `ConformanceTests` | An adapter differs from the core |
| Dokimos quality gate | `.github/workflows/dokimos.yml` | Compiler errors or failed tests (ratchets at 0) |

## 3. How Dokimos validates requirement coverage

Fides pins **Dokimos 0.11.1**, the latest release (checked against
`kemiller2002/dokimos` releases on 2026-11-30). It does two jobs:

1. **Build and test evidence** (`quality.snapshot`, `compare`, `evaluate`,
   `history`), gated by `.github/workflows/dokimos.yml`. The catalogue gates
   above run inside the `dotnet test` step whose TRX results Dokimos ratchets
   with `tests.failed = 0`. A requirement-status lie fails a test, which
   fails the Dokimos gate. Dokimos does not read requirement IDs here.
2. **Requirement verification** (`dokimos verification requirements`), run by
   `.github/workflows/requirement-verification.yml` through
   `scripts/verify-requirements.sh` against the verification manifest in
   section 4.

## 4. Dokimos requirement verification (FID-TEST-014, WI-0034)

Dokimos 0.11.1 (in echelon-current 1.37.2) adds
`dokimos verification requirements`, which reads a Praxis
`praxis.verification-manifest/1`, checks `data-requirement-id` hooks in the
UI source, and takes browser observations and Playwright results, with
statuses PASS / FAIL / BLOCKED / NOT_RUN / NOT_APPLICABLE. Steps:

1. Move the Conditor pins to echelon-current. Done in WI-0048
   (echelon-current 1.42.0: Praxis 3.25.0, Dokimos 0.11.1, Arca 0.7.0); the
   pins are now Praxis 3.26.0, Dokimos 0.11.1 and Arca 0.7.1 in
   `conditor.json`. The Dokimos workflow and `.dokimos/installation.json`
   already carry 0.11.1; WI-0034 found nothing left on 0.2.0 except prose,
   now corrected.
2. Express the UI requirements as a `praxis.requirement-catalog/1`
   (`requirements/ui-catalog.json`, `idPattern` `^FID-[A-Z]+-\d{3}$`). Every
   entry carries its FID-UX ID and cites `FIDES-REQUIREMENTS.md` and the
   screen inventory as `sources`. Done in WI-0034.
3. Compile the verification manifest
   (`requirements/ui-verification-manifest.json`) with
   `praxis requirements manifest compile`. Done in WI-0034: 7 requirements,
   29 mandatory obligations.
4. Run `dokimos verification requirements` against it in CI. Done: the
   `Requirement verification` workflow checks the manifest is CURRENT
   (`praxis requirements manifest check`), downloads the pinned Dokimos
   release (SHA-256 checked), runs the verifier and uploads the report.
5. Keep the xUnit gates for protocol and server requirements, which a
   browser-oriented verifier does not cover.

**What Dokimos reports today, and why that is the honest answer.** Fides has
no UI (WI-0031), so the verifier reports `NOT ACCEPTED`: 7 of 7 requirements
failed, 0% verified, every V1 `mapped` obligation `FAIL` (no
`data-requirement-id` in any source) and every other obligation `BLOCKED`
(no observations). The workflow records this as a notice and does not fail,
because failing every pull request for an absent UI would hide real
failures; it does fail when the manifest is stale, the download's checksum
differs, or Dokimos cannot run. When the UI exists, WI-0031 adds
`data-requirement-id` markup through Forma's `RequirementIdentity`, an
implementation map, and Playwright probes whose observations go in
`requirements/observations/`; `scripts/verify-requirements.sh` then passes
them to Dokimos and a still-unaccepted run should fail CI. That remainder is
FID-TEST-014's open work.

**Which FID-UX requirements the manifest covers.** FID-UX-004 (landing
region), 005 (sign-in control), 006 (loading indicator), 007 (recovery
action), 009 (live region), 010 (authorization-denial message) and 015
(re-authenticate control). The others are not observable by the generic
checks and keep their own evidence: 001 and 002 (client contract, Limen
integration: unit, browser-wasm), 003 (Forma brand: review), 008 (WCAG 2.2
AA: `manual-accessibility`), 011 and 012 (deferred), 013 and 014 (response
headers: framing and CSP, tested at the exchange or host, not in the DOM).
Several covered requirements are only partly modelled (the entry's `notes`
say which part); a requirement passing here is never the whole of its
FID-UX statement.

## 5. Mandatory adversarial tests

| Category | Existing tests | Missing tests | Level needed |
|---|---|---|---|
| Cross-tenant access | `CrossTenantTests`: exchange, tenant view and Arca's GitHub adapter against simulated GitHub (FID-TEST-006, WI-0027) | GitHub refusing tenant A's token on tenant B's repository with two real installations (WI-0055, WI-0063) | simulated-provider, live-provider |
| Privilege escalation | `PrivilegeEscalationTests`: authority fields, tenant-context forgery, membership election, assignment paths (FID-TEST-007, WI-0027) | Role-assignment cases and the live level need the role model (FID-AUZ-006) and a live App (WI-0063) | unit, live-provider |
| Token replay | `replayed-state`, `replayed-code`, single-flight refresh | Live single-use (FID-TEST-010, FID-TEST-011) | live-provider |
| Expired tokens | `expired-session-refreshes`, `expired-refresh-token`, `expired-state`; clock-skew cases (FID-REL-006) and boundary instants (FID-REL-007) in ClientCorrectnessTests and ClientEndToEndTests | none at unit level | unit |
| Revoked credentials | `revoked-identity`, `revoked-refresh`, `revoked-identity-reported`, `unauthorized-refreshes`, `unauthorized-outage` (401-then-refresh, FID-SES-005) | Live revocation (FID-TEST-012, FID-TEST-013) | unit, live-provider |
| Malformed callbacks | `invalid-state`, `missing-state`, `unsolicited-callback`, non-JSON body, cross-application and cross-tab callbacks (FID-IDN-004); `MalformedInputTests`: seeded generated bodies, paths, methods, origins and callback queries (FID-TEST-008, WI-0027) | none at this level | unit, simulated-provider |
| Missing permissions | `repository-access-denied` at sign-in | At refresh (FID-AUZ-008); App permission set (FID-AUZ-010) | simulated-provider, live-provider |
| Unauthorized data access | Arca bridge failure mapping; `ArcaAccessTests`: Arca's GitHub adapter with each refusal and nothing sent or mutated (FID-TEST-009, WI-0027) | Directly against GitHub (FID-AUZ-002) | simulated-provider, live-provider |
| Provider failures | `provider-outage`, `callback-provider-outage`, `expired-session-outage`, 5xx/429/transport classification | Live failure shapes (FID-TEST-010) | live-provider |
| Cross-application confused deputy | none | FID-AUZ-009 | unit, simulated-provider |

Every test in this table must exercise the enforcement boundary: the
exchange's HTTP surface, the client's public API, or GitHub itself. A test
that hides a button and asserts it is hidden verifies nothing here.

## 6. Live-provider suite (FID-TEST-010..013)

Run on demand, never on pull requests, against a test-environment GitHub
App whose credentials come from the CI secret store (never the
repository). Each run writes an evidence record with the App id, the time
and each assertion's outcome. Blocked until the operator registers the
test App; Fides does not create or rotate credentials.
