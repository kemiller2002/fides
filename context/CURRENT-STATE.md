# Fides current state

Fides is the common Echelon authentication and single sign-on (SSO) identity boundary.

## Repository status

- Praxis governs the repository; Conditor installed the Echelon tooling and
  the F# NuGet library scaffold (WI-0001, WI-0013). Since WI-0049
  (2026-11-26) the pins are echelon-current 1.43.0: Praxis 3.26.0, Ordo
  1.20.0, Dokimos 0.11.1 and Arca 0.7.1.
- Requirements, decisions and the dependency-ordered backlog are recorded
  (WI-0002): `docs/requirements/FIDES-REQUIREMENTS.md`,
  `docs/requirements/backlog-plan.md`, `research/decisions/`.
- The charter and this context are anchored on SSO (WI-0003, issue #1). A
  context gate test fails if they drift back to boilerplate.

## Observed facts

- Release 0.3.0 is published (2026-12-03): `v0.3.0` from `c15e9c0` by
  release run 47077943600. Its release evidence (WI-0060) is recorded in
  `docs/runbooks/rehearsals/2026-12-03-release-evidence.md`: the gate passed,
  the CycloneDX 6.3.2 SBOM was published, and every asset verified, so
  FID-OPS-009 is verified. FID-OPS-010 still needs Conditor installing the
  genuine package and refusing a tampered one, which needs an owner-approved
  `echelon-current` set selecting Fides 0.3.0; WI-0060 is blocked on that.
- The pure core has its provider model and GitHub App provider (WI-0006)
  and the exchange core and host-neutral service (WI-0007). All 30 exchange
  acceptance scenarios pass against the core.
- The AWS Lambda adapter (WI-0008) is code, tests and a CloudFormation
  template only: nothing is deployed. `docs/hosting/AWS.md` lists what the
  operator must provide. Its tests run the function in process over real
  HTTP against simulated GitHub, and run the built `bootstrap` against an
  emulated Lambda Runtime API.
- The acceptance scenarios (WI-0005) and the GitHub simulator live in
  `tests/Fides.Tests/Acceptance`.
- The user decided: GitHub only, through a GitHub App with expiring
  user-to-server tokens (DF-FIDES-2026-0003); a stateless exchange with no
  session service (DF-FIDES-2026-0004); AWS Lambda first, with account,
  region and domain as operator configuration and no deployment from here
  (DF-FIDES-2026-0005); interim distribution as attested GitHub release
  assets plus a registry entry (DF-FIDES-2026-0006).
- Arca's token-provider port was released in EchelonFoundry.Arca.Core 0.1.0
  and is unchanged through 0.7.0, which Fides now builds against.
  The Fides client mirrors it case for case (DF-FIDES-2026-0008), and
  `EchelonFoundry.Fides.Arca` (WI-0016) bridges the two, with Arca.Core
  installed by Conditor into `vendor/nuget` from echelon-current 1.5.0.
- The WebAssembly client (WI-0009) runs every callback and session acceptance
  scenario, and its full flow runs inside the trimmed browser-wasm runtime
  under Node in CI (`scripts/verify-wasm.sh`).
- The exchange host classifies unexpected failures through Aegis
  (`EchelonFoundry.Aegis.Core` 2.0.2 from nuget.org, WI-0014, WI-0046, WI-0047,
  DF-FIDES-2026-0009). Correction: an earlier entry here said Aegis was
  unpublished; that check had queried a package id that does not exist.
  Aegis 2.0.2 needs FSharp.Core 10.1.400, so building needs .NET SDK 10.0.400
  or later (`global.json`).

- The hosting-adapter conformance suite (WI-0010) runs every exchange
  scenario and 12 extra HTTP cases through an adapter and requires the
  core's exact status, body and headers; the AWS adapter conforms.

- Release 0.1.0 (WI-0012) ships EchelonFoundry.Fides, .Fides.Client and
  .Fides.Hosting plus the AWS Lambda package as Sigstore-attested GitHub
  release assets; nuget.org publication is dormant until `NUGET_USER` is set.
  echelon-registry records it (`releases/fides/0.1.0.release.json`) and
  offers `fides` as an optional project binding in `echelon-current` 1.5.0
  (WI-0018); Conditor installs it into a consumer's verified local feed.
- Release 0.2.0 (WI-0020) adds EchelonFoundry.Fides.Arca and the Aegis
  binding; it is published, attested and recorded in echelon-registry
  (echelon-current 1.7.0, kemiller2002/echelon-registry#48, WI-0021).

- Requirements baseline 0.3.0 (WI-0022, 2026-11-09): 130 requirements with
  acceptance criteria, positive and negative tests and verification levels;
  44 verified, 16 implemented but unverified, 51 missing, 12 blocked,
  7 deferred (after the owner accepted DF-FIDES-2026-0010..0015 on
  2026-11-09, WI-0023). `RequirementsCatalogueTests` enforces the record structure,
  status honesty (no live property claimed from simulation) and the
  generated traceability matrix. Eight violations of the new requirements
  were found in the current code (READINESS-AND-GAP-REPORT.md section 3),
  and the owner accepted the six decisions it proposed
  (DF-FIDES-2026-0010..0015) on 2026-11-09.
- Client correctness (WI-0024, 2026-11-29): token expiry is evaluated on the
  browser's clock from lifetimes the exchange now sends (protocol 1.3.0,
  additive); a reported `401` refreshes once before revoking; an outage keeps
  the session without handing out a rejected or expired token; a failed
  re-sign-in keeps a live session. FID-REL-006, FID-REL-007, FID-REL-010,
  FID-SES-005, FID-SES-009, FID-IDN-004 and FID-IDN-009 are verified (unit,
  and simulated-provider where required; not live). Catalogue now: 51
  verified, 11 implemented-unverified, 50 missing, 12 blocked, 7 deferred.
- Identity model (WI-0028, 2026-11-30): `Principal` (`github:<subject>`) and
  `Identity.principal` are the only key for users, memberships and audit;
  `Identity.AuthenticatedAt` is set at `/v1/token` on the browser's clock and
  kept by refresh, with a fail-closed `Identity.authenticatedWithin`
  (protocol 2.1.0, additive). Account recovery is documented as GitHub's.
  FID-IDN-003, FID-IDN-008 and FID-IDN-010 are verified (unit and document,
  not live); FID-IDN-006 and FID-IDN-007 stay deferred until a second
  provider is approved. Catalogue now: 57 verified, 11 implemented-unverified,
  44 missing, 12 blocked, 7 deferred.
- Session lifecycle (WI-0029, 2026-11-30): `SessionPolicy` and
  `FidesClient.createWith` add a maximum lifetime (from the sign-in, not
  extended by refresh) and an idle timeout (from the last token request),
  both on the client's clock and failing closed; refresh takes a
  local-storage lease and adopts a sibling tab's newer session. FID-SES-001
  and FID-SES-002 are verified (unit); FID-SES-003 is implemented-unverified
  (unit only; the lease is best effort without compare-and-swap, real-browser
  test in WI-0054); FID-SES-010 was missing here and is done in WI-0053
  (next entry). Catalogue then: 59 verified, 12 implemented-unverified, 41
  missing, 12 blocked, 7 deferred.
- Tenant model (WI-0037, 2026-11-30): a tenant is a GitHub organization (by
  numeric id, `github-org:<id>`) and the repositories the operator configured
  for it (`tenants`); membership is GitHub's, read with the person's own token
  at every sign-in, refresh and switch, never stored or asserted by a client
  (protocol 2.2.0, additive; `POST /v1/organization`, `tenancy`, two new
  refusals). The exchange signs the active tenant context and verifies it on
  refresh; a revoked membership at refresh ends the grant, a switch to an
  organization the person is not in is denied with no repository contacted,
  and a tampered context is refused. `FidesClient.SwitchOrganization` clears
  the previous organization first and `OnOrganizationChanged` tells the
  application. FID-ORG-001, FID-ORG-002, FID-ORG-007 and FID-DATA-003 are
  verified (unit, simulated-provider); FID-ORG-003 (UI half) and
  FID-DATA-004 (live cross-tenant test) are implemented-unverified, open in
  WI-0055. Organization administration, invitations and delegation stay
  deferred (WI-0038). Redeploy the AWS template (new routes) before an
  application configures tenants. Catalogue now: 63 verified, 14
  implemented-unverified, 35 missing, 12 blocked, 7 deferred.
- Sign out everywhere (WI-0053, 2026-11-30): protocol 2.3.0, additive.
  `POST /v1/revoke-grant` revokes the person's whole GitHub App grant
  (`DELETE /applications/{client_id}/grant`), statelessly, for a grant the
  requesting application issued: a missing, unbound (even under
  `unboundGrants: accept`), malformed, tampered or other-application token
  pair is `grant_not_bound` before GitHub is called. Only GitHub's 204
  confirms; 404 and 422 are `identity_revoked`, an outage
  `provider_unavailable`. `FidesClient.SignOutEverywhere` refreshes first if
  needed, clears every store and tells tabs as `SignOut` does, then asks the
  exchange; `RevocationFailed` means not confirmed. It signs the person out of
  every application sharing the App (all of Echelon today), which the
  application must disclose; other applications learn at their next refresh.
  The simulator models whole-authorization revocation. FID-SES-010 is
  implemented-unverified (unit, simulated-provider, emulated-host); the live
  test is WI-0057. Redeploy the AWS template (new routes) before an
  application calls it. Catalogue now: 63 verified, 15 implemented-unverified,
  34 missing, 12 blocked, 7 deferred.
- Operational security (WI-0030, 2026-11-30): every response returns
  `X-Fides-Request-Id`, the same id as `correlationId` in the audit line and
  every Aegis fault (FID-OPS-004); the audit names the provider-qualified
  principal once identified and never a secret, with a scan of every
  operation's logs (FID-OPS-007); the template has an SNS topic and four
  alarms (FID-OPS-003) and an access-log format pinned to five fields
  (FID-OPS-002). Workflow actions are pinned by SHA, a vulnerability gate and a
  CycloneDX SBOM are in the release workflow, and `scripts/verify-release-asset.sh`
  refuses a tampered asset (FID-OPS-009, FID-OPS-010). `scripts/smoke-test.sh`
  and the runbooks in `docs/runbooks/` exist but nothing has run against a
  live deployment: WI-0059 (smoke test, rehearsals), WI-0060 (first release
  run, Conditor refusal), WI-0061 (threat-model review), and per-source rate
  limiting is WI-0058 (needs an edge in front of the HTTP API). Catalogue now:
  67 verified, 18 implemented-unverified, 28 missing, 11 blocked, 7 deferred.
- Pins are current with echelon-current 1.43.0 (Praxis 3.26.0, Ordo
  1.20.0, Dokimos 0.11.1, Arca 0.7.1; WI-0049); 0.11.1 is the latest Dokimos
  release. WI-0034 added the UI requirement catalogue
  (`requirements/ui-catalog.json`), its compiled verification manifest and the
  `Requirement verification` workflow (`scripts/verify-requirements.sh`).
  Dokimos reports 0% of the 7 covered FID-UX requirements verified because
  Fides has no UI: probes and markup are WI-0067, with WI-0031. The threat
  model records its re-review cadence; the owner's review is WI-0061.

- WI-0032 (authorization ownership and data authority) is done as far as the
  repository shows: the enforcement-point inventory finds every capability of
  Chrona, Summa and Signal finer than a repository advisory (WI-0068); the
  GitHub App's permission set agrees between the manifest, the guide and the
  tests but no registered App has been read (WI-0069); FID-DATA-002 waits for
  the live suite (WI-0063).

## Active work

The minimal slices (WI-0003 to WI-0010) are done, as are the release
(WI-0012), the registry record (WI-0018), the Aegis binding (WI-0014) and
the Arca bridge (WI-0016). WI-0022 established the requirements and
security baseline and captured the backlog WI-0023..WI-0035
(`docs/requirements/backlog-plan.md`). Open as well: two Conditor scaffold
defects for Conditor's owner (WI-0015, WI-0019) and the deferred Azure
adapter (WI-0011).

## Largest decision-relevant unknown

A test GitHub App: without one, no property
of real GitHub can be verified (FID-TEST-010..013). The operator's AWS
account, region and domain still block deployment.

## Baseline

The pilot measurement plan (`docs/PILOT-MEASUREMENT-PLAN.md`) compares this
Praxis-governed build against a declared lightweight workflow; Praxis
telemetry records each slice's executions.

<!-- conditor:ordo-baseline:start -->
# Current State — Conditor Baseline

This is the initial greenfield baseline. It records what Conditor can prove before application implementation begins.

## Established facts

- The declared Echelon capabilities were planned and installed through their supported lifecycle contracts.
- Accepted requirement artifacts were materialized from immutable sources declared by `conditor.json`.
- Canonical execution contract: `none declared`.
- The generated `src/Fides/Library.fs` value is a scaffold placeholder, not a claim that the application domain has been modeled.

## Accepted requirement artifacts

- none declared

## Unknowns

- Application domain concepts have not yet been derived.
- Important legal state and illegal states have not yet been identified.
- Legal transitions, invariants, guards, capabilities, and effect obligations have not yet been established.
- Semantic feature boundaries and ownership are not yet known.

## Obligations before implementation expands

1. Read the canonical execution contract and its normative references.
2. Identify the smallest domain concepts and legal state required by the first meaningful vertical behavior.
3. Establish legal transitions, invariants, guards, capabilities, and explicit effects required by that behavior.
4. Update `SDE-MAP.md` and create feature manifests only when real semantic ownership is known.
5. Preserve unknowns explicitly rather than converting missing knowledge into assumptions.

## Next action

Execute the initial Praxis mission using the accepted governing inputs and establish the first evidence-backed Ordo semantic slice.
<!-- conditor:ordo-baseline:end -->
