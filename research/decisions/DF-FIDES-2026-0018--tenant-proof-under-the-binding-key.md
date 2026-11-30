---
id: DF-FIDES-2026-0018
title: Tenant-context proofs are made and verified with the grant-binding key, with the same current-and-previous overlap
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
  - research/decisions/DF-FIDES-2026-0017--grant-binding-key-separate-from-client-secret.md
  - research/decisions/DF-FIDES-2026-0011--organization-membership-ownership.md
  - docs/architecture/EXCHANGE-PROTOCOL.md
  - docs/requirements/FIDES-REQUIREMENTS.md
  - docs/runbooks/client-secret-rotation.md
tags: [security, rotation, tenancy, secrets]
provenance:
  contributions: {}
  contributions:
    EXE-20261130T193430196Z-a8b22d43:
      operations: [created]
      at: 2026-11-30T19:35:21Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Tenant proofs under the binding key (WI-0062)"
---

# DF-FIDES-2026-0018 - Tenant proofs use the binding key

- **Date:** 2026-11-30
- **Status:** accepted (agent decision under WI-0062, reversible; owner review welcome, none required to merge).
- **Work item:** WI-0062. Requirements: FID-DATA-003, FID-ORG-007, FID-OPS-014.

## Context

DF-FIDES-2026-0017 moved grant bindings off the provider client secret but left
the tenant-context proof (`Tenancy.sign`/`verify`, FID-DATA-003) keyed from it
(`HMAC-SHA256(clientSecret, "fides-tenant-context-v1\n" + clientId)`). The
proof is on the wire: it is `tenancy.active.proof` in every token, refresh and
switch response, and a client sends it back as `tenantContext.proof` at a
refresh. The exchange persists nothing; a client may keep it with its session.
So a client-secret rotation still voided every held proof, and a refresh that
presented one was `tenant_context_invalid` (the new token revoked), which is a
forced sign-in for tenanted applications. FID-OPS-014 forbids that.

## Decision

1. **Same key, same document, same overlap.** The proof is made with
   `BindingKeys.Current` and verifies under `Current` or `Previous`; dropping
   `Previous` ends every proof made under it. Tenancy takes the `BindingKeys`
   that `withCredentials` already reads. No second secret, no template or
   configuration change: nothing is added for an operator to provision.
2. **A purpose of its own.** The HMAC key is derived
   `HMAC-SHA256(bindingKey, "fides-tenant-context-v2\n" + clientId)`, then the
   proof is the HMAC over application, principal and organization. The
   different label means a grant-binding tag (`fides-grant-binding-v2`) made
   under the same key is never a valid tenant proof, and the reverse. The
   client id stays in the derivation, as for bindings (DF-FIDES-2026-0016).
   The client secret is no longer an input.
3. **Every accepted key is tried** without short-circuiting, as
   `GrantBinding` does, so timing does not say which key matched.
4. **Wire format and protocol: 2.5.0, compatible.** The proof was already an
   opaque base64url string; field names, shapes and lengths do not change, so
   a 2.4.0 client works unchanged (EXCHANGE-PROTOCOL.md versioning: a minor).
   A proof made by a 2.4.0 exchange (`v1`, client-secret keyed) does not verify
   after the upgrade. As in DF-FIDES-2026-0017 there is no fallback to the old
   derivation: nothing is deployed, so none exists in the field, and a
   fallback would keep the client secret as a verification key. The cost, if
   one did exist, is one refused refresh for a tenanted application, ended by
   signing in again.
5. **Rotation.** Proofs and bindings share the document, so they rotate
   together under the three writes in `docs/runbooks/client-secret-rotation.md`.
   A refresh re-proves under `current`, so a session that has refreshed since
   step 2 holds a proof that survives step 3.

## Consequences

- Client-secret rotation and compromise response no longer void tenant proofs.
- The binding key now protects two things. Its compromise lets an attacker
  forge a tenant proof as well as a grant binding, but a proof only selects
  among organizations the person is a live member of (memberships are derived
  from the provider on every refresh and switch) and the configured
  repositories; it grants no provider token.
- The client secret signs nothing in Fides any more; it is used only to talk
  to the provider.

## Rejected alternatives

- **A separate tenant-proof key.** A third secret and rotation to run, against
  one atomic write that already covers the same overlap.
- **Accept `v1` proofs signed from the client secret during a window.** Keeps
  the coupling this removes; no deployed sessions to protect.
- **The same derivation label as bindings.** One key and one label would let a
  tag of one purpose stand as the other.
