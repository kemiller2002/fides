---
id: FIDES-RUNBOOK-PROVIDER-INCIDENT
title: Runbook: a provider-side incident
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
      at: 2026-11-30T10:22:05Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Operator runbooks (WI-0030, FID-OPS-012)"
---

# Runbook: a provider-side incident

The provider is GitHub. Fides holds no session state, so a GitHub incident
means sign-in, refresh and revocation fail or misbehave; nothing Fides stores
is at risk. The exchange classifies the cases (FID-EXC-004):

| What the exchange answers | Meaning | Operator signal |
|---|---|---|
| `provider_unavailable` (503) | GitHub unreachable, timed out or failing | `ProviderUnavailable` alarm: five or more within five minutes |
| `provider_contract_violation` (502) | GitHub answered in a way Fides does not accept (for example a token without an expiry) | `ProviderContractViolation` alarm, immediately |
| `configuration_unavailable` (500) | The client secret is unreadable or GitHub rejected it | `ConfigurationUnavailable` alarm, immediately |

## Detection signal

The alarms above, GitHub's status page, a burst of 5xx in the access log
(`status` and `routeKey` only; it records no more, FID-OPS-002), or a person
reporting a support reference (the correlation id, FID-OPS-004).

## Containment

1. **Confirm it is GitHub, not you.** Check GitHub's status. Look up the
   correlation id from a report in the function log group: the audit line and
   the Aegis fault share it.
2. **`provider_unavailable`:** nothing to change. People retry; applications
   show their sign-in-unavailable state. Do not add retry loops or raise
   throttles: the stage throttle bounds the load that reaches GitHub
   (FID-OPS-005). Existing sessions keep working until their access token
   expires (8 h); refresh fails until GitHub recovers.
3. **`provider_contract_violation`:** GitHub's behaviour changed (or the App
   is misconfigured, for example "Expire user authorization tokens" turned
   off). Check the App's settings against docs/hosting/AWS.md first. If the
   App is right, stop: do not loosen the exchange to accept the new shape;
   capture correlation ids, open a work item, and add a failing provider
   contract test before any fix (FID-TEST-010).
4. **`configuration_unavailable` with no deployment:** read the function log
   group for the Aegis fault; the secret may have been rotated, deleted or
   the App suspended. If you did not do it, treat it as
   [client-secret-compromise.md](client-secret-compromise.md).
5. **GitHub itself compromised or the App suspended or deleted:** the App
   must be recreated (`scripts/deploy-aws.sh init`) and every person signs in
   again.

## Recovery and evidence

When the alarm clears, run `scripts/smoke-test.sh` and one live sign-in.
Record start and end times, the alarm history, and whether any person-visible
behaviour was wrong beyond sign-in being unavailable.

## Relies on

FID-OPS-003 (alarms), FID-EXC-004 (typed provider failures), FID-OPS-004
(correlation ids), FID-OPS-005 (throttling), FID-OPS-002 (the access log
holds nothing but route and status).
