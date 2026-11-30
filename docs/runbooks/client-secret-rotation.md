---
id: FIDES-RUNBOOK-SECRET-ROTATION
title: Runbook: client-secret rotation and its rehearsal
status: draft
version: 0.1.0
created: 2026-11-30
updated: 2026-11-30
owners:
  - fides
related_documents:
  - docs/runbooks/README.md
  - docs/hosting/AWS.md
  - scripts/smoke-test.sh
tags: [runbook, operations, rotation]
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
    EXE-20261130T185440953Z-7b097dff:
      operations: [modified]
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
      at: 2026-11-30T19:35:23Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Tenant proofs under the binding key (WI-0062)"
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

# Runbook: client-secret rotation and its rehearsal

Rotation replaces the GitHub App client secret without taking sign-in down
(FID-OPS-014). It works because of two facts: a GitHub App can hold a second
client secret while the first is still valid, and the exchange reads its
secret from AWS Secrets Manager through a cache that expires within five
minutes (FID-OPS-001), so a change in the secret store reaches every warm
function without a deployment. Both facts are properties of systems this
repository has not run against: the first is to be confirmed on the App's
settings page, and the whole procedure is a rehearsal item until a record
exists (below).

**What people see.** New sign-ins keep working throughout, and so do existing
sessions: refresh tokens are bound to applications with the separate
grant-binding key (WI-0051, DF-FIDES-2026-0017), not with the client secret, so
a client-secret rotation leaves every binding valid and no one is refused as
`refresh_rejected` because of it. Tenant-context proofs use the same key
(WI-0062, DF-FIDES-2026-0018), so a tenanted application's held proof stays
valid too. If a person is refused during the rehearsal,
that is a finding: record it. Rotating the binding key itself is a different
procedure (below).

## Preconditions

- The AWS CLI is logged in to the deployment account; the GitHub App's settings
  page is open; `gh` is logged in.
- `scripts/smoke-test.sh` passes now (record the output). Without a passing
  baseline, you cannot tell what the rotation changed.
- The alarm topic has a subscriber (stack output `AlarmTopicArn`).

## Procedure

Times are measured from step 3. Record the wall-clock time of every step.

1. **Start the watch** in a second terminal, long enough to cover the whole
   procedure (here: 45 minutes at ten-second intervals):

   ```sh
   scripts/smoke-test.sh --url https://<exchange host> --origin https://<an application origin> \
     --repeat 270 --interval 10
   ```

   Every pass must be `ok`. The final line is `INCOMPLETE` (exit status 2)
   because a watch confirms no live sign-in; that is expected. Any `FAIL` line
   is a failed check at that time: write down the time.
2. **Baseline sign-in.** Sign in once from a registered application. Note the
   time and, from the application, the support reference (correlation id).
3. **Generate the second secret** on the App's settings page (Client secrets,
   Generate a new client secret). Do not delete the first. Copy the new value
   once; never paste it into a chat, a ticket, a shell history or a file in a
   repository.
4. **Store it** (paste, then Enter; the value is never an argument or echoed):

   ```sh
   aws secretsmanager put-secret-value --region <region> \
     --secret-id fides/<environment>/github-client-secret \
     --secret-string "$(read -rs s; printf %s "$s")"
   ```

5. **Wait at least ten minutes** (twice the five-minute cache) so every
   function, including ones that were warm and idle, has read the new value.
   The first secret is still valid at GitHub for the whole wait.
6. **Live sign-in with the new secret in use.** Sign in once. A sign-in that
   succeeds after the wait is evidence the new secret works at GitHub.
7. **Delete the first secret** on the App's settings page.
8. **Prove the exchange has stopped using it.** Within the cache lifetime of
   step 7 (and again after ten minutes) sign in once more and run the smoke
   test. If any function were still using the deleted secret, GitHub would
   reject it and the `ConfigurationUnavailable` alarm would fire; it must not.
