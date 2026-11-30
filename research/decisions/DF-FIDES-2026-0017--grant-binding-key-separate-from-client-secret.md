---
id: DF-FIDES-2026-0017
title: Grant bindings are signed with an operator-held binding key, separate from the provider client secret, with a current-and-previous rotation overlap and no client-secret fallback
status: accepted
version: 1.0.0
created: 2026-11-30
updated: 2026-11-30
owners:
  - fides
review_cycle: on-trigger
supersedes: []
superseded_by: []
related_documents:
  - research/decisions/DF-FIDES-2026-0012--stateless-exchange-replay-and-revocation-limits.md
  - docs/architecture/EXCHANGE-PROTOCOL.md
  - docs/requirements/FIDES-REQUIREMENTS.md
  - docs/runbooks/client-secret-rotation.md
tags: [security, rotation, grant-binding, secrets]
provenance:
  contributions: {}
  contributions:
    EXE-20261130T185440953Z-7b097dff:
      operations: [created]
      at: 2026-11-30T18:56:53Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Binding key separate from the client secret (WI-0051)"
    EXE-20261130T193430196Z-a8b22d43:
      operations: [modified]
      at: 2026-11-30T19:35:22Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Tenant proofs under the binding key (WI-0062)"
---

# DF-FIDES-2026-0017 — The binding key is its own secret

- **Date:** 2026-11-30
- **Status:** accepted (agent decision under WI-0051, reversible; owner review
  welcome, none required to merge).
- **Work item:** WI-0051. Requirements: FID-AUZ-009, FID-OPS-014.

## Context

`GrantBinding` (DF-FIDES-2026-0012, FID-AUZ-009) wraps the provider refresh
token in two HMAC tags so that the exchange can tell, statelessly, which
application a grant was issued through. Until protocol 2.3 the HMAC key was
derived from the provider client secret and client id. FID-OPS-014 requires
client-secret rotation without downtime, and GitHub Apps can hold a second
client secret, but the coupling meant that the moment the exchange read the
new secret every outstanding refresh token failed verification
(`refresh_rejected`) and every person had to sign in again, with a window of up
to five minutes in which old and new functions disagreed (the secret cache).
The rotation runbook recorded this as WI-0051.

## Decision

1. **A dedicated binding key.** The tags are keyed from an operator secret that
   has nothing to do with GitHub: `HMAC-SHA256(bindingKey,
   "fides-grant-binding-v2\n" + clientId)`, then over the purpose, the
   application id and the token as before. The client id stays in the
   derivation so a token made for one provider client still never verifies for
   another (DF-FIDES-2026-0016). Rotating the client secret no longer touches
   a binding.
2. **Current and previous.** The secret holds
   `{"current": "...", "previous": "..."}` (`previous` optional; each key at
   least 32 characters). A tag is always made with `current`. A tag verifies
   under `current` or `previous`. Dropping `previous` ends every binding made
   under it. Verification tries every accepted key without short-circuiting.
3. **One secret, one reference.** The configuration names it with a required
   top-level `bindingKey` (a Secrets Manager ARN, the same mechanism as
   `clientSecret`, read through the same five-minute cache). A configuration
   without it is refused at parse time, and a store that is unreadable or holds
   an unusable document is `configuration_unavailable`: the exchange fails
   closed and never signs or verifies under a default.
4. **No fallback to the client-secret derivation.** The requirements and
   decisions do not call for a migration path, and the evidence says none is
   needed: nothing has been deployed (WI-0059 is the first deployment; the
   changelog and handoff record this), so no `fgb1` token exists in the field.
   A fallback would also keep the very coupling this decision removes (the
   client secret would stay a verification key). The generation is therefore
   marked by a new prefix, `fgb2.`, and an `fgb1.` token is refused as
   malformed (never read as a bare 1.x provider token, even under
   `unboundGrants: accept`). Should an environment turn out to hold `fgb1`
   sessions, the cost is one sign-in per person, the same as any binding
   refusal today.
5. **Protocol 2.4.0, compatible.** The refresh token was already opaque to
   clients and the request and response shapes do not change, so no client
   change is needed and a 2.3 client works unchanged; this is a minor,
   documented in `docs/architecture/EXCHANGE-PROTOCOL.md`. The deployment
   requirement is operational: the new secret must exist and the template
   parameter `BindingKeySecretArn` must be supplied before the new exchange is
   deployed.
6. **Never exposed.** The key is a `Secret<BindingKey>` (prints as
   `<redacted>`), is revealed only inside `GrantBinding`, and is covered by the
   no-secret-in-logs tests.

## Rotation procedure (the operator's)

The secret cache means functions can briefly hold different versions of the
secret, so rotate in three writes, five minutes or more apart, so that no
function ever meets a token it cannot verify: (1) `current` = old, `previous` =
new (every function can verify the new key before anyone signs with it);
(2) `current` = new, `previous` = old; (3) `current` = new, no `previous`
after the longest refresh interval the operator is willing to cut off.
`docs/runbooks/client-secret-rotation.md` carries the steps.

## Consequences

- Client-secret rotation and compromise response no longer sign anyone out.
- The binding key becomes a second operator secret to provision, rotate and
  protect; its compromise lets an attacker forge bindings (cross-application
  refresh among applications sharing a provider client), but not obtain any
  provider token, which still requires a real refresh token.
- Tenant-context proofs (`Tenancy`) were still keyed from the client secret
  here; WI-0062 moved them to the binding key with the same overlap
  (DF-FIDES-2026-0018, protocol 2.5.0).

## Rejected alternatives

- **Derive from the client secret with a fallback to the old derivation.**
  Keeps the coupling and a second verification path; no existing sessions to
  protect.
- **Two secrets (current, previous) in two ARNs.** Two template parameters, a
  conditional IAM statement, and two cache entries that can expire apart,
  against one atomic write.
- **A key per application.** Per-application separation already comes from the
  application id inside the tag; more keys, more rotation.
