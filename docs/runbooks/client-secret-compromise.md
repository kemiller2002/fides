---
id: FIDES-RUNBOOK-SECRET-COMPROMISE
title: Runbook: client-secret compromise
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
      at: 2026-11-30T10:22:03Z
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

# Runbook: client-secret compromise

The GitHub App client secret lets whoever holds it exchange codes and refresh
tokens as Fides (threat SEC-THR-115, asset A1). The exchange never stores it
and never logs it (FID-OPS-001, FID-OPS-007); it lives in one AWS Secrets
Manager secret read by one IAM role.

## Detection signal

- A person reports the secret was pasted, committed, screenshotted or sent.
- GitHub notifies the App owner of a leaked credential.
- A secret-shaped value appears in a log, a repository or a ticket.
- The `ConfigurationUnavailable` alarm fires without a deployment: GitHub
  rejecting the secret means it was changed or revoked by someone.
- An unexpected `GetSecretValue` in CloudTrail from a principal other than the
  function role.

## Containment

Treat it as compromised until shown otherwise; do not wait for proof.

1. Note the time and the correlation ids you have. Start the watch from
   [client-secret-rotation.md](client-secret-rotation.md) so any outage is seen.
2. Run the rotation procedure in
   [client-secret-rotation.md](client-secret-rotation.md) now, with one
   change: delete the old secret at GitHub as soon as the new one is live, not
   after the full soak. The old secret is the exposed one. This is
   FID-OPS-014 under pressure, which is why it is rehearsed.
3. Delete the exposed copy where you found it (history rewrites do not
   un-leak a secret; assume it was read).
4. Restrict who can read the secret: review the Secrets Manager resource
   policy and the function role (the template grants only
   `secretsmanager:GetSecretValue` on the one ARN).

## What rotation does to people

Since WI-0051 the key that binds refresh tokens to applications
(`GrantBinding`) is a separate secret, so rotating the client secret does not
sign anyone out. After a compromise that is not always what you want: a stolen
client secret alone cannot forge a binding, but if you believe the provider
refresh tokens themselves were exposed, end every session by revoking at
GitHub (revoking the App's tokens) or by replacing the binding key without a
`previous` (`docs/runbooks/client-secret-rotation.md`, "Rotating the
grant-binding key"); people then sign in again.

## Recovery and evidence

- Confirm with the smoke test and one live sign-in. Confirm the old secret is
  gone from the GitHub App settings page.
- Search the audit for `refresh` outcomes and `code_rejected` bursts since the
  time the secret may have been exposed; an attacker holding the secret could
  mint tokens only for codes or refresh tokens they also held, so a burst is a
  second incident, a leaked token class: [leaked-token-class.md](leaked-token-class.md).
- Record: exposure window, steps and times, who was told. Add a rehearsal-style
  record under `docs/runbooks/rehearsals/`.

## Relies on

FID-OPS-001 (secret by reference, five-minute cache, so rotation takes
effect), FID-OPS-003 (alarm), FID-OPS-014 (rotation without downtime),
FID-SES-010 (sign out everywhere for any person who asks).