9. **Stop the watch** and read its output for any `FAIL`.
10. **Rollback** at any point before step 7: put the old value back with step 4
    (it is still valid at GitHub) and wait ten minutes. After step 7 there is
    no rollback; generate another secret and repeat from step 3.

## What passes

- Signed in before and after, at the times noted; no `FAIL` line in the
  watch; the `ConfigurationUnavailable` alarm never fired; the deleted
  secret is gone from the settings page; no secret in any recorded output.
- FID-OPS-014's positive test: sign-in works throughout. Its negative test:
  after the old secret is deleted the exchange keeps working, which only
  happens if it stopped using the old one within the cache lifetime.

## Rotating the grant-binding key

The binding key is a separate operator secret (stack parameter
`BindingKeySecretArn`, secret `fides/<environment>/grant-binding-key`) whose
value is `{"current":"<key>","previous":"<key>"}` (`previous` optional, each key
at least 32 characters). Tags are made with `current` and verify under
`current` or `previous`. Rotate it in three writes at least ten minutes apart
(the secret cache lasts five), so no warm function ever meets a token it
cannot verify. Generate the new key without displaying it, for example
`openssl rand -base64 48`, and write the document from a file with `umask 077`,
never as a command-line argument:

1. `current` = old, `previous` = new. Every function can now verify the new
   key; nothing is signed with it yet.
2. `current` = new, `previous` = old. New bindings are made with the new key;
   sessions bound under the old key keep working.
3. `current` = new, no `previous`, once the oldest session you intend to keep
   has refreshed (a refresh re-binds under `current`). A session that has not
   refreshed since step 2 is refused as `refresh_rejected` and signs in again.
   The same holds for the tenant proof a tenanted application's client holds:
   made under the old key, it is refused as `tenant_context_invalid` at its next
   refresh; a refresh re-proves it under `current`.

If the binding key is exposed, do steps 1 to 3 with the minimum waits and
accept that people sign in again; to end every session at once, replace
`current` and leave out `previous`. A missing or unreadable secret makes every
operation `configuration_unavailable` (an alarm), never an unsigned binding.

## Rotating the refresh-cookie sealing key

The sealing key (WI-0064, wire `/v2`) is a third operator secret (stack parameter
`SealingKeySecretArn`, secret `fides/<environment>/refresh-cookie-sealing-key`)
with the same document and the same three writes as the binding key above: it
seals the refresh cookie with `current` and opens it under `current` or
`previous`; the cookie names the key that sealed it. Rotate it in three writes
at least ten minutes apart, in the same order. The difference is the third write:
a cookie still sealed under the removed key is refused as `cookie_invalid` and
the person signs in again, so wait until the oldest session you intend to keep has
refreshed (a refresh reseals under `current`). If the sealing key is exposed,
anyone who also holds a person's cookie could read the refresh token in it, so
replace `current` and leave out `previous` to end every cookie at once. A missing
or unreadable secret makes a `/v2` sign-in or refresh `configuration_unavailable`
(an alarm); `/v1` and `/v2` sessions kept in memory are not affected.

## Rehearsal record

Copy this into `docs/runbooks/rehearsals/YYYY-MM-DD-client-secret-rotation.md`
and fill every field. Commit it; it is the evidence FID-OPS-012 and
FID-OPS-014 wait for.

```text
Rehearsal: client-secret rotation
Date / operator:
Environment (production-only decision of 2026-11-10):
Exchange version:
Smoke-test baseline (time, result):
Step 2  baseline sign-in (time, support reference):
Step 3  second secret generated (time):
Step 4  value stored (time):
Step 5  wait ended (time):
Step 6  live sign-in (time, result, support reference):
Step 7  first secret deleted (time):
Step 8  sign-in and smoke test after deletion (times, results):
Watch: runs, FAIL lines (times), alarms fired:
Existing sessions: refresh_rejected observed? (expected no since WI-0051; yes is a finding)
Surprises and corrections to this runbook:
Result: PASS / FAIL
```

## Relies on

FID-OPS-001, FID-OPS-013 (smoke test), FID-OPS-014.
