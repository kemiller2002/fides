---
id: FIDES-RUNBOOKS
title: Fides operator runbooks
status: draft
version: 0.2.0
created: 2026-11-30
updated: 2026-12-03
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
      at: 2026-11-30T10:22:02Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Operator runbooks (WI-0030, FID-OPS-012)"
    EXE-20261203T092554474Z-c3a5c3cc:
      operations: [modified]
      at: 2026-12-03T09:32:30.000Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Link the release evidence procedure (WI-0060)"
---

# Fides operator runbooks

These are the procedures an operator follows when something goes wrong with a
deployed Fides exchange, and the one procedure that should be rehearsed before
it is needed. They are written for the production-only deployment (owner
decision of 2026-11-10: there is no separate test environment), so a
rehearsal is run against production at a quiet time, with the watch described
in [client-secret-rotation.md](client-secret-rotation.md) running.

Status: **draft, not yet rehearsed.** FID-OPS-012 and FID-OPS-014 stay open
until a rehearsal record exists (see "Rehearsal records" below). Nothing in
this repository has been run against a live AWS account or GitHub App.

| Runbook | Use it when | Detection signal | Relies on |
|---|---|---|---|
| [client-secret-compromise.md](client-secret-compromise.md) | the GitHub App client secret may be known to someone else | operator report, unexpected `CONFIGURATION.UNAVAILABLE`, GitHub security notice, a secret found in a log or repository | FID-OPS-001, FID-OPS-003, FID-OPS-014, FID-SES-010 |
| [leaked-token-class.md](leaked-token-class.md) | a kind of token (access, refresh, bound refresh, code) may have been exposed | a token seen outside its owner's browser, an application reports it, a leak-scan failure | FID-OPS-007, FID-SES-010, FID-AUZ-009, FID-EXC-005 |
| [compromised-release.md](compromised-release.md) | a Fides release asset or dependency may be malicious | attestation or checksum failure, a dependency advisory, a report | FID-OPS-009, FID-OPS-010, FID-CLI-004 |
| [provider-incident.md](provider-incident.md) | GitHub is down, degraded or answering unexpectedly | `ProviderUnavailable` or `ProviderContractViolation` alarm, GitHub's status page | FID-OPS-003, FID-EXC-004, FID-OPS-004 |
| [client-secret-rotation.md](client-secret-rotation.md) | scheduled rotation, and the rehearsal of the same steps | calendar; secret age | FID-OPS-001, FID-OPS-013, FID-OPS-014 |

## Release procedures

| Runbook | Use it when | Relies on |
|---|---|---|
| [release-evidence.md](release-evidence.md) | a version has been published and its run is to be recorded as supply-chain evidence (WI-0060) | FID-OPS-009, FID-OPS-010, FID-CLI-004 |

## The tools every runbook uses

- **The correlation id.** Every response carries `X-Fides-Request-Id`; every
  audit line and every Aegis fault in the function's log group carries the
  same value as `correlationId`; the API Gateway access log records it as
  `requestId` (FID-OPS-004). A person's support reference is that id.
- **The audit line.** `operation`, `application`, `outcome`, `principal` (only
  once the person was identified, as `github:<id>`), `correlationId` and
  `durationMs`. Never a token, a code, a verifier or a secret (FID-OPS-007).
  Search the function log group `/aws/lambda/fides-exchange-<environment>`.
- **The alarms.** The stack creates an SNS topic (output `AlarmTopicArn`) and
  alarms `ConfigurationUnavailable`, `ProviderContractViolation`,
  `UnexpectedFailure` and `ProviderUnavailable` (FID-OPS-003). Set
  `AlarmEmail`, or subscribe a pager to the topic yourself.
- **The smoke test.** `scripts/smoke-test.sh` (FID-OPS-013).
- **Release verification.** `scripts/verify-release-asset.sh` (FID-OPS-010).

## Rehearsal records

A rehearsal is recorded in a file named
`docs/runbooks/rehearsals/YYYY-MM-DD-<runbook>.md` holding: who ran it, the
start and end times, each step with the time it was done, the smoke-test and
watch output (they hold no secret), every failed or surprising result, the
correlation ids of any refused request during the change, and what was
changed in the runbook as a result. Never record a secret, a token or a
screenshot of one. A record without a time for every step is not a record.
