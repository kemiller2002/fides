---
id: FIDES-RUNBOOK-TOKEN-LEAK
title: Runbook: a leaked token class
status: draft
version: 0.1.0
created: 2026-11-30
updated: 2026-11-30
owners:
  - fides
related_documents:
  - docs/runbooks/README.md
  - docs/security/THREAT-MODEL.md
  - docs/hosting/AWS.md
tags: [runbook, operations, security]
provenance:
  contributions:
    EXE-20261130T100323917Z-67ffa1e3:
      operations: [created]
      at: 2026-11-30T10:22:04Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Operator runbooks (WI-0030, FID-OPS-012)"
    EXE-20261130T185440953Z-7b097dff:
      operations: [modified]
      at: 2026-11-30T18:56:54Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Binding key separate from the client secret (WI-0051)"
---

# Runbook: a leaked token class

A token class is one kind of credential Fides handles: the authorization
code (single use, minutes), the PKCE verifier, the access token (8 hours),
the provider refresh token (6 months) and the application-bound refresh token
(`fgb2.` prefix, which wraps the provider refresh token). Fides logs none of
them: the audit line holds an allowed field set and a test scans every
operation's log and fault output for token material (FID-OPS-007,
FID-EXC-005).

## Detection signal

- A token or code is found outside its owner's browser: a log, an error
  report, analytics, a support ticket, a screenshot, an application's server.
- An application reports it persisted or transmitted a token.
- A leak-scan or `DiagnosticsTests`/`OperationalTests` failure in CI.
- A burst of `code_rejected` or `refresh_rejected` outcomes in the audit.

## Containment

First decide which class leaked and how far:

| Class | Lifetime | Containment |
|---|---|---|
| Authorization code | minutes, single use | Nothing to revoke once used; confirm with the audit that the code was exchanged by its owner. |
| Access token | 8 h | Revoke it: `POST /v1/revoke` through the owning application, or ask the person to sign out. It also expires on its own. |
| Provider refresh token or bound refresh token | up to 6 months | Revoke the person's whole grant: `POST /v1/revoke-grant` with the bound pair (FID-SES-010), which ends every token the person holds for the provider client, in every application sharing it. If only the token, not the pair, leaked, the person signs out everywhere from any Echelon application. |
| Many people at once | | Rotate the client secret ([client-secret-rotation.md](client-secret-rotation.md)): every bound refresh token is refused afterwards (`GrantBinding` keys on the secret), so every person signs in again. Access tokens already issued live to expiry; GitHub's own revocation of them needs the owner's action at GitHub and is to be confirmed in a rehearsal. |

Then stop the source: fix the leaking application or log path, purge the
copy (a Fides log leak is a Fides defect: file it, fix it, and delete the
affected CloudWatch log streams), and tell affected people.

## Finding who was affected

Search the function log group for the correlation ids tied to the leak, and
by `principal` (`github:<id>`) for the people involved. The audit names the
person for sign-in and for any refusal after identification (FID-OPS-007);
refresh and revoke are not attributed to a person, because they carry only
tokens. Do not search for token values: they are not in the logs.

## Recovery and evidence

Record the class, window, people affected, actions and times. If the root
cause is in Fides, add a test that fails on it before the fix.

## Relies on

FID-OPS-007 (audit names the principal, nothing secret), FID-SES-010,
FID-AUZ-009 (grants are bound to applications), FID-EXC-005, FID-OPS-004
(correlation ids to trace a report to a request).
