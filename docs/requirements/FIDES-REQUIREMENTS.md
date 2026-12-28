---
id: FIDES-REQ
title: Fides single sign-on requirements
status: draft
version: 0.3.2
created: 2026-10-08
updated: 2026-11-09
owners:
  - fides
related_documents:
  - docs/requirements/README.md
  - docs/requirements/TRACEABILITY-MATRIX.md
  - docs/requirements/VERIFICATION-PLAN.md
  - docs/requirements/ORGANIZATION-AND-TENANT-ISOLATION.md
  - docs/requirements/UI-REQUIREMENTS-AND-SCREENS.md
  - docs/requirements/READINESS-AND-GAP-REPORT.md
  - docs/requirements/backlog-plan.md
  - docs/architecture/SECURITY-ARCHITECTURE.md
  - docs/architecture/AUTHORIZATION-OWNERSHIP.md
  - docs/security/THREAT-MODEL.md
  - research/decisions/DF-FIDES-2026-0001--cloud-agnostic-exchange-aws-first.md
  - research/decisions/DF-FIDES-2026-0002--github-only-extensible-provider-model.md
  - research/decisions/DF-FIDES-2026-0003--github-app-user-to-server-tokens.md
  - research/decisions/DF-FIDES-2026-0004--stateless-exchange.md
  - research/decisions/DF-FIDES-2026-0005--deployment-is-operator-configuration.md
  - research/decisions/DF-FIDES-2026-0006--interim-distribution-attested-github-releases.md
  - research/decisions/DF-FIDES-2026-0007--what-github-proves-and-what-fides-owns.md
  - research/decisions/DF-FIDES-2026-0008--client-mirrors-arca-token-provider-port.md
  - research/decisions/DF-FIDES-2026-0009--aegis-at-the-exchange-host.md
  - research/decisions/DF-FIDES-2026-0010--authorization-ownership.md
  - research/decisions/DF-FIDES-2026-0011--organization-membership-ownership.md
  - research/decisions/DF-FIDES-2026-0012--stateless-exchange-replay-and-revocation-limits.md
  - research/decisions/DF-FIDES-2026-0013--github-backed-storage-permission-and-tenancy.md
  - research/decisions/DF-FIDES-2026-0014--service-identities.md
  - research/decisions/DF-FIDES-2026-0015--browser-token-retention.md
tags: [requirements, authentication, authorization, sso, github, oauth, security]
provenance:
  contributions:
    EXE-20261008T082246199Z-61dcdd53:
      operations: [created]
      at: 2026-10-08T08:23:19.523Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Consolidated from issue #1, user decisions of 2026-10-08 and consumer sign-in requirements"
    EXE-20261008T084302418Z-58dc4016:
      operations: [modified]
      at: 2026-10-08T08:46:19.913Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Resolve OQ-FIDES-001..003 with the user's decisions (GitHub App, stateless exchange, deployment as configuration)"
    EXE-20261109T142541284Z-a3f0d18d:
      operations: [modified]
      at: 2026-11-09T14:44:53.199Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Requirements baseline 0.3.0: record format, revised FID-TB-004/EXC-003/HOST-003/CLI-002, 101 added requirements (WI-0022)"
    EXE-20261109T154841724Z-a435eb94:
      operations: [modified]
      at: 2026-11-09T15:50:41.306Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Record the owner's acceptance of DF-FIDES-2026-0010..0015 on 2026-11-09 (WI-0023)"
    EXE-20261110T194345450Z-8d542457:
      operations: [modified]
      at: 2026-11-10T19:47:41.674Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Operator deployment script and production-only smoke-test requirement (WI-0041)"
    EXE-20261111T150817979Z-d906ff87:
      operations: [modified]
      at: 2026-11-11T15:13:11.260Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Shared Echelon GitHub App and command-line App creation (WI-0042, owner decision of 2026-11-11)"
    EXE-20261130T185440953Z-7b097dff:
      operations: [modified]
      at: 2026-11-30T18:56:55Z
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
      at: 2026-11-30T21:21:12Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Sealed HttpOnly refresh cookie, wire /v2 (WI-0064)"
    EXE-20261130T212719493Z-e379989e:
      operations: [modified]
      at: 2026-11-30T21:31:22.485Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Dokimos requirement verification and Praxis requirement catalogue (WI-0034)"
    EXE-20261130T213639261Z-b53bfbe9:
      operations: [modified]
      at: 2026-11-30T21:45:51.006Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Authorization ownership and data authority review (WI-0032)"
    EXE-20261203T092554474Z-c3a5c3cc:
      operations: [modified]
      at: 2026-12-03T09:48:35Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Record the v0.3.0 release evidence (WI-0060, FID-OPS-009, FID-OPS-010)"
    EXE-20261204T202639913Z-49fbaf46:
      operations: [modified]
      at: 2026-12-04T21:12:37.221Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Fides UI on Forma and Limen (WI-0031)"
    EXE-20261222T162529379Z-f06412c2:
      operations: [modified]
      at: 2026-12-22T17:04:57.000Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
---

# Fides single sign-on requirements

Fides is the single sign-on (SSO) application that every Echelon application
shares. This is the canonical requirements catalogue. Version 0.3.0
(WI-0022) keeps every requirement of 0.2.0 under its original ID, revises
five of them, and adds families for identity, sessions, non-human
identities, authorization, data-layer security, multiple organizations,
application integration and user experience, operational security, and
reliability.

Keywords follow RFC 2119. Read [`README.md`](README.md) for the index and
how to change this file.

## How to read a requirement

Every requirement is a record: `**FID-FAMILY-NNN**` and its normative
statement, then these fields. `tests/Fides.Tests/RequirementsCatalogueTests.fs`
fails the build if a field is missing or a value is not allowed, and checks
the status against the repository:

| Field | Meaning |
|---|---|
| Priority | `P0` blocks the next consumer or is security-critical; `P1` needed before more than one consumer relies on Fides in production; `P2` should; `P3` future capability |
| Owner | The component that holds the enforcement point. An owner outside Fides means Fides does not enforce it and must not claim to |
| Status | `implemented-verified` (a test carries `[<Trait("Verifies", ID)>]` at every required level), `implemented-unverified`, `missing`, `blocked` (waits on a decision or an external party), `deferred` |
| Change | `retained`, `revised` or `added` in 0.3.0 |
| Source | Where the requirement comes from |
| Rationale | Why it exists |
| Depends on | Requirements it needs first |
| Acceptance | What must be true to call it done |
| Positive test | The test that shows the allowed path works |
| Negative test | The adversarial or refusal test; `n/a: reason` only where nothing can be attacked |
| Evidence | Implementation and test locations, or `none` |
| Levels achieved | `document`, `unit`, `integration`, `simulated-provider`, `emulated-host`, `browser-wasm`, `live-provider`, `manual-accessibility`, or `none` |
| Levels required | The levels at which the property must be shown before it may be called verified. A property of real GitHub needs `live-provider`; simulation never satisfies it |

A requirement that is not `implemented-verified` must be named by an open
work item (`./praxis work ready`; `docs/requirements/backlog-plan.md`).

## 1. Decisions

| ID | Decision | Record |
|---|---|---|
| FID-D-001 | Fides's server-side piece, the OAuth code-for-token exchange that holds the client secret, is cloud-agnostic: a pure core plus a thin hosting adapter. **AWS is the first target**. An Azure adapter must remain possible. | DF-FIDES-2026-0001 (accepted) |
| FID-D-002 | **GitHub is the only identity provider for now**, behind an extensible provider model. | DF-FIDES-2026-0002 (accepted) |
| FID-D-003 | **Helix keeps its own sign-in for now.** Fides's first consumers are Chrona, then Summa, then Signal. | DF-FIDES-2026-0002 (accepted) |
| FID-D-004 | Arca does not depend on Fides. Fides supplies a token provider that satisfies Arca's token-provider port (ARCA-AUTH-001). | DF-FIDES-2026-0002 (accepted) |
| FID-D-005 | Build order: the minimal slices came before Chrona's sign-in work. *Historical: the slices are complete (WI-0003..WI-0010).* | user decision 2026-10-08 |
| FID-D-006 | The GitHub provider is a **GitHub App** with expiring user-to-server tokens and refresh. | DF-FIDES-2026-0003 (accepted) |
| FID-D-007 | The exchange is **stateless**: no session service, no server-held refresh tokens. | DF-FIDES-2026-0004 (accepted) |
| FID-D-008 | The AWS account, region and domain are **operator configuration**; nothing is deployed from this work. | DF-FIDES-2026-0005 (accepted) |
| FID-D-009 | Interim distribution: **attested GitHub release assets plus an echelon-registry entry**. | DF-FIDES-2026-0006 (accepted) |
| FID-D-010 | Fides stays **authentication-only**; authorization is application-owned against a shared vocabulary; no central authorization service. | DF-FIDES-2026-0010 (accepted 2026-11-09) |
| FID-D-011 | Organization membership is **not held by Fides**; tenant boundaries map to GitHub App installations and Arca repositories. | DF-FIDES-2026-0011 (accepted 2026-11-09) |
| FID-D-012 | The stateless exchange is kept; its replay and revocation limits are stated and accepted, with the conditions that would supersede DF-FIDES-2026-0004. | DF-FIDES-2026-0012 (accepted 2026-11-09) |
| FID-D-013 | With browser-held user tokens, **GitHub repository permission is the only enforced data boundary**; one GitHub App per application data-isolation domain. | DF-FIDES-2026-0013 (accepted 2026-11-09; superseded by DF-FIDES-2026-0016) |
| FID-D-016 | **One shared Echelon GitHub App per environment** while the owner is the only user; split into one App per application before anyone else signs in. Repository permission stays the only enforced data boundary. | DF-FIDES-2026-0016 (accepted 2026-11-11) |
| FID-D-014 | Non-human identities use **GitHub App installation tokens minted in their own runtime**, never a person's token and never the browser-facing exchange. | DF-FIDES-2026-0014 (accepted 2026-11-09) |
| FID-D-015 | Memory-only retention stays the default; persistent retention of the refresh token is **restricted pending a sealed-cookie design**; applications must ship a strict CSP. | DF-FIDES-2026-0015 (accepted 2026-11-09) |

The owner accepted DF-FIDES-2026-0010..0015 on 2026-11-09 (WI-0023). Requirements that waited only on those decisions are now `missing` or `deferred`; requirements still waiting on an external party (a test GitHub App, an AWS environment, an Aegis browser sink) or on owner-approved targets remain `blocked`.

## 2. Context and identity of the repository (FID-CTX)

**FID-CTX-001** The charter MUST state Fides's purpose: the common Echelon authentication/SSO identity boundary. It starts with GitHub identity and GitHub repository access, without making GitHub the permanent architecture.

- Priority: P1
- Owner: Fides.Governance
- Status: implemented-verified
- Change: retained
- Source: issue #1
- Rationale: The scaffold's boilerplate described a different product; agents acted on it.
- Depends on: none
- Acceptance: PROJECT-CHARTER.md contains the purpose statement verbatim.
- Positive test: RepositoryContextTests: every context file states Fides's purpose.
- Negative test: RepositoryContextTests: a charter reverted to the scaffold boilerplate fails the gate.
- Evidence: PROJECT-CHARTER.md; tests/Fides.Tests/RepositoryContextTests.fs
- Levels achieved: unit
- Levels required: unit

**FID-CTX-002** `PROJECT-CHARTER.md`, `README.md`, `context/ARCHITECTURE.md`, `context/CURRENT-STATE.md`, `context/DECISIONS.md` and the work queue MUST agree on that purpose.

- Priority: P1
- Owner: Fides.Governance
- Status: implemented-verified
- Change: retained
- Source: issue #1
- Rationale: A successor reads several files; all must say the same thing.
- Depends on: FID-CTX-001
- Acceptance: Each context file contains the purpose statement and no scaffold marker.
- Positive test: RepositoryContextTests: every context file states Fides's purpose.
- Negative test: RepositoryContextTests: boilerplate in the work queue fails the gate.
- Evidence: tests/Fides.Tests/RepositoryContext.fs; tests/Fides.Tests/RepositoryContextTests.fs
- Levels achieved: unit
- Levels required: unit

**FID-CTX-003** A repository-context test MUST fail if the charter or the product identity reverts to unrelated boilerplate.

- Priority: P1
- Owner: Fides.Governance
- Status: implemented-verified
- Change: retained
- Source: issue #1
- Rationale: Drift must be caught mechanically.
- Depends on: FID-CTX-002
- Acceptance: The gate test reports each reintroduced marker.
- Positive test: RepositoryContextTests on the current repository.
- Negative test: RepositoryContextTests: a context file that keeps the purpose but reintroduces boilerplate fails.
- Evidence: tests/Fides.Tests/RepositoryContextTests.fs
- Levels achieved: unit
- Levels required: unit

## 3. Trust boundaries (FID-TB)

**FID-TB-001** Fides MUST define its users (people signing in to Echelon applications, and the applications themselves as OAuth clients) and its trust boundaries: browser application, Fides exchange service, identity provider and data repository.

- Priority: P0
- Owner: Fides.Governance
- Status: implemented-verified
- Change: retained
- Source: issue #1
- Rationale: Controls are meaningless without stated boundaries.
- Depends on: none
- Acceptance: TRUST-BOUNDARIES.md section 1 and 2; SECURITY-ARCHITECTURE.md extends them with B6-B8.
- Positive test: TrustBoundaryModelTests: a section defines each FID-TB requirement.
- Negative test: TrustBoundaryModelTests: a model missing a section is detected.
- Evidence: docs/architecture/TRUST-BOUNDARIES.md; docs/architecture/SECURITY-ARCHITECTURE.md; tests/Fides.Tests/TrustBoundaryModelTests.fs
- Levels achieved: document, unit
- Levels required: document, unit

**FID-TB-002** Fides MUST define token and session ownership: who holds the provider access token, where it lives, for how long, and who may read it. The client secret MUST only ever exist in the server-side exchange.

- Priority: P0
- Owner: Fides.Governance
- Status: implemented-verified
- Change: retained
- Source: issue #1; SUM0-004, SUM3-023, CHX-023
- Rationale: Token custody is the core security property of an SSO boundary.
- Depends on: FID-TB-001
- Acceptance: The ownership table names every material; the secret appears only in the exchange.
- Positive test: TrustBoundaryModelTests: the model names every material that crosses a boundary.
- Negative test: SecretsTests and FunctionTests leak scans find no secret outside the exchange.
- Evidence: docs/architecture/TRUST-BOUNDARIES.md section 3; tests/Fides.Tests/SecretsTests.fs
- Levels achieved: document, unit
- Levels required: document, unit

**FID-TB-003** Fides MUST define callback and redirect behaviour. Redirect URIs MUST be registered per application and matched exactly; an unregistered or modified callback MUST be refused.

- Priority: P0
- Owner: Fides.Core
- Status: implemented-verified
- Change: retained
- Source: issue #1
- Rationale: Callback substitution delivers codes to attackers (SEC-THR-103).
- Depends on: FID-TB-001
- Acceptance: Ordinal equality, no normalisation; refusal before any provider call.
- Positive test: ExchangeSecurityTests: redirect URIs are allow-listed by exact ordinal equality (allowed cases).
- Negative test: ExchangeSecurityTests (trailing slash, case, query, prefix variants); acceptance `wrong-callback`.
- Evidence: src/Fides/Exchange.fs; src/Fides/Configuration.fs; tests/Fides.Tests/ExchangeSecurityTests.fs; tests/Fides.Tests/ConfigurationTests.fs
- Levels achieved: document, unit, simulated-provider
- Levels required: unit, simulated-provider

**FID-TB-004** Fides MUST define the relationship between sign-in and authorization. Authentication establishes who the user is. GitHub's repository permissions decide what the token can reach. Each application's own capability model decides what the user may do in it, under the ownership rules of FID-AUZ-001..003.

- Priority: P0
- Owner: Fides.Governance
- Status: implemented-verified
- Change: revised
- Source: issue #1; CHX-022, CHX-030, SUM0-003, SUM0-022; ARCA-AUTH-005
- Rationale: Revised to point at the authorization family and the ownership proposal; the definition itself is unchanged.
- Depends on: FID-TB-001
- Acceptance: TRUST-BOUNDARIES.md section 5 and AUTHORIZATION-OWNERSHIP.md state the three layers and their owners.
- Positive test: TrustBoundaryModelTests: a section defines FID-TB-004; acceptance `repository-access-denied`.
- Negative test: ExchangeAcceptanceTests `repository-access-denied` (the token is revoked and not returned).
- Evidence: docs/architecture/TRUST-BOUNDARIES.md section 5; docs/architecture/AUTHORIZATION-OWNERSHIP.md
- Levels achieved: document, unit, simulated-provider
- Levels required: document, unit

**FID-TB-005** Fides MUST define logout and revocation: sign-out clears the token in every client store, and revoked or expired tokens are reported to applications as typed states.

- Priority: P0
- Owner: Fides.Client
- Status: implemented-verified
- Change: retained
- Source: issue #1; SIG ADM-056, SIG ADM-072
- Rationale: Sign-out must not leave usable tokens in the browser.
- Depends on: FID-TB-002
- Acceptance: Sign-out clears memory, session and local stores before the network call; states are typed.
- Positive test: ClientAcceptanceTests `sign-out-clears`.
- Negative test: ClientTests: sign-out clears locally even when revocation fails, and says so.
- Evidence: src/Fides.Client/FidesClient.fs; tests/Fides.Tests/ClientTests.fs; tests/Fides.Tests/Acceptance/ClientAcceptanceTests.fs
- Levels achieved: document, unit, simulated-provider
- Levels required: unit, simulated-provider

**FID-TB-006** A decision record MUST state what GitHub authentication proves (control of a GitHub account and the token's granted reach) and what Fides must own itself (session, client registration, redirect policy, revocation propagation).

- Priority: P0
- Owner: Fides.Governance
- Status: implemented-verified
- Change: retained
- Source: issue #1
- Rationale: Trusting the provider for what it does not prove is a defect.
- Depends on: FID-TB-001
- Acceptance: DF-FIDES-2026-0007 is accepted and states both sides.
- Positive test: TrustBoundaryModelTests: the GitHub-proves decision is accepted and states both sides.
- Negative test: ExchangeAcceptanceTests `wrong-callback`: a callback GitHub's shared App callback list would accept is still refused by Fides's own per-application redirect policy, the clearest case of something GitHub does not prove.
- Evidence: research/decisions/DF-FIDES-2026-0007--what-github-proves-and-what-fides-owns.md
- Levels achieved: document, unit
- Levels required: document

## 4. Provider model (FID-PRV)

**FID-PRV-001** Fides MUST model identity providers behind a provider interface covering authorization URL construction, code exchange, identity resolution and revocation, with each provider's capabilities and its "proves" statement declared explicitly.

- Priority: P1
- Owner: Fides.Core
- Status: implemented-verified
- Change: retained
- Source: FID-D-002
- Rationale: A second provider must be a Fides-only change.
- Depends on: FID-TB-006
- Acceptance: IdentityProvider declares capabilities and proves text.
- Positive test: ProviderTests: the GitHub provider declares its capabilities and what it proves.
- Negative test: ProviderCatalogTests: an unconfigured provider is absent, not defaulted.
- Evidence: src/Fides/Provider.fs; tests/Fides.Tests/ProviderTests.fs
- Levels achieved: unit
- Levels required: unit

**FID-PRV-002** GitHub MUST be the only provider implemented for now, as a GitHub App issuing expiring user-to-server tokens with refresh tokens. A token response without expiry MUST be a provider contract violation.

- Priority: P0
- Owner: Fides.Core
- Status: implemented-verified
- Change: retained
- Source: FID-D-002, FID-D-006; SIG ADM-004
- Rationale: Non-expiring tokens make theft permanent.
- Depends on: FID-PRV-001
- Acceptance: Fides parses 8-hour and 6-month lifetimes and refuses responses without them. GitHub's real lifetimes are confirmed live under FID-TEST-010.
- Positive test: ProviderTests: a GitHub App code exchange yields an 8-hour access token and a 6-month refresh token.
- Negative test: ProviderTests: token responses are interpreted into typed refusals (missing expiry).
- Evidence: src/Fides/GitHub.fs; tests/Fides.Tests/ProviderTests.fs
- Levels achieved: unit, simulated-provider
- Levels required: unit, simulated-provider

**FID-PRV-003** The resolved identity MUST come from the provider (GitHub `GET /user` for the token), never from a typed username.

- Priority: P0
- Owner: Fides.Core
- Status: implemented-verified
- Change: retained
- Source: CHX-022, SUM0-003; ARCA-AUTH-003
- Rationale: A typed username is an assertion, not an identity.
- Depends on: FID-PRV-001
- Acceptance: Identity is read only from the provider response for the issued token.
- Positive test: ProviderTests: the identity comes from GitHub's user endpoint for the token.
- Negative test: ExchangeAcceptanceTests `revoked-identity` (identity refusal yields no session).
- Evidence: src/Fides/GitHub.fs; tests/Fides.Tests/ProviderTests.fs; tests/Fides.Tests/ClientEndToEndTests.fs
- Levels achieved: unit, simulated-provider, browser-wasm
- Levels required: unit, simulated-provider

**FID-PRV-004** Adding a second provider MUST NOT require changes to consuming applications beyond configuration.

- Priority: P2
- Owner: Fides.Core
- Status: implemented-verified
- Change: retained
- Source: FID-D-002
- Rationale: Applications should not be rewritten for a provider.
- Depends on: FID-PRV-001
- Acceptance: The client chooses its provider by id from configuration.
- Positive test: ProviderCatalogTests: switching provider is a configuration change.
- Negative test: ProviderCatalogTests: an unconfigured provider is absent, not defaulted; ClientTests: an unconfigured provider cannot start a sign-in.
- Evidence: src/Fides/Provider.fs; tests/Fides.Tests/ProviderCatalogTests.fs
- Levels achieved: unit
- Levels required: unit

## 5. Code-for-token exchange (FID-EXC)

**FID-EXC-001** The exchange MUST use the OAuth 2.0 authorization-code flow with PKCE (S256) and a single-use `state`. The pure core MUST validate state (client), verifier, redirect URI, origin and client registration before any provider call.

- Priority: P0
- Owner: Fides.Core
- Status: implemented-verified
- Change: retained
- Source: issue #1 (invalid state, replay, wrong callback); RFC 7636; RFC 9700
- Rationale: Login CSRF and code injection (SEC-THR-101, SEC-THR-102).
- Depends on: FID-TB-003
- Acceptance: Every refusal that does not need the provider happens with no provider call.
- Positive test: ClientTests: sign-in sends the person to GitHub with a fresh state and an S256 challenge.
- Negative test: ClientAcceptanceTests `invalid-state`, `missing-state`, `unsolicited-callback`, `expired-state`; PkceTests.
- Evidence: src/Fides/Exchange.fs; src/Fides/Pkce.fs; src/Fides.Client/SignIn.fs; tests/Fides.Tests/PkceTests.fs; tests/Fides.Tests/ExchangeSecurityTests.fs
- Levels achieved: unit, simulated-provider, browser-wasm
- Levels required: unit, simulated-provider

**FID-EXC-002** The exchange core MUST be pure F#: request, configuration and provider responses in as data; a response or a typed refusal out. Every effect (HTTP, secret retrieval, clock, randomness) MUST be an explicit effect request.

- Priority: P1
- Owner: Fides.Core
- Status: implemented-verified
- Change: retained
- Source: FID-D-001; functional-style preference
- Rationale: A pure core is testable without a cloud and portable across hosts.
- Depends on: none
- Acceptance: The core references no cloud SDK and performs no I/O.
- Positive test: CoreBoundaryTests: the core's references are the base library, FSharp.Core and System.Text.Json.
- Negative test: CoreBoundaryTests: the core references no cloud SDK, HTTP client or file system.
- Evidence: src/Fides/Effect.fs; tests/Fides.Tests/CoreBoundaryTests.fs
- Levels achieved: unit
- Levels required: unit

**FID-EXC-003** Replayed codes and states MUST be refused. State replay is refused by the client; code replay is refused by the provider and reported as `code_rejected`.

- Priority: P0
- Owner: Fides.Core
- Status: implemented-verified
- Change: revised
- Source: issue #1
- Rationale: Revised to say which party enforces which replay refusal. Fides's handling is verified against the simulator; GitHub's own single-use enforcement is FID-TEST-010.
- Depends on: FID-EXC-001
- Acceptance: A second callback with the same state is `state_invalid` without an exchange call; a replayed code is `code_rejected`.
- Positive test: ClientAcceptanceTests `callback-succeeds`.
- Negative test: ClientAcceptanceTests `replayed-state`; ExchangeAcceptanceTests `replayed-code`.
- Evidence: src/Fides.Client/FidesClient.fs; tests/Fides.Tests/Acceptance/ClientAcceptanceTests.fs; tests/Fides.Tests/Acceptance/ExchangeAcceptanceTests.fs
- Levels achieved: unit, simulated-provider
- Levels required: unit, simulated-provider

**FID-EXC-004** A provider outage MUST produce a typed, user-presentable failure and never a partial session.

- Priority: P0
- Owner: Fides.Core
- Status: implemented-verified
- Change: retained
- Source: issue #1
- Rationale: A partial session can grant access without identity.
- Depends on: FID-EXC-001
- Acceptance: Outage at any step yields `provider_unavailable` and any issued token is revoked.
- Positive test: ExchangeAcceptanceTests on a healthy provider.
- Negative test: ExchangeAcceptanceTests `provider-outage`; ClientAcceptanceTests `callback-provider-outage`; FunctionTests.
- Evidence: src/Fides/Exchange.fs; tests/Fides.Tests/Acceptance/ExchangeAcceptanceTests.fs; tests/Fides.Hosting.Aws.Tests/FunctionTests.fs
- Levels achieved: unit, simulated-provider, emulated-host
- Levels required: unit, simulated-provider

**FID-EXC-005** Tokens, codes, client secrets and PKCE verifiers MUST NOT appear in logs, telemetry, errors, URLs after the callback, or stored application data. Unexpected failures MUST be classified through Aegis.

- Priority: P0
- Owner: Fides.Hosting
- Status: implemented-verified
- Change: retained
- Source: CHX-023, SUM0-004, SIG ADM-071; Aegis
- Rationale: Logs and errors are the most common credential leak (SEC-THR-113).
- Depends on: FID-TB-002
- Acceptance: Leak scans over every response, audit line and Aegis event find no fixture secret.
- Positive test: DiagnosticsTests: a successful sign-in and an ordinary refusal report nothing to Aegis.
- Negative test: DiagnosticsTests: an exception escaping the exchange is an Aegis fault and an internal_error that discloses nothing; ExchangeSecurityTests: every refusal body is exactly the code.
- Evidence: src/Fides/Secrets.fs; src/Fides.Hosting/Diagnostics.fs; tests/Fides.Hosting.Aws.Tests/DiagnosticsTests.fs; tests/Fides.Tests/SecretsTests.fs
- Levels achieved: unit, simulated-provider, emulated-host
- Levels required: unit, emulated-host

## 6. Hosting (FID-HOST)

**FID-HOST-001** The exchange MUST be deployable through a thin hosting adapter that translates the host's request and response shapes into the pure core's types and back. The core MUST NOT reference any cloud SDK.

- Priority: P1
- Owner: Fides.Hosting
- Status: implemented-verified
- Change: retained
- Source: FID-D-001
- Rationale: Portability and testability.
- Depends on: FID-EXC-002
- Acceptance: Translation round-trips; the core has no cloud reference.
- Positive test: TranslationTests.
- Negative test: CoreBoundaryTests: the core references no cloud SDK, HTTP client or file system.
- Evidence: src/Fides/Service.fs; src/Fides.Hosting.Aws/Translation.fs; tests/Fides.Hosting.Aws.Tests/TranslationTests.fs
- Levels achieved: unit
- Levels required: unit

**FID-HOST-002** The first adapter MUST target AWS: Lambda behind API Gateway (HTTP API), with the client secret in AWS Secrets Manager or SSM Parameter Store, read at runtime.

- Priority: P1
- Owner: Fides.Hosting.Aws
- Status: implemented-verified
- Change: retained
- Source: FID-D-001
- Rationale: The operator's first cloud.
- Depends on: FID-HOST-001
- Acceptance: The built bootstrap runs against an emulated Lambda Runtime API and reads the secret by reference.
- Positive test: RuntimeEmulationTests; SecretsTests.
- Negative test: SecretsTests: a Secrets Manager failure is unavailable and does not throw; DiagnosticsTests: an unreadable client secret is reported to Aegis as a configuration fault.
- Evidence: src/Fides.Hosting.Aws; tests/Fides.Hosting.Aws.Tests/RuntimeEmulationTests.fs; tests/Fides.Hosting.Aws.Tests/SecretsTests.fs
- Levels achieved: unit, emulated-host
- Levels required: unit, emulated-host

**FID-HOST-003** The infrastructure template MUST make deployment reproducible from the repository with separate environments (test, staging, production) and separate GitHub App registrations per environment. Verifying a real deployment is FID-OPS-013.

- Priority: P1
- Owner: Fides.Hosting.Aws
- Status: implemented-verified
- Change: revised
- Source: FID-D-001; SUM0-038
- Rationale: Revised to separate the template property (verified) from a real deployment (never performed; DF-FIDES-2026-0005).
- Depends on: FID-HOST-002
- Acceptance: Every environment-specific value is a template parameter; no secret or account is hard-coded.
- Positive test: TemplateTests: one stack serves one named environment with its own GitHub App.
- Negative test: TemplateTests: the template hard-codes no account, region, ARN or secret.
- Evidence: infrastructure/aws/fides-exchange.template.json; tests/Fides.Hosting.Aws.Tests/TemplateTests.fs
- Levels achieved: unit
- Levels required: unit

**FID-HOST-004** An Azure adapter MUST remain possible without touching the core. A shared adapter conformance suite proves that adapters behave identically. Building the Azure adapter is deferred.

- Priority: P3
- Owner: Fides.Hosting
- Status: implemented-verified
- Change: retained
- Source: FID-D-001
- Rationale: Second cloud without a rewrite.
- Depends on: FID-HOST-001
- Acceptance: The conformance suite runs against any adapter; the AWS adapter passes. (The Azure adapter itself is WI-0011.)
- Positive test: ConformanceTests (AWS adapter).
- Negative test: ConformanceSuiteTests: an adapter that drops CORS headers does not conform.
- Evidence: tests/Fides.Acceptance/Conformance.fs; tests/Fides.Hosting.Aws.Tests/ConformanceTests.fs
- Levels achieved: unit, emulated-host
- Levels required: unit

**FID-HOST-005** CORS MUST allow exactly the registered application origins, never `*`, never credentials.

- Priority: P0
- Owner: Fides.Core
- Status: implemented-verified
- Change: retained
- Source: FID-TB-003
- Rationale: Browsers must not let other sites call the exchange with a victim's material. CORS is not authentication (FID-OPS-005).
- Depends on: FID-TB-003
- Acceptance: Registered origin echoed; unregistered origin gets no CORS headers and `origin_not_allowed`.
- Positive test: ExchangeSecurityTests: a preflight from a registered origin gets that origin back.
- Negative test: ExchangeSecurityTests: another application's origin gets neither the token nor CORS headers.
- Evidence: src/Fides/Service.fs; tests/Fides.Tests/ExchangeSecurityTests.fs; tests/Fides.Hosting.Aws.Tests/FunctionTests.fs
- Levels achieved: unit, simulated-provider, emulated-host
- Levels required: unit, emulated-host

## 7. Client library for applications (FID-CLI)

**FID-CLI-001** Fides MUST ship a client library usable from Limen/Forma F# WASM applications. The library starts sign-in, completes the callback, holds the session and exposes a token provider that satisfies Arca's token-provider port, without Arca referencing Fides.

- Priority: P0
- Owner: Fides.Client
- Status: implemented-verified
- Change: retained
- Source: FID-D-004; ARCA-AUTH-001
- Rationale: Every application needs the same sign-in.
- Depends on: FID-EXC-001
- Acceptance: The full flow runs in the trimmed browser-wasm runtime; the bridge maps to Arca's real types.
- Positive test: ClientEndToEndTests; ArcaBridgeTests; scripts/verify-wasm.sh.
- Negative test: ClientAcceptanceTests refusal scenarios.
- Evidence: src/Fides.Client; src/Fides.Arca/TokenBridge.fs; tests/Fides.Client.Wasm; tests/Fides.Tests/ArcaBridgeTests.fs
- Levels achieved: unit, simulated-provider, browser-wasm
- Levels required: unit, browser-wasm

**FID-CLI-002** The client MUST support explicit token-retention modes: memory-only (the default), session-scoped, and persistent only by explicit user choice with clear disclosure and a clear-token action. Whether persistent retention of the refresh token remains acceptable is decided by DF-FIDES-2026-0015 (FID-SES-008).

- Priority: P0
- Owner: Fides.Client
- Status: implemented-verified
- Change: revised
- Source: SIG ADM-071, CHX-023; LIMEN-INDEXEDDB-REQUIREMENTS
- Rationale: Revised to link the security review of the modes; behaviour unchanged.
- Depends on: FID-TB-002
- Acceptance: Memory-only writes nothing; session-scoped writes the tab store only; persistent requires consent made from a disclosure.
- Positive test: ClientTests: session-scoped retention keeps the session in this tab only.
- Negative test: ClientTests: memory-only writes the session to no browser store; persistent needs consent and sign-out clears it.
- Evidence: src/Fides.Client/Model.fs; src/Fides.Client/FidesClient.fs; tests/Fides.Tests/ClientTests.fs
- Levels achieved: unit
- Levels required: unit

**FID-CLI-003** The client MUST expose typed session states (signed out, signing in, signed in, expired, revoked, provider unavailable) and SHOULD signal changes across tabs. Applications MUST still rely on provider checks rather than on the cross-tab signal.

- Priority: P0
- Owner: Fides.Client
- Status: implemented-verified
- Change: retained
- Source: SIG ADM-056, SIG ADM-072
- Rationale: Applications and Arca must branch on states, not exceptions.
- Depends on: FID-TB-005
- Acceptance: Every state is reachable and reported; messages carry no token.
- Positive test: ClientAcceptanceTests session scenarios.
- Negative test: ClientTests: cross-tab messages never carry a token; a message for another application is ignored.
- Evidence: src/Fides.Client/Model.fs; tests/Fides.Tests/ClientTests.fs; tests/Fides.Tests/Acceptance/ClientAcceptanceTests.fs
- Levels achieved: unit, simulated-provider
- Levels required: unit

**FID-CLI-004** The client MUST be published as a pinned, versioned package through the Echelon release contract.

- Priority: P1
- Owner: Fides.Release
- Status: implemented-verified
- Change: retained
- Source: shared foundations (dependency pinning)
- Rationale: Consumers pin exact versions.
- Depends on: FID-CLI-001
- Acceptance: Release 0.2.0 is attested and recorded in echelon-registry (echelon-current pins fides 0.2.0).
- Positive test: ReleaseTests: the release declares every packable project and nothing else.
- Negative test: ReleaseTests: the version is a release version (no pre-release or unpinned version).
- Evidence: .github/workflows/release.yml; release/echelon.release-input.json; tests/Fides.Tests/ReleaseTests.fs
- Levels achieved: unit
- Levels required: unit

## 8. Verification obligations (FID-TEST)

**FID-TEST-001** Executable acceptance tests MUST exist for: invalid state/nonce, replay, wrong callback, revoked identity, expired session, repository access denial and provider outage.

- Priority: P0
- Owner: Fides.Governance
- Status: implemented-verified
- Change: retained
- Source: issue #1
- Rationale: Tests written against the protocol, before the implementation.
- Depends on: FID-EXC-001
- Acceptance: AcceptanceCatalogueTests: every category has scenarios, all pass.
- Positive test: ExchangeAcceptanceTests; ClientAcceptanceTests.
- Negative test: AcceptanceCatalogueTests: every issue #1 category has an acceptance scenario; scenarios refused before the provider expect a refusal on their only step.
- Evidence: tests/Fides.Acceptance/Scenarios.fs; tests/Fides.Tests/Acceptance
- Levels achieved: unit, simulated-provider
- Levels required: simulated-provider

**FID-TEST-002** The hosting adapters MUST pass a shared adapter conformance suite.

- Priority: P1
- Owner: Fides.Hosting
- Status: implemented-verified
- Change: retained
- Source: FID-HOST-004
- Rationale: Adapters must not drift from the core.
- Depends on: FID-HOST-001
- Acceptance: Every scenario and 12 HTTP cases give the core's exact status, body and headers.
- Positive test: ConformanceTests.
- Negative test: ConformanceSuiteTests: an adapter that rewrites a status does not conform even when the scenario would pass.
- Evidence: tests/Fides.Acceptance/Conformance.fs
- Levels achieved: unit, emulated-host
- Levels required: emulated-host

**FID-TEST-003** Every requirement MUST be a record with priority, owner, status, change, source, rationale, dependencies, acceptance criteria, positive test, negative test, evidence and verification levels, and the record set MUST parse without findings.

- Priority: P0
- Owner: Fides.Governance
- Status: implemented-verified
- Change: added
- Source: WI-0022 mission phase 4
- Rationale: A requirement without acceptance criteria and tests cannot be independently verified.
- Depends on: none
- Acceptance: RequirementsCatalogueTests report no structural finding.
- Positive test: RequirementsCatalogueTests: every requirement has every field with an allowed value.
- Negative test: RequirementsCatalogueTests: a record missing a field, with an unknown status or a dangling dependency is reported.
- Evidence: tests/Fides.Tests/RequirementsCatalogue.fs; tests/Fides.Tests/RequirementsCatalogueTests.fs
- Levels achieved: unit
- Levels required: unit

**FID-TEST-004** A requirement's status MUST agree with the repository: `implemented-verified` needs a test that declares it at every required level; a requirement a test claims cannot be `missing`, `blocked` or `deferred`; every requirement that is not verified MUST be named by an open work item; a simulated test MUST NOT satisfy a `live-provider` level.

- Priority: P0
- Owner: Fides.Governance
- Status: implemented-verified
- Change: added
- Source: WI-0022 mission phases 4 and 5
- Rationale: Prevents marking incomplete requirements complete and claiming live properties from simulation.
- Depends on: FID-TEST-003
- Acceptance: RequirementsCatalogueTests report no status finding.
- Positive test: RequirementsCatalogueTests: every requirement's status agrees with the tests and open work.
- Negative test: RequirementsCatalogueTests: a simulated test does not verify a requirement that needs the live provider; claiming verification without a test is reported.
- Evidence: tests/Fides.Tests/RequirementsCatalogueTests.fs
- Levels achieved: unit
- Levels required: unit

**FID-TEST-005** The requirement-to-implementation-to-test matrix MUST be generated from this catalogue, and the build MUST fail when the committed matrix differs.

- Priority: P1
- Owner: Fides.Governance
- Status: implemented-verified
- Change: added
- Source: WI-0022 mission phase 5
- Rationale: A hand-maintained matrix drifts.
- Depends on: FID-TEST-003
- Acceptance: TRACEABILITY-MATRIX.md's generated section equals the rendering.
- Positive test: RequirementsCatalogueTests: the traceability matrix is generated from the catalogue.
- Negative test: RequirementsCatalogueTests: the matrix lists every requirement and counts every status (synthetic).
- Evidence: docs/requirements/TRACEABILITY-MATRIX.md
- Levels achieved: unit
- Levels required: unit

**FID-TEST-006** Cross-tenant tests MUST show that a principal of one tenant cannot read, write, list or learn the existence of another tenant's data through any Fides-provided path, at the real enforcement point (GitHub installation and repository permission, or a future server-side enforcement point), not through mocked UI behaviour.

- Priority: P0
- Owner: Fides.Governance
- Status: implemented-unverified
- Change: added
- Source: WI-0022 mission phase 4
- Rationale: Tenant isolation is only real where it is enforced (SEC-THR-108).
- Depends on: FID-ORG-001, FID-DATA-003
- Acceptance: A live-provider test with two installations shows refusal for every cross-tenant attempt.
- Positive test: Same principal reads its own tenant's repository.
- Negative test: Token of tenant A against tenant B's repository, through Arca and directly against the GitHub API: refused.
- Evidence: tests/Fides.Tests/Adversarial/CrossTenantTests.fs (exchange, tenant view and Arca against simulated GitHub, WI-0027); tests/Fides.Tests/Adversarial/ArcaHarness.fs (Arca's own GitHub adapter over the simulator). Not yet shown: GitHub itself refusing tenant A's token on tenant B's repository with two real installations, open in WI-0055 and WI-0063
- Levels achieved: unit, simulated-provider
- Levels required: simulated-provider, live-provider

**FID-TEST-007** Privilege-escalation tests MUST show that no principal can grant itself or another principal a role, capability, organization membership or repository reach it does not already hold, through any Fides or application path.

- Priority: P0
- Owner: Fides.Governance
- Status: implemented-unverified
- Change: added
- Source: WI-0022 mission phase 4
- Rationale: SEC-THR-110.
- Depends on: FID-AUZ-006
- Acceptance: Every assignment operation refuses a self-elevation and a cross-tenant assignment.
- Positive test: An authorized administrator assigns a role within their organization.
- Negative test: A member edits the role record in the data repository directly; a member assigns themself administrator; an administrator of org A assigns in org B.
- Evidence: tests/Fides.Tests/Adversarial/PrivilegeEscalationTests.fs (authority fields, tenant-context forgery, membership election and assignment paths against the exchange, WI-0027). Fides has no role-assignment operation (FID-AUZ-006 is missing), so the assignment cases (a member writing the administrators-only role record, self-elevation, an administrator acting in another organization) and the live level are open in WI-0063
- Levels achieved: unit, simulated-provider
- Levels required: unit, simulated-provider, live-provider

**FID-TEST-008** Malformed-input tests MUST cover the callback query and every exchange endpoint with property-based or fuzzed inputs, and MUST show that no malformed input reaches the provider or yields a token.

- Priority: P1
- Owner: Fides.Governance
- Status: implemented-verified
- Change: added
- Source: WI-0022 mission phase 4; SEC-THR-122
- Rationale: Example-based tests cover known shapes only.
- Depends on: FID-EXC-001
- Acceptance: A generator-driven test runs on every build with a fixed seed set.
- Positive test: Generated valid requests succeed against the simulator.
- Negative test: Generated malformed queries and bodies give `state_invalid` or `malformed_request` with no provider call.
- Evidence: tests/Fides.Tests/Adversarial/MalformedInputTests.fs (seeded generators from tests/Fides.Tests/Adversarial/Generators.fs over every exchange endpoint and the client callback, WI-0027); src/Fides/JsonRead.fs (half-surrogate escapes are no text: found by these tests)
- Levels achieved: unit, simulated-provider
- Levels required: unit, simulated-provider

**FID-TEST-009** Unauthorized-data-access tests MUST show that a signed-out, expired, revoked or under-permitted principal gets no data through Arca with a Fides token provider, and that Arca mutates nothing when the provider refuses.

- Priority: P0
- Owner: Fides.Governance
- Status: implemented-verified
- Change: added
- Source: WI-0022 mission phase 4; ARCA-AUTH-004
- Rationale: The data path is the asset.
- Depends on: FID-DATA-001
- Acceptance: For each TokenUnavailable case, an Arca read and write through the bridge is refused with no mutation.
- Positive test: A signed-in principal reads through Arca against the simulator.
- Negative test: NoToken, Expired, Revoked and ProviderFailed each refuse the operation.
- Evidence: tests/Fides.Tests/Adversarial/ArcaAccessTests.fs (Arca's GitHub adapter with a Fides token provider against simulated GitHub: NoToken, Expired, Revoked, ProviderFailed, rejected by GitHub, forbidden and read-only, WI-0027)
- Levels achieved: unit, simulated-provider
- Levels required: unit, simulated-provider

**FID-TEST-010** A live-provider contract suite MUST confirm against a real test GitHub App the provider assumptions Fides relies on: token lifetimes, refresh-token rotation, single-use authorization codes, PKCE enforcement, `GET /user` shape and repository-access status codes.

- Priority: P0
- Owner: Fides.Governance
- Status: blocked
- Change: added
- Source: WI-0022 mission phase 4 ("never claim a live property from simulation")
- Rationale: Every provider property above is verified only against Fides's own simulator.
- Depends on: FID-PRV-002
- Acceptance: The suite runs on demand against a test environment App and records each result as live evidence. Blocked: no test GitHub App is registered.
- Positive test: Code exchange, refresh and identity succeed live.
- Negative test: Replayed code, wrong verifier and reused refresh token are refused live.
- Evidence: none
- Levels achieved: none
- Levels required: live-provider

**FID-TEST-011** A live test MUST establish whether a used refresh token is invalidated after rotation, and the result MUST be recorded as evidence for FID-SES-006.

- Priority: P0
- Owner: Fides.Governance
- Status: blocked
- Change: added
- Source: SEC-THR-105
- Rationale: The client's single-flight design assumes single use.
- Depends on: FID-TEST-010
- Acceptance: Live evidence recorded.
- Positive test: Rotation returns a new pair.
- Negative test: The old refresh token is refused after rotation.
- Evidence: none
- Levels achieved: none
- Levels required: live-provider

**FID-TEST-012** A live test MUST establish whether revoking the access token at GitHub invalidates its refresh token, and the result MUST be recorded as evidence for FID-SES-004.

- Priority: P0
- Owner: Fides.Governance
- Status: blocked
- Change: added
- Source: SEC-THR-118
- Rationale: Sign-out may leave a usable refresh grant.
- Depends on: FID-TEST-010
- Acceptance: Live evidence recorded; FID-SES-004 updated.
- Positive test: Revocation answers 204.
- Negative test: Refresh with the paired refresh token after revocation.
- Evidence: none
- Levels achieved: none
- Levels required: live-provider

**FID-TEST-013** A live test MUST confirm that revoking the GitHub App authorization (or uninstalling the App) is reported by Fides as `revoked` on the next refresh or identity call.

- Priority: P1
- Owner: Fides.Governance
- Status: blocked
- Change: added
- Source: SEC-THR-111
- Rationale: External revocation must propagate.
- Depends on: FID-TEST-010
- Acceptance: Live evidence recorded.
- Positive test: Before revocation, refresh succeeds.
- Negative test: After revocation, refresh is `refresh_rejected` and the client state is `revoked`.
- Evidence: none
- Levels achieved: none
- Levels required: live-provider

**FID-TEST-014** Requirement coverage MUST be evaluated by Dokimos in CI: the xUnit traceability gates run inside the Dokimos-evaluated test run, and, once Fides adopts a Dokimos release with requirement verification (0.11 or later) and a Praxis requirement catalogue, UI requirements MUST be verified through `dokimos verification requirements`.

- Priority: P1
- Owner: Fides.Governance
- Status: implemented-unverified
- Change: added
- Source: WI-0022 mission phase 4; Dokimos 0.11.1 docs/requirement-verification.md
- Rationale: Fides pinned Dokimos 0.2.0, which gates build and test results only; it now pins 0.11.1 and carries a catalogue and manifest.
- Depends on: FID-TEST-004
- Acceptance: Part 1 holds (the Dokimos workflow runs `dotnet test`, whose failures it ratchets). Part 2 holds as a pipeline (the pin is 0.11.1, `requirements/ui-catalog.json` compiles to a CURRENT `requirements/ui-verification-manifest.json`, and CI runs `dokimos verification requirements` against it) but the UI requirements are not verified: Fides has no UI, so Dokimos reports 0% verified and every obligation unmet until WI-0031 builds screens and probes.
- Positive test: RequirementVerificationTests: the manifest is exactly the compilation of the catalogue, the pin has the verifier, and CI runs the check; a Dokimos run shows the catalogue tests in its TRX evidence.
- Negative test: RequirementVerificationTests: a changed catalogue or a dropped obligation is reported stale; a UI requirement claimed verified without observations is refused; a catalogue finding fails `tests.failed` and therefore the Dokimos gate.
- Evidence: .github/workflows/dokimos.yml; .github/workflows/requirement-verification.yml; scripts/verify-requirements.sh; requirements/ui-catalog.json; requirements/ui-verification-manifest.json; .dokimos/policy.json; docs/requirements/VERIFICATION-PLAN.md; tests/Fides.Tests/RequirementVerificationTests.fs
- Levels achieved: document, unit, integration
- Levels required: integration

## 9. Identity and authentication (FID-IDN)

**FID-IDN-001** A person's stable identity key MUST be the provider plus the provider's immutable numeric account id (`subject`); the GitHub `login` MUST be treated as a changeable display value and never as a key.

- Priority: P0
- Owner: Fides.Core
- Status: implemented-verified
- Change: added
- Source: DF-FIDES-2026-0007; Arca ProviderIdentity (Subject is the stable numeric id)
- Rationale: Logins can be renamed and re-registered by someone else (SEC-THR-119).
- Depends on: FID-PRV-003
- Acceptance: The identity carries `provider` and numeric `subject`; `login` is separate.
- Positive test: ProviderTests: the identity comes from GitHub's user endpoint for the token.
- Negative test: ProviderTests: a user response without id or login is a contract violation.
- Evidence: src/Fides/GitHub.fs; src/Fides/Protocol.fs; tests/Fides.Tests/ProviderTests.fs
- Levels achieved: unit, simulated-provider
- Levels required: unit, simulated-provider

**FID-IDN-002** Sign-in MUST fail closed when the provider's identity cannot be established or is incomplete: no session, and the issued token is revoked.

- Priority: P0
- Owner: Fides.Core
- Status: implemented-verified
- Change: added
- Source: WI-0022 phase 2A
- Rationale: A session without a verified identity is an unauthenticated session.
- Depends on: FID-IDN-001
- Acceptance: A missing id or login is `provider_contract_violation`; an identity refusal is `identity_revoked`; the token is revoked in both cases.
- Positive test: ProviderTests: the identity comes from GitHub's user endpoint.
- Negative test: ProviderTests: a user response without id or login is a contract violation; ExchangeAcceptanceTests `revoked-identity`.
- Evidence: src/Fides/Exchange.fs; src/Fides/GitHub.fs; tests/Fides.Tests/ProviderTests.fs
- Levels achieved: unit, simulated-provider
- Levels required: unit, simulated-provider

**FID-IDN-003** The client MUST expose a provider-qualified principal identifier (`github:<subject>`) as the only key applications use for users, memberships and audit; applications MUST NOT key data by login or display name.

- Priority: P1
- Owner: Fides.Client
- Status: implemented-verified
- Change: added
- Source: WI-0022 phase 2A (stable identities, provider identity mapping)
- Rationale: A second provider must not collide with GitHub subjects; applications need one key.
- Depends on: FID-IDN-001
- Acceptance: `Identity` exposes a `Principal` value; the client guide and the UI requirements use it.
- Positive test: Two identities with the same subject from different providers yield different principals.
- Negative test: A login rename keeps the principal; a reused login with a new subject yields a new principal.
- Evidence: src/Fides/Provider.fs (Principal, Identity.principal); src/Fides/Protocol.fs; docs/client/README.md; tests/Fides.Tests/IdentityModelTests.fs
- Levels achieved: unit
- Levels required: unit

**FID-IDN-004** A callback MUST be accepted only in the tab and for the application that started the sign-in; a callback carrying another application's or another tab's `state` MUST be refused without an exchange call.

- Priority: P0
- Owner: Fides.Client
- Status: implemented-verified
- Change: added
- Source: RFC 9700 section 4.7; SEC-THR-101
- Rationale: Pending sign-ins are keyed by application in tab session storage; no test states the cross-application case. Resolved by WI-0024 (2026-11-29).
- Depends on: FID-EXC-001
- Acceptance: A test with two client configurations in one tab shows the refusal.
- Positive test: The initiating application's callback completes.
- Negative test: Application B's callback page receives application A's code and state: `state_invalid`, no exchange call.
- Evidence: src/Fides.Client/FidesClient.fs (pendingKey); tests/Fides.Tests/ClientCorrectnessTests.fs
- Levels achieved: unit
- Levels required: unit

**FID-IDN-005** After a callback, the client MUST remove `code` and `state` from the address bar with a history replacement before anything else, whatever the outcome.

- Priority: P0
- Owner: Fides.Client
- Status: implemented-verified
- Change: added
- Source: TRUST-BOUNDARIES.md section 4; Limen docs/31-routing.md (OAuth parameters removed with replace)
- Rationale: Codes in history, bookmarks or `Referer` leak (SEC-THR-113).
- Depends on: FID-EXC-001
- Acceptance: The address is replaced with the redirect URI on every outcome.
- Positive test: ClientAcceptanceTests `callback-succeeds`.
- Negative test: ClientTests: a callback removes the code and state from the address bar even when refused.
- Evidence: src/Fides.Client/FidesClient.fs; tests/Fides.Tests/ClientTests.fs
- Levels achieved: unit
- Levels required: unit

**FID-IDN-006** Fides MUST NOT link identities from different providers to one principal automatically (for example by matching e-mail); linking, when a second provider exists, MUST require a fresh authentication with both providers in one session.

- Priority: P3
- Owner: Fides.Core
- Status: deferred
- Change: added
- Source: WI-0022 phase 2A (provider identity mapping)
- Rationale: E-mail matching enables account takeover through a provider that does not verify e-mail.
- Depends on: FID-IDN-003
- Acceptance: Deferred until a second provider is approved. Until then nothing links principals: the identity carries no e-mail and the principal is provider-qualified (FID-IDN-003; tests/Fides.Tests/IdentityModelTests.fs, not claimed as verification).
- Positive test: Linking after two fresh authentications.
- Negative test: Same e-mail, different providers, no explicit link: two principals.
- Evidence: none
- Levels achieved: none
- Levels required: unit, simulated-provider

**FID-IDN-007** Passkeys and multi-factor authentication MUST be provider capabilities: Fides MUST NOT implement its own factor while GitHub is the only provider, and a provider's declaration MUST state which assurance it proves. A first-party passkey factor (for example through Limen's `limen.credentials` pack) needs an accepted decision first.

- Priority: P3
- Owner: Fides.Core
- Status: deferred
- Change: added
- Source: WI-0022 phase 2A; Limen contract/credentials.contract.json
- Rationale: GitHub already enforces 2FA and passkeys for its accounts (DF-FIDES-2026-0007 item 1); a parallel factor needs a verifier Fides does not have.
- Depends on: FID-PRV-001
- Acceptance: Deferred.
- Positive test: A provider declaring MFA assurance exposes it to applications.
- Negative test: An application requiring MFA assurance refuses a provider that does not declare it.
- Evidence: none
- Levels achieved: none
- Levels required: unit

**FID-IDN-008** Fides MUST document that account recovery is the provider's: recovering a GitHub account restores Fides access, Fides cannot detect a recovered or taken-over account, and an application needing that assurance must require recent authentication.

- Priority: P2
- Owner: Fides.Governance
- Status: implemented-verified
- Change: added
- Source: WI-0022 phase 2A (account recovery)
- Rationale: Users and operators need to know where recovery happens.
- Depends on: FID-IDN-001
- Acceptance: The client guide and the error screens state it.
- Positive test: Document review in the UI requirements.
- Negative test: n/a: documentation obligation; the threat (SEC-THR-119) is covered by FID-IDN-001.
- Evidence: docs/client/README.md (Identity: principal, authentication time, recovery); docs/requirements/UI-REQUIREMENTS-AND-SCREENS.md (S5, S10); docs/architecture/EXCHANGE-PROTOCOL.md
- Levels achieved: document
- Levels required: document

**FID-IDN-009** A provider outage during sign-in MUST leave any existing session and its state unchanged and MUST let the person retry with a fresh `state` and verifier.

- Priority: P1
- Owner: Fides.Client
- Status: implemented-verified
- Change: added
- Source: WI-0022 phase 2A (provider unavailability)
- Rationale: The current client sets the state to `provider_unavailable` while keeping the session, which misreports a signed-in person; no test covers a signed-in person signing in again during an outage. Resolved by WI-0024 (2026-11-29).
- Depends on: FID-EXC-004
- Acceptance: A signed-in session survives a failed re-sign-in with state `signed_in`.
- Positive test: Retry after the outage completes with a new state.
- Negative test: Outage during re-sign-in of a signed-in person: state and token unchanged.
- Evidence: src/Fides.Client/FidesClient.fs (signIn, completeCallback); tests/Fides.Tests/ClientCorrectnessTests.fs; tests/Fides.Tests/ClientEndToEndTests.fs
- Levels achieved: unit, simulated-provider
- Levels required: unit, simulated-provider

**FID-IDN-010** The identity handed to applications MUST carry the authentication time, so an application can require recent authentication before a sensitive action.

- Priority: P2
- Owner: Fides.Client
- Status: implemented-verified
- Change: added
- Source: WI-0022 phase 2A (MFA and step-up as future capabilities)
- Rationale: Step-up needs a trustworthy time of the last interactive sign-in.
- Depends on: FID-IDN-003
- Acceptance: `authenticatedAt` is set at `/v1/token` and kept unchanged by refresh.
- Positive test: Sign-in records the time; refresh keeps it.
- Negative test: A refreshed session does not reset the authentication time.
- Evidence: src/Fides/Provider.fs (Identity.AuthenticatedAt, authenticatedWithin); src/Fides/Service.fs; src/Fides.Client/SignIn.fs; tests/Fides.Tests/IdentityModelTests.fs
- Levels achieved: unit
- Levels required: unit

## 10. Sessions (FID-SES)

**FID-SES-001** Each application MUST be able to set a maximum session lifetime shorter than the provider's refresh-token lifetime, after which the person must sign in again.

- Priority: P1
- Owner: Fides.Client
- Status: implemented-verified
- Change: added
- Source: WI-0022 phase 2A (session expiration)
- Rationale: A six-month refresh grant is longer than most applications should keep a session. Implemented by WI-0029 (2026-11-30): `SessionPolicy.MaxLifetime`, measured from `Identity.AuthenticatedAt` on the client's clock; a refresh never extends it, a missing or future sign-in time ends the session (fail closed), and the refresh token's own expiry still bounds it.
- Depends on: FID-IDN-010
- Acceptance: Past the configured lifetime the token provider answers `expired` and the session is cleared.
- Positive test: Within the lifetime, refresh continues.
- Negative test: Past the lifetime, refresh is not attempted and the state is `expired`.
- Evidence: src/Fides.Client/Lifecycle.fs (SessionPolicy, Lifecycle.verdict); src/Fides.Client/FidesClient.fs (createWith: token, reportUnauthorized, restore); tests/Fides.Tests/SessionLifecycleTests.fs
- Levels achieved: unit
- Levels required: unit

**FID-SES-002** An application MAY set an idle timeout; when set, a session idle beyond it MUST end as `expired`.

- Priority: P2
- Owner: Fides.Client
- Status: implemented-verified
- Change: added
- Source: WI-0022 phase 2A
- Rationale: Shared devices. Implemented by WI-0029 (2026-11-30): `SessionPolicy.IdleTimeout`, measured from the later of the last token request and the sign-in; stored retention keeps the instant in the same store, so sibling tabs of a persistent session share it. Unknown or future activity ends the session (fail closed). Nothing extra is stored when no limit is set.
- Depends on: FID-SES-001
- Acceptance: Idle time is measured from the last token request.
- Positive test: Activity within the timeout keeps the session.
- Negative test: Idle beyond the timeout ends it.
- Evidence: src/Fides.Client/Lifecycle.fs (SessionPolicy, Lifecycle.verdict); src/Fides.Client/FidesClient.fs (createWith: recordActivity, verdictFor); tests/Fides.Tests/SessionLifecycleTests.fs
- Levels achieved: unit
- Levels required: unit

**FID-SES-003** Refresh MUST be serialized across the application's tabs (for example with the Web Locks API through a Limen port), so two tabs never present the same refresh token.

- Priority: P1
- Owner: Fides.Client
- Status: implemented-unverified
- Change: added
- Source: WI-0022 phase 2G (concurrent refresh); SEC-THR-105
- Rationale: Single-flight is per tab; across tabs a refresh now takes a lease in the origin's local storage (WI-0029, 2026-11-30), then re-reads the stored session and adopts a sibling's newer one instead of calling the exchange. Browser storage has no compare-and-swap, so the lease is Fischer-style (write, settle, read back) and holds only while the settle wait exceeds a sibling's read-to-write gap; a crashed holder blocks siblings for at most the lease. The backstops stay (FID-SES-006). Memory-only tabs hold separate grants, so the lock only orders their refreshes. Only unit-verified: the browser-wasm level (two real tabs) is open in WI-0054.
- Depends on: FID-REL-004
- Acceptance: Two tabs needing a refresh at once make one exchange call.
- Positive test: Two simulated tabs, one refresh.
- Negative test: Memory-only retention in two tabs: neither tab is signed out by the other's rotation.
- Evidence: src/Fides.Client/Lifecycle.fs (RefreshLock); src/Fides.Client/FidesClient.fs (createWith: acquireLock, refreshLocked); tests/Fides.Tests/SessionLifecycleTests.fs; tests/Fides.Client.Wasm/Program.fs (single-tab flow with the lock enabled)
- Levels achieved: unit
- Levels required: unit, browser-wasm

**FID-SES-004** Sign-out MUST leave no usable grant: if revoking the access token does not invalidate its refresh token (FID-TEST-012), sign-out MUST also invalidate the refresh grant.

- Priority: P0
- Owner: Fides.Core
- Status: blocked
- Change: added
- Source: WI-0022 phase 2A (logout, revocation); SEC-THR-118
- Rationale: Today sign-out revokes only the access token; the refresh token's fate is unknown.
- Depends on: FID-TEST-012
- Acceptance: After sign-out, a refresh with the old refresh token is refused live.
- Positive test: Sign-out answers `revoked_at_provider`.
- Negative test: Refresh with the pre-sign-out refresh token after sign-out: `refresh_rejected`.
- Evidence: none
- Levels achieved: none
- Levels required: simulated-provider, live-provider

**FID-SES-005** A `401` reported by an application or Arca for the access token MUST trigger one refresh attempt before the session is declared `revoked`; only a refused refresh grant means revoked.

- Priority: P0
- Owner: Fides.Client
- Status: implemented-verified
- Change: added
- Source: WI-0022 phase 2G (clock skew, graceful recovery); SEC-THR-112
- Rationale: Violation: `ReportUnauthorized` declares the session revoked on the first 401, so clock skew or an early expiry signs the person out. Resolved by WI-0024 (2026-11-29).
- Depends on: FID-REL-006
- Acceptance: A 401 with a valid refresh grant yields a new token; a 401 with a refused grant yields `revoked`.
- Positive test: 401 then successful refresh: state `signed_in`.
- Negative test: 401 then `refresh_rejected`: state `revoked`, stores cleared, other tabs told.
- Evidence: src/Fides.Client/FidesClient.fs (reportUnauthorized); src/Fides.Client/Tokens.fs (afterUnauthorized); tests/Fides.Acceptance/Scenarios.fs (`revoked-identity-reported`, `unauthorized-refreshes`, `unauthorized-outage`); tests/Fides.Tests/ClientCorrectnessTests.fs; tests/Fides.Tests/ClientEndToEndTests.fs
- Levels achieved: unit, simulated-provider
- Levels required: unit, simulated-provider

**FID-SES-006** The client MUST never present a refresh token that has already been rotated, and on a refused refresh MUST first adopt a newer session a sibling tab stored. Whether GitHub refuses a rotated refresh token is FID-TEST-011.

- Priority: P0
- Owner: Fides.Client
- Status: implemented-unverified
- Change: added
- Source: SEC-THR-105; DF-FIDES-2026-0012
- Rationale: Fides's side is unit-tested under FID-REL-004; the provider property it depends on is not verified live.
- Depends on: FID-REL-004, FID-TEST-011
- Acceptance: Unit evidence plus live evidence of single use.
- Positive test: ClientTests: a refused refresh adopts a session another tab already rotated.
- Negative test: Live: the rotated refresh token is refused.
- Evidence: src/Fides.Client/FidesClient.fs; tests/Fides.Tests/ClientTests.fs
- Levels achieved: unit
- Levels required: unit, live-provider

**FID-SES-007** Sign-out or revocation in one tab MUST end the session in every tab of the same application, and a message for another application MUST be ignored.

- Priority: P1
- Owner: Fides.Client
- Status: implemented-verified
- Change: added
- Source: SIG ADM-072; WI-0022 phase 2G (browser-tab synchronization)
- Rationale: A session must not live on in a forgotten tab.
- Depends on: FID-CLI-003
- Acceptance: Receiving `signed_out` or `revoked` clears the tab's session.
- Positive test: ClientTests: another tab signing out signs this tab out.
- Negative test: ClientTests: a message for another application is ignored.
- Evidence: src/Fides.Client/FidesClient.fs; tests/Fides.Tests/ClientTests.fs
- Levels achieved: unit
- Levels required: unit

**FID-SES-008** Applications MUST NOT enable persistent retention by default, the client guide MUST state that persistent mode keeps a six-month refresh token readable by page script, and the next major protocol version MUST keep the refresh token out of script-readable storage (sealed HttpOnly cookie), per DF-FIDES-2026-0015. The released 0.2.0 API stays unchanged until that versioned release.

- Priority: P0
- Owner: Fides.Client
- Status: implemented-unverified
- Change: added
- Source: DF-FIDES-2026-0015; SEC-THR-106
- Rationale: A six-month refresh token in local storage turns one script injection into six months of repository access.
- Depends on: FID-CLI-002
- Acceptance: Per DF-FIDES-2026-0015 (accepted): the client guide states the risk and applications do not enable persistence by default (WI-0040); the sealed HttpOnly refresh cookie is wire `/v2`, protocol 3.0.0 (design: protocol section 7 and DF-FIDES-2026-0019, accepted on the owner's timed-out defaults; built by WI-0064). It is built and tested at the unit, simulated-provider, emulated-host and browser-wasm (the client under WebAssembly, and the cookie's attributes in a real Chromium) levels. This requirement is not verified until the live-provider check passes (WI-0066), because a requirement is not verified below a required level.
- Positive test: SealedCookieExchangeTests: a v2 sign-in returns no refresh token and sets one sealed HttpOnly Secure SameSite=Strict cookie; every refresh rotates it; CookieClientTests: a session-scoped v2 session stores no refresh token; memory-only and session-scoped modes under /v1 are unchanged.
- Negative test: CookieSealTests and SealedCookieExchangeTests: a tampered, wrong-application, wrong-name, expired or removed-key cookie is cookie_invalid and the provider is not called; a cross-site, wrong-origin or non-JSON request is refused; CookieClientTests: a stored v1 session is discarded, and a memory-only v2 session sets no cookie and does not survive a reload.
- Evidence: docs/client/README.md; docs/architecture/EXCHANGE-PROTOCOL.md; research/decisions/DF-FIDES-2026-0019--sealed-refresh-cookie-design.md; src/Fides/CookieSeal.fs; src/Fides/Service.fs; src/Fides.Client/FidesClient.fs; tests/Fides.Tests/CookieSealTests.fs; tests/Fides.Tests/SealedCookieExchangeTests.fs; tests/Fides.Tests/CookieClientTests.fs; tests/Fides.Hosting.Aws.Tests/FunctionTests.fs; tests/Fides.Hosting.Aws.Tests/TranslationTests.fs; tests/Fides.Hosting.Aws.Tests/TemplateTests.fs; tests/Fides.Client.Wasm/Program.fs; tests/browser/cookie-check.mjs; tests/Fides.Tests/CookieBrowserFixtureTests.fs; scripts/verify-cookie-browser.sh; tests/Fides.Tests/RetentionGuidanceTests.fs (guidance; `/v1` persistent mode keeps the refresh token in script-readable local storage)
- Levels achieved: document, unit, simulated-provider, emulated-host, browser-wasm
- Levels required: unit, simulated-provider, emulated-host, browser-wasm, live-provider

**FID-SES-009** Restoring a session on page load MUST discard a stored session whose refresh token has expired and report `expired`, and MUST NOT trust a stored identity without its grant.

- Priority: P1
- Owner: Fides.Client
- Status: implemented-verified
- Change: added
- Source: WI-0022 phase 2A (session refresh)
- Rationale: Implemented in `restore`; no test declares it. Resolved by WI-0024 (2026-11-29).
- Depends on: FID-CLI-002
- Acceptance: Unit test of restore with an expired stored session.
- Positive test: A valid stored session restores as `signed_in`.
- Negative test: An expired stored session is removed from both stores and reported `expired`; a corrupt stored session is ignored.
- Evidence: src/Fides.Client/FidesClient.fs (restore); tests/Fides.Tests/ClientCorrectnessTests.fs
- Levels achieved: unit
- Levels required: unit

**FID-SES-010** A "sign out everywhere" action SHOULD revoke the person's whole grant for the GitHub App, with a disclosure that it signs the person out of every application sharing that App.

- Priority: P2
- Owner: Fides.Core
- Status: implemented-unverified
- Change: added
- Source: DF-FIDES-2026-0004 consequence; DF-FIDES-2026-0012
- Rationale: The stateless exchange has no central session list; the grant is the only global handle. Revoking it needs the OAuth client secret, so it is the exchange operation `POST /v1/revoke-grant` (protocol 2.3.0, WI-0053, 2026-11-30), bound to the issuing application by GrantBinding (a pair that is missing, unbound, tampered or from another application is `grant_not_bound`, whatever `unboundGrants` says, because the effect reaches every application sharing the App). Only GitHub's 204 confirms; 404 and 422 are not taken as revoked. The client (`SignOutEverywhere`) clears local state and tells tabs first and reports an unconfirmed revocation as `RevocationFailed`. The disclosure is the application's to show; the client documentation gives the wording. Not verified against live GitHub: WI-0057.
- Depends on: FID-SES-004, FID-DATA-006
- Acceptance: DF-FIDES-2026-0012 accepted 2026-11-09; endpoint added in a versioned protocol change after FID-DATA-006.
- Positive test: After sign-out everywhere, every tab's next refresh is refused.
- Negative test: Another person's grant is untouched; a grant from another application, an unbound or tampered token is refused as `grant_not_bound` before GitHub is called; a provider outage leaves local state cleared and reports the revocation unconfirmed.
- Evidence: src/Fides/Exchange.fs (revokeWholeGrant); src/Fides/GrantBinding.fs (owns); src/Fides/GitHub.fs (grantRevocation, readGrantRevocation); src/Fides.Client/FidesClient.fs (signOutEverywhere); infrastructure/aws/fides-exchange.template.json; tests/Fides.Tests/SignOutEverywhereTests.fs; tests/Fides.Acceptance/Scenarios.fs (sign-out-everywhere, cross-application-grant-revoke); tests/Fides.Hosting.Aws.Tests/ConformanceTests.fs
- Levels achieved: unit, simulated-provider, emulated-host
- Levels required: unit, simulated-provider, emulated-host, live-provider

## 11. Non-human identities (FID-SVC)

**FID-SVC-001** Non-human principals (bots, installations, automation) MUST be distinct principal kinds, mirroring Arca's `IdentityKind` (User, Bot, Installation), and MUST NOT use a person's user-to-server token.

- Priority: P1
- Owner: Fides.Core
- Status: implemented-verified
- Change: added
- Source: WI-0022 phase 2A (human and non-human identities); Arca 0.7.0 src/Arca.Core/Credentials.fs
- Rationale: A person's token acting for automation hides who acted and outlives the person's intent (SEC-THR-120).
- Depends on: FID-IDN-003
- Acceptance: DF-FIDES-2026-0014 accepted 2026-11-09; the principal type has a kind: `PrincipalKind` (User, Bot, Installation, the cases of Arca's `IdentityKind`) and `ServicePrincipal`, whose text can never be a person's `Principal`.
- Positive test: An installation principal is reported with kind Installation.
- Negative test: Automation presenting a user token is refused by the service contract.
- Evidence: src/Fides/ServiceIdentity.fs; tests/Fides.Tests/ServiceIdentityTests.fs; docs/architecture/SERVICE-IDENTITY.md
- Levels achieved: unit
- Levels required: unit

**FID-SVC-002** Services MUST authenticate with GitHub App installation tokens minted in the service's own runtime from the App private key held in that runtime's secret store; the browser-facing exchange MUST NOT mint installation tokens.

- Priority: P1
- Owner: Fides.Core
- Status: implemented-unverified
- Change: added
- Source: DF-FIDES-2026-0014
- Rationale: The exchange is public; a private key there makes every application a potential installation-token oracle.
- Depends on: FID-SVC-001
- Acceptance: DF-FIDES-2026-0014 accepted 2026-11-09; `ServiceToken.mint` in `src/Fides/ServiceIdentity.fs` is separate from the exchange (compiled after it, referenced by none of the exchange, host or adapter sources) and signs the App JWT with a key the service's runtime supplies; the public exchange answers any installation-token path `not_found`. Verified against a simulated installation API only: GitHub's real acceptance of the JWT and token is open (WI-0065).
- Positive test: A service mints a token for its installation.
- Negative test: A request to the public exchange for an installation token is `not_found`.
- Evidence: src/Fides/ServiceIdentity.fs; tests/Fides.Tests/ServiceIdentityTests.fs; docs/architecture/SERVICE-IDENTITY.md
- Levels achieved: unit, simulated-provider
- Levels required: unit, simulated-provider, live-provider

**FID-SVC-003** A service's installation token MUST be requested for the narrowest repository set and permissions the operation needs and MUST NOT be cached beyond its expiry.

- Priority: P1
- Owner: Fides.Core
- Status: implemented-unverified
- Change: added
- Source: WI-0022 phase 2C (service identity permissions)
- Rationale: Least privilege for automation.
- Depends on: FID-SVC-002
- Acceptance: Token requests name repositories and permissions (`Scope` cannot be empty); a request wider than the operation's declared need, or outside the installation's owner, is refused before GitHub is called; a token that reaches more than asked is discarded; `TokenCache` keeps a token only for its exact scope and not within five minutes of expiry. Whether real GitHub narrows tokens as requested is open (WI-0065).
- Positive test: The requested scope equals the operation's declared need.
- Negative test: A request for broader permissions than declared is refused before calling GitHub.
- Evidence: src/Fides/ServiceIdentity.fs; tests/Fides.Tests/ServiceIdentityTests.fs; docs/architecture/SERVICE-IDENTITY.md
- Levels achieved: unit, simulated-provider
- Levels required: unit, simulated-provider, live-provider

**FID-SVC-004** Every action a service performs MUST be attributable to the service principal in audit records.

- Priority: P2
- Owner: Fides.Core
- Status: implemented-verified
- Change: added
- Source: WI-0022 phase 2F (audit)
- Rationale: Incident response.
- Depends on: FID-SVC-001, FID-OPS-007
- Acceptance: Audit lines carry the service principal and its kind, the operation, action, scope and outcome (`ServiceAudit.line`); token requests are audited whatever the outcome and the record has no field for a token.
- Positive test: A service action's audit names the service.
- Negative test: n/a: covered by FID-OPS-002 (no token in audit).
- Evidence: src/Fides/ServiceIdentity.fs; tests/Fides.Tests/ServiceIdentityTests.fs; docs/architecture/SERVICE-IDENTITY.md
- Levels achieved: unit
- Levels required: unit

## 12. Authorization (FID-AUZ)

**FID-AUZ-001** Authentication and authorization MUST have distinct owners: Fides authenticates; the component holding the enforcement point authorizes (GitHub for repository reach, the application or a server-side enforcement point for application capabilities). Fides MUST NOT provide a centralized authorization service without an accepted decision.

- Priority: P0
- Owner: Fides.Governance
- Status: implemented-verified
- Change: added
- Source: WI-0022 phase 2B; ARCA-AUTH-005; DF-FIDES-2026-0010 (accepted 2026-11-09)
- Rationale: Unowned authorization is unenforced authorization.
- Depends on: FID-TB-004
- Acceptance: AUTHORIZATION-OWNERSHIP.md names an owner and an enforcement point for every decision kind and cites only declared requirements; DF-FIDES-2026-0010 accepted. Reviewed in WI-0032 (section 6 of the document).
- Positive test: AuthorizationOwnershipTests: every row of the ownership table names an owner, an enforcement point and only declared requirements, and the decisions it cites are accepted.
- Negative test: AuthorizationOwnershipTests: no public type or function of the Fides packages is an authorization decision API (Permit/Deny, authorize, isAllowed, a principal-action-resource request); a table row with no owner is reported.
- Evidence: docs/architecture/AUTHORIZATION-OWNERSHIP.md; docs/architecture/ENFORCEMENT-POINT-INVENTORY.md; tests/Fides.Tests/AuthorizationOwnershipTests.fs
- Levels achieved: document, unit
- Levels required: document, unit

**FID-AUZ-002** Every protected operation MUST be enforced at a point the requesting user cannot bypass; hidden UI controls, disabled buttons and Limen route guards MUST NOT be the authorization for any operation.

- Priority: P0
- Owner: Application
- Status: missing
- Change: added
- Source: WI-0022 phase 2B; Limen docs/31-routing.md (guards are not an authorization boundary); DF-FIDES-2026-0016 (kept DF-FIDES-2026-0013's rule)
- Rationale: The browser is under the user's control (SEC-THR-109).
- Depends on: FID-AUZ-001
- Acceptance: Each consuming application lists its protected operations and their enforcement points; the list is reviewed before production. Fides's own cross-check of Chrona, Summa and Signal (ENFORCEMENT-POINT-INVENTORY.md, WI-0032) finds every capability finer than a repository advisory in all three, so the requirement is not met; WI-0068 owns the applications' lists and enforcement.
- Positive test: A permitted operation succeeds at the enforcement point.
- Negative test: The same operation sent directly (GitHub API with the user token, or the server endpoint) with the UI control hidden is refused.
- Evidence: none (the inventory documents the gap; it is not evidence of enforcement: docs/architecture/ENFORCEMENT-POINT-INVENTORY.md)
- Levels achieved: none
- Levels required: simulated-provider, live-provider

**FID-AUZ-003** Authorization decisions MUST default to deny: an unknown principal, action, resource, tenant, missing permission data or an unavailable policy input MUST yield deny.

- Priority: P0
- Owner: Application
- Status: missing
- Change: added
- Source: WI-0022 phase 2B (default deny, fail closed)
- Rationale: Fail-open authorization grants access during outages.
- Depends on: FID-AUZ-001
- Acceptance: Each consuming application adopts the decision vocabulary in AUTHORIZATION-OWNERSHIP.md section 4 (DF-FIDES-2026-0010, accepted); tests show deny for each unknown.
- Positive test: A complete, matching input permits.
- Negative test: Each missing or unknown input denies.
- Evidence: none
- Levels achieved: none
- Levels required: unit

**FID-AUZ-004** An application permission narrower than the user's GitHub repository permission MUST either be enforced by a server-side enforcement point holding its own identity, or be documented to users and operators as advisory. Data needing a narrower boundary MUST live in a separate repository (ARCA-LOC-004).

- Priority: P0
- Owner: Application
- Status: missing
- Change: added
- Source: DF-FIDES-2026-0016 (kept DF-FIDES-2026-0013's rule); SEC-THR-109
- Rationale: The user holds the token and can call GitHub directly.
- Depends on: FID-AUZ-001
- Acceptance: DF-FIDES-2026-0016 accepted 2026-11-11 (superseding DF-FIDES-2026-0013, accepted 2026-11-09); each application's permission model classifies every permission as repository-enforced, server-enforced or advisory. The inventory classifies the three applications' capabilities; the applications' own classification is WI-0036 and WI-0068.
- Positive test: A repository-enforced permission is refused by GitHub for a user without access.
- Negative test: A user with repository write but without the application role edits data directly through the GitHub API; the classification must have predicted it.
- Evidence: none
- Levels achieved: none
- Levels required: live-provider

**FID-AUZ-005** Application authorization decisions MUST be resource-level: they take the principal, the action, the resource and the tenant, not a role alone.

- Priority: P1
- Owner: Application
- Status: missing
- Change: added
- Source: WI-0022 phase 2B (resource-level decisions)
- Rationale: Roles alone cannot express per-record ownership.
- Depends on: FID-AUZ-003
- Acceptance: The decision vocabulary of DF-FIDES-2026-0010 (accepted) has all four inputs, and each application uses it.
- Positive test: Owner of a record may edit it.
- Negative test: Same role, different record owner: deny.
- Evidence: none
- Levels achieved: none
- Levels required: unit

**FID-AUZ-006** Role and permission assignment, where an application approves it, MUST be stored where only administrators of that tenant can write (a separate repository per ARCA-LOC-004, or a server-side store) and MUST record who assigned what, when.

- Priority: P1
- Owner: Application
- Status: missing
- Change: added
- Source: WI-0022 phase 2B (role and permission assignment)
- Rationale: A role record writable by members is self-assignable.
- Depends on: FID-AUZ-004, FID-ORG-002
- Acceptance: Per DF-FIDES-2026-0011 (accepted), role and membership records live in an administrators-only repository per tenant; storage location per application documented.
- Positive test: An administrator's assignment is recorded.
- Negative test: A member's write to the role record is refused by GitHub.
- Evidence: none
- Levels achieved: none
- Levels required: live-provider

**FID-AUZ-007** No principal MAY grant a role, capability or membership it does not hold, or grant within a tenant it does not administer.

- Priority: P0
- Owner: Application
- Status: missing
- Change: added
- Source: WI-0022 phase 2B (privilege escalation prevention)
- Rationale: SEC-THR-110.
- Depends on: FID-AUZ-006
- Acceptance: Covered by FID-TEST-007.
- Positive test: An administrator grants a capability they hold.
- Negative test: Self-elevation and cross-tenant grants are refused.
- Evidence: none
- Levels achieved: none
- Levels required: unit, live-provider

**FID-AUZ-008** An application's required-repository check MUST be repeated on every refresh, and a refresh whose token can no longer read the required repository MUST end the session.

- Priority: P1
- Owner: Fides.Core
- Status: implemented-verified
- Change: added
- Source: WI-0022 phase 2B (stale decisions); SEC-THR-111
- Rationale: Access removed at GitHub currently survives until the refresh grant expires.
- Depends on: FID-TB-004
- Acceptance: `/v1/refresh` performs the check; refusal revokes the new token and answers `repository_access_denied`.
- Positive test: Refresh with access keeps the session.
- Negative test: Access removed between sign-in and refresh: `repository_access_denied`, new token revoked.
- Evidence: src/Fides/Exchange.fs (renew, requireRepository); src/Fides.Client/Tokens.fs; tests/Fides.Tests/ApplicationBindingTests.fs (WI-0025)
- Levels achieved: unit, simulated-provider
- Levels required: unit, simulated-provider

**FID-AUZ-009** Refresh and revocation MUST be bound to the application whose sign-in issued the grant: a refresh token issued through application A MUST NOT be refreshable through application B's registration.

- Priority: P0
- Owner: Fides.Core
- Status: implemented-unverified
- Change: added
- Source: WI-0022 phase 2C (confused deputy); SEC-THR-107
- Rationale: Violation: the exchange accepts any registered application's refresh of any refresh token, because clients are keyed by provider.
- Depends on: FID-DATA-006
- Acceptance: With per-application provider clients the provider refuses cross-application refresh; with a shared App the exchange refuses it from a binding it can verify statelessly.
- Positive test: Application A refreshes its own grant.
- Negative test: Application B's origin and id refresh A's refresh token: refused.
- Evidence: src/Fides/GrantBinding.fs; src/Fides/Exchange.fs; tests/Fides.Tests/ApplicationBindingTests.fs; tests/Fides.Tests/BindingKeyTests.fs (binding key with current and previous overlap, WI-0051); acceptance scenarios cross-application-refresh and cross-application-revoke (WI-0025). The binding is keyed from an operator secret, not the client secret (DF-FIDES-2026-0017, protocol 2.4.0). Live-provider verification is open in WI-0043
- Levels achieved: unit, simulated-provider
- Levels required: unit, simulated-provider, live-provider

**FID-AUZ-010** The GitHub App MUST request only the permissions Arca needs (repository contents read and write, metadata read) and no organization or account permissions; the hosting guide MUST list them and a test MUST check the guide.

- Priority: P1
- Owner: Operator
- Status: implemented-unverified
- Change: added
- Source: WI-0022 phase 2B (least privilege); DF-FIDES-2026-0003
- Rationale: The App's permissions bound every token. The deployment script's App manifest requests exactly this set and the hosting guide lists exactly this set; both are unit-tested against each other. A registered App has not been checked live (WI-0069).
- Depends on: FID-PRV-002
- Acceptance: The guide lists exactly these permissions; a registered App's manifest matches.
- Positive test: TemplateTests: the script's manifest asks only for contents write and metadata read. AuthorizationOwnershipTests: the hosting guide's permission rows equal the manifest's.
- Negative test: AuthorizationOwnershipTests: a guide that lists an extra repository or account permission, or omits one, is reported.
- Evidence: docs/hosting/AWS.md; scripts/deploy-aws.sh (manifest_json); tests/Fides.Hosting.Aws.Tests/TemplateTests.fs; tests/Fides.Tests/AuthorizationOwnershipTests.fs
- Levels achieved: document, unit
- Levels required: unit, live-provider

**FID-AUZ-011** Removing a person's access MUST take effect at each enforcement point within a stated bound: GitHub repository removal at the next GitHub call; application role removal at the next authorization decision; Fides session at the next refresh (FID-AUZ-008).

- Priority: P1
- Owner: Application
- Status: missing
- Change: added
- Source: WI-0022 phase 2B (authorization revocation)
- Rationale: Revocation without a bound is not revocation.
- Depends on: FID-AUZ-008, FID-AUZ-006
- Acceptance: Bounds accepted by the owner and tested.
- Positive test: Before removal, access works.
- Negative test: After removal, access fails within the bound.
- Evidence: none
- Levels achieved: none
- Levels required: live-provider

## 13. Data-layer security (FID-DATA)

**FID-DATA-001** Arca MUST receive credentials only through its token-provider port, as a short-lived access token; the refresh token, client secret and verifier MUST never reach Arca.

- Priority: P0
- Owner: Fides.Arca
- Status: implemented-verified
- Change: added
- Source: ARCA-AUTH-001, ARCA-AUTH-002; DF-FIDES-2026-0008
- Rationale: Arca persists queues and records; it must hold nothing long-lived.
- Depends on: FID-CLI-001
- Acceptance: The bridge passes `AccessToken` only and maps every failure case.
- Positive test: ArcaBridgeTests: Arca sends the Fides token as its bearer credential.
- Negative test: ArcaBridgeTests: every Fides failure is the same Arca failure (no token on failure).
- Evidence: src/Fides.Arca/TokenBridge.fs; tests/Fides.Tests/ArcaBridgeTests.fs
- Levels achieved: unit
- Levels required: unit

**FID-DATA-002** The authoritative data permission check for Arca-stored data MUST be GitHub's repository permission for the user's token; Fides and applications MUST NOT claim a data protection that GitHub does not enforce.

- Priority: P0
- Owner: Arca
- Status: implemented-unverified
- Change: added
- Source: DF-FIDES-2026-0016 (kept DF-FIDES-2026-0013's rule); ARCA-LOC-004
- Rationale: Clarifies which layer is authoritative.
- Depends on: FID-AUZ-004
- Acceptance: SECURITY-ARCHITECTURE.md's authority table and the per-application classification in ENFORCEMENT-POINT-INVENTORY.md; live test under FID-TEST-006 (WI-0063).
- Positive test: A user with read access reads through Arca.
- Negative test: A user without access is refused by GitHub, not by Fides.
- Evidence: docs/architecture/SECURITY-ARCHITECTURE.md; docs/architecture/ENFORCEMENT-POINT-INVENTORY.md; tests/Fides.Tests/Adversarial/ArcaAccessTests.fs; tests/Fides.Tests/AuthorizationOwnershipTests.fs
- Levels achieved: document, simulated-provider
- Levels required: document, live-provider

**FID-DATA-003** The tenant of any data operation MUST be derived from trusted context (the configured repository location and the installation the token reaches), never from a user-supplied parameter such as a URL segment, query or body field.

- Priority: P0
- Owner: Application
- Status: implemented-verified
- Change: added
- Source: WI-0022 phase 2C; SAF-URL-4
- Rationale: A user-chosen tenant parameter is a cross-tenant request waiting to happen (SEC-THR-108). Implemented by WI-0037 (2026-11-30): `TenantContext` has a private constructor; only `Tenancy.activate` makes one, from derived memberships and the operator's tenant configuration. The repositories come from configuration; the exchange signs the context (HMAC over application, principal and organization, under the operator binding key since WI-0062: current to sign, current or previous to verify, DF-FIDES-2026-0018) and verifies what a client presents before using it.
- Depends on: FID-ORG-001
- Acceptance: Per DF-FIDES-2026-0011 (accepted) the tenant is the App installation plus its configured Arca repositories; the tenant context type cannot be built from request text without validation against memberships.
- Positive test: The tenant comes from configuration and membership.
- Negative test: A URL naming another tenant yields "not permitted", with no request to that tenant's repository.
- Evidence: src/Fides/Tenancy.fs; src/Fides/Exchange.fs; tests/Fides.Tests/TenantModelTests.fs (proof under current and previous binding keys, tampering, client-secret rotation, WI-0062); tests/Fides.Tests/TenantExchangeTests.fs (tenant proof through a binding-key rotation, WI-0062); tests/Fides.Tests/TenantClientTests.fs
- Levels achieved: unit, simulated-provider
- Levels required: unit, simulated-provider

**FID-DATA-004** Each tenant's data MUST live in repositories no other tenant's principals can reach (one repository per permission boundary per ARCA-LOC-004 and ARCA-LOC-005); folders inside one repository MUST NOT be used as a tenant boundary.

- Priority: P0
- Owner: Arca
- Status: implemented-unverified
- Change: added
- Source: ARCA-LOC-004, ARCA-LOC-005, ARCA-D-007
- Rationale: GitHub enforces permissions per repository, not per folder. Implemented by WI-0037 (2026-11-30) as configuration the exchange enforces: a tenant is an organization id with its own `owner/name` repositories; a folder, a repository shared by two organizations, or an organization listed twice is refused at start-up, and the client permits only the active tenant's repositories (`Tenancy.permits`). That GitHub refuses tenant A's token on tenant B's repository is a provider fact only a live test proves: open in WI-0055 and FID-TEST-006.
- Depends on: FID-DATA-003
- Acceptance: The tenant model of DF-FIDES-2026-0011 (accepted) is implemented; live cross-tenant test FID-TEST-006 passes.
- Positive test: Tenant A reads its repository.
- Negative test: Tenant A's token reading tenant B's repository is refused live.
- Evidence: src/Fides/Configuration.fs (tenants, tenantOverlaps); src/Fides/Tenancy.fs (permits); tests/Fides.Tests/TenantModelTests.fs; tests/Fides.Tests/TenantExchangeTests.fs
- Levels achieved: unit, simulated-provider
- Levels required: live-provider

**FID-DATA-005** If an Echelon application adopts a relational store, application code MUST NOT be granted direct table access; access MUST go through Strata-managed grants and row-level policies whose tenant comes from trusted session context. Strata 0.1.1 is a schema-management CLI with no runtime operation interface, so this requirement has no implementation target today.

- Priority: P2
- Owner: Strata
- Status: deferred
- Change: added
- Source: WI-0022 phase 2C; Strata README (pilot; grants and RLS as schema objects)
- Rationale: The mission asked for "Strata restricted operations"; none exist, and no Fides consumer uses PostgreSQL.
- Depends on: FID-DATA-003
- Acceptance: Revisit when a relational store is approved.
- Positive test: A tenant reads its rows through the policy.
- Negative test: Direct table access by the application role is refused; another tenant's rows are invisible.
- Evidence: none
- Levels achieved: none
- Levels required: integration

**FID-DATA-006** The exchange MUST support a distinct provider client (GitHub App) per application or per declared data-isolation domain, so tokens issued for one domain cannot reach another domain's repositories.

- Priority: P0
- Owner: Fides.Core
- Status: implemented-verified
- Change: added
- Source: DF-FIDES-2026-0013; SEC-THR-107; docs/hosting/AWS.md (one App per environment)
- Rationale: Configuration keys clients by provider, so every application in an environment shares one App and one token reach. DF-FIDES-2026-0016 accepts that while the owner is the only user; this requirement must be met before FID-DATA-009 can be.
- Depends on: FID-PRV-002
- Acceptance: Configuration names the provider client per application; the conformance suite covers two clients.
- Positive test: Application A's sign-in uses A's client id.
- Negative test: Application A's token cannot be refreshed with B's client; a configuration that maps two isolation domains to one client is refused.
- Evidence: src/Fides/Configuration.fs (clients, client, isolationDomain); src/Fides/Exchange.fs; tests/Fides.Tests/ApplicationBindingTests.fs (WI-0025). Deployed environments still share one App under DF-FIDES-2026-0016 until WI-0043
- Levels achieved: unit, simulated-provider
- Levels required: unit, simulated-provider

**FID-DATA-009** Before any person other than the owner signs in to any Echelon application, each application MUST have its own GitHub App, registered and installed only on that application's repositories, and the shared App MUST no longer be registered for more than one application.

- Priority: P0
- Owner: Operator
- Status: missing
- Change: added
- Source: DF-FIDES-2026-0016 (owner decision of 2026-11-11)
- Rationale: The shared App lets any application's token reach every data repository the person can access; acceptable only while the owner is the only user.
- Depends on: FID-DATA-006
- Acceptance: The exchange configuration maps each application to its own client; the deployment records one App per application; a live check shows one application's token refused on another application's repository.
- Positive test: Each application signs in through its own App and reaches its own repository.
- Negative test: A token from application A is refused on application B's repository, and A's refresh token is refused through B's registration.
- Evidence: none
- Levels achieved: none
- Levels required: unit, live-provider

**FID-DATA-007** Arca writes SHOULD carry the acting principal (FID-IDN-003) in commit metadata so sensitive data operations are auditable.

- Priority: P2
- Owner: Arca
- Status: implemented-verified
- Change: added
- Source: WI-0022 phase 2C (auditability of sensitive data operations)
- Rationale: GitHub records the token's user; the Fides principal links it to application audit.
- Depends on: FID-IDN-003
- Acceptance: Arca 0.7.1 already writes the actor as the `Arca-Actor` commit trailer (ARCA-COMMIT-002, ARCA-COMMIT-003) and accepts `github:<subject>` as an actor id; Fides supplies the principal (FID-IDN-003). Chrona, Summa and Signal pass it (ENFORCEMENT-POINT-INVENTORY.md section 2).
- Positive test: AuthorizationOwnershipTests: a write by a signed-in principal reaches GitHub as a commit whose message carries `Arca-Actor: github:<subject>`.
- Negative test: AuthorizationOwnershipTests: a principal text that is not a valid actor id (an e-mail address, a display name) is refused by Arca, so no login or name reaches a commit as the actor. Auditability, not an access control.
- Evidence: src/Fides/Provider.fs (Principal); tests/Fides.Tests/AuthorizationOwnershipTests.fs; docs/architecture/ENFORCEMENT-POINT-INVENTORY.md
- Levels achieved: unit
- Levels required: unit

**FID-DATA-008** The exchange MUST perform every repository check with the user's token, never with its client credentials, and MUST NOT read or write application data.

- Priority: P0
- Owner: Fides.Core
- Status: implemented-verified
- Change: added
- Source: WI-0022 phase 2C (confused deputy)
- Rationale: The exchange holds the client secret; it must not act on data with more authority than the user.
- Depends on: FID-TB-004
- Acceptance: A test asserts the required-repository request carries the user's bearer token and no basic credentials.
- Positive test: Required-repository request uses `Authorization: Bearer <user token>`.
- Negative test: No provider request other than token, refresh and revocation carries the client credentials.
- Evidence: src/Fides/Exchange.fs; src/Fides/GitHub.fs (repositoryAccessRequest); tests/Fides.Tests/ApplicationBindingTests.fs (WI-0025)
- Levels achieved: unit
- Levels required: unit

## 14. Multiple organizations (FID-ORG)

These requirements follow DF-FIDES-2026-0011 (accepted 2026-11-09). See
[`ORGANIZATION-AND-TENANT-ISOLATION.md`](ORGANIZATION-AND-TENANT-ISOLATION.md).

**FID-ORG-001** An organization MUST have a stable, immutable identifier (the GitHub organization's numeric id, or an Arca organization namespace id per ARCA-LOC-005), never its name.

- Priority: P1
- Owner: Application
- Status: implemented-verified
- Change: added
- Source: WI-0022 phase 2D; ARCA-LOC-005
- Rationale: Organization names change and can be re-registered. Implemented by WI-0037 (2026-11-30): `OrganizationKey` is `<provider>-org:<numeric id>` (`github-org:9919`), built only from the provider's numeric organization id; a name, a zero-led or non-numeric id has no key. The operator configures tenants by id; the exchange reads the id from GitHub's membership answer, and the login is display only.
- Depends on: FID-IDN-001
- Acceptance: Per DF-FIDES-2026-0011 (accepted): the installation's account id, or the Arca organization namespace id, is the organization key.
- Positive test: A renamed organization keeps its id.
- Negative test: A new organization reusing an old name gets a new id.
- Evidence: src/Fides/Provider.fs (OrganizationKey, Membership); src/Fides/Tenancy.fs; src/Fides/Configuration.fs (tenants); src/Fides/GitHub.fs (readMemberships); tests/Fides.Tests/TenantModelTests.fs; tests/Fides.Tests/TenantExchangeTests.fs
- Levels achieved: unit
- Levels required: unit

**FID-ORG-002** A principal MAY belong to several organizations; membership MUST be held by the owner DF-FIDES-2026-0011 names, separately from the identity-provider account.

- Priority: P1
- Owner: Application
- Status: implemented-verified
- Change: added
- Source: WI-0022 phase 2D (memberships, separation of accounts and membership)
- Rationale: Identity is not membership. Implemented by WI-0037 (2026-11-30): membership is GitHub organization membership read with the person's own token at every sign-in, refresh and switch (`GET /user/memberships/orgs`, active only), narrowed to the organizations the operator configured as tenants; Fides stores none and the client never asserts one. A pending invitation is not a membership. Installation reach stays GitHub's, and application roles in an administrators-only repository are WI-0036, not this item.
- Depends on: FID-ORG-001
- Acceptance: Per DF-FIDES-2026-0011 (accepted): membership is derived from installation reach plus the tenant's administrators-only repository; the membership type is defined.
- Positive test: A principal lists two memberships.
- Negative test: A provider account without membership has no organization access.
- Evidence: src/Fides/Provider.fs (OrganizationKey, Membership); src/Fides/Tenancy.fs; src/Fides/Exchange.fs (tenancy); src/Fides/GitHub.fs; tests/Fides.Acceptance/GitHubSimulator.fs; tests/Fides.Tests/TenantModelTests.fs; tests/Fides.Tests/TenantExchangeTests.fs; tests/Fides.Tests/TenantClientTests.fs
- Levels achieved: unit, simulated-provider
- Levels required: unit

**FID-ORG-003** Switching the active organization MUST re-derive the tenant context from memberships, clear organization-scoped cached data and views, and MUST NOT carry a decision from the previous organization.

- Priority: P1
- Owner: Application
- Status: implemented-unverified
- Change: added
- Source: WI-0022 phase 2D (organization switching)
- Rationale: Stale views after switching leak data across tenants. Implemented by WI-0037 (2026-11-30): `POST /v1/organization` re-derives memberships from GitHub and returns the new tenant context; the client (`FidesClient.SwitchOrganization`) clears the old organization before asking, whatever the answer, and tells the application through `OnOrganizationChanged` so it drops organization-scoped data and views; a refresh never carries an organization over except an exchange-issued context that verifies and is still a membership. Unit and WebAssembly tested; the UI half of the acceptance (an organization switcher) has no UI to test yet and is open in WI-0055.
- Depends on: FID-ORG-002, FID-DATA-003
- Acceptance: Switch tested in the UI and in the tenant context type.
- Positive test: Switch to a member organization shows its data only.
- Negative test: Switch to a non-member organization is refused; previous organization's data is gone from the view and cache.
- Evidence: src/Fides.Client/FidesClient.fs (SwitchOrganization, OnOrganizationChanged); src/Fides.Client/Organizations.fs; src/Fides/Exchange.fs (switch); tests/Fides.Tests/TenantClientTests.fs; tests/Fides.Tests/TenantExchangeTests.fs; tests/Fides.Client.Wasm/Program.fs (tenantFlow)
- Levels achieved: unit, simulated-provider, browser-wasm
- Levels required: unit, browser-wasm

**FID-ORG-004** Organization administration (members, roles, settings) MUST be scoped to one organization; an administrator of one organization MUST have no administrative effect on another.

- Priority: P2
- Owner: Application
- Status: deferred
- Change: added
- Source: WI-0022 phase 2D
- Rationale: Organization-scoped administration.
- Depends on: FID-ORG-002, FID-AUZ-007
- Acceptance: Deferred by DF-FIDES-2026-0011 (accepted) until a consumer needs more than one organization; then covered by FID-TEST-007.
- Positive test: An administrator manages their organization.
- Negative test: The same administrator acting on another organization is refused.
- Evidence: none
- Levels achieved: none
- Levels required: unit, live-provider

**FID-ORG-005** Delegated access, if approved, MUST be explicit, time-bound, scoped, revocable and limited to capabilities the delegator holds.

- Priority: P3
- Owner: Application
- Status: deferred
- Change: added
- Source: WI-0022 phase 2D (delegated access)
- Rationale: Delegation is a privilege-escalation path.
- Depends on: FID-AUZ-007
- Acceptance: Deferred until a consumer needs delegation.
- Positive test: A delegate acts within scope until expiry.
- Negative test: Past expiry, or beyond the delegator's capabilities: refused.
- Evidence: none
- Levels achieved: none
- Levels required: unit

**FID-ORG-006** Invitations MUST be single use, expire, and bind to the accepting principal's provider subject; removing a member MUST remove their repository access and application roles in that organization.

- Priority: P2
- Owner: Application
- Status: deferred
- Change: added
- Source: WI-0022 phase 2D (invitation and removal)
- Rationale: Reusable invitations are open doors.
- Depends on: FID-ORG-002
- Acceptance: Deferred by DF-FIDES-2026-0011 (accepted) until a consumer needs more than one organization.
- Positive test: An invitation accepted once grants membership.
- Negative test: A second acceptance, an expired invitation, or acceptance by another principal: refused.
- Evidence: none
- Levels achieved: none
- Levels required: unit, live-provider

**FID-ORG-007** The organization context of a request MUST NOT be taken from a user-supplied parameter without validating it against the principal's memberships, and validation failure MUST deny.

- Priority: P0
- Owner: Application
- Status: implemented-verified
- Change: added
- Source: WI-0022 phase 2C and 2D
- Rationale: SEC-THR-108. Implemented by WI-0037 (2026-11-30): an organization named in a switch, a refresh's tenant context or a client-side request is validated against memberships derived from the provider; failure denies (`organization_access_denied`, `tenant_context_invalid`, or `NotPermitted` in the client with no request) and no repository of any organization is contacted.
- Depends on: FID-ORG-002, FID-DATA-003
- Acceptance: Covered by FID-TEST-006.
- Positive test: A member's organization parameter is accepted.
- Negative test: A non-member's organization parameter is denied without contacting that organization's repositories.
- Evidence: src/Fides/Exchange.fs (tenancy, switch); src/Fides/Tenancy.fs (requested, verify); tests/Fides.Tests/TenantModelTests.fs; tests/Fides.Tests/TenantExchangeTests.fs; tests/Fides.Tests/TenantClientTests.fs
- Levels achieved: unit, simulated-provider
- Levels required: unit, simulated-provider

## 15. Application integration and user experience (FID-UX)

These requirements are detailed, with the screen inventory, in
[`UI-REQUIREMENTS-AND-SCREENS.md`](UI-REQUIREMENTS-AND-SCREENS.md).

**FID-UX-001** Fides's client contracts MUST be F# types and functions usable from WebAssembly; browser APIs MUST be reached only through host ports, never from the client library.

- Priority: P1
- Owner: Fides.Client
- Status: implemented-unverified
- Change: added
- Source: WI-0022 phase 2E (F#-first, WASM-compatible contracts)
- Rationale: The client already takes `ClientPorts`; no test forbids a browser API reference.
- Depends on: FID-CLI-001
- Acceptance: A reference test like CoreBoundaryTests for Fides.Client.
- Positive test: The client builds and runs in trimmed browser-wasm.
- Negative test: A JS interop reference in Fides.Client fails the test.
- Evidence: src/Fides.Client/FidesClient.fs (ClientPorts); scripts/verify-wasm.sh
- Levels achieved: browser-wasm
- Levels required: unit, browser-wasm

**FID-UX-002** Fides MUST provide a Limen integration: client ports implemented through Limen packs, the callback route declared in the application's route inventory (`.echelon/routes.json`), deep links resumed through Limen's `captureReturnTo`/`resumeReturnTo` without open redirect, and no credential-like route parameter.

- Priority: P1
- Owner: Fides.Client
- Status: implemented-unverified
- Change: added
- Source: WI-0022 phase 2E; Limen docs/31-routing.md
- Rationale: Every application otherwise rewrites the same glue. Implemented by WI-0031 (2026-12-04): the Fides screens are a Limen engine (`src/Fides.UI`) whose route table (`ui/routes.json`, generated by Limen.Routing) declares `/auth/callback`; `returnTo` is captured and resumed with `ReturnTo.capture`/`resume` (another origin is refused) and the route table refuses a credential-named parameter; a deep link survives sign-in in Chromium. Unverified because the client's `ClientPorts` are not yet hosted through Limen packs: the engine drives the exchange with Limen Http effects and Fides.Client's pure flows, and the client acceptance scenarios beyond sign-in, callback and sign-out (refresh, organization switch) are not run through it (WI-0031 remainder).
- Depends on: FID-UX-001
- Acceptance: A Limen engine package passes the client acceptance scenarios in browser-wasm.
- Positive test: Sign-in from a deep link returns to it.
- Negative test: A `returnTo` naming another origin is refused; a route with a `code` parameter is rejected by the route table.
- Evidence: src/Fides.UI/Routes.fs; src/Fides.UI/Engine.fs; ui/routes.json; tests/Fides.Tests/UiEngineTests.fs; tests/browser/ui-check.mjs; scripts/verify-ui-browser.sh
- Levels achieved: unit, simulated-provider, browser-wasm
- Levels required: browser-wasm

**FID-UX-003** Fides screens MUST be built from Forma components and tokens; Fides's own brand MUST be a Forma brand manifest supplied by Fides or the application, and Fides MUST NOT add Echelon branding to Forma or depend on Forma's Echelon default palette.

- Priority: P1
- Owner: Fides.UI
- Status: implemented-verified
- Change: added
- Source: WI-0022 phase 2E; Forma requirements/WHITE-LABEL-AND-SKINNING.md (Forma 0.14.0 default palette is still Echelon's)
- Rationale: Applications carry their own brand; Forma must stay brand-neutral. Implemented by WI-0031 (2026-12-04) on Forma 1.0.1, which is brand-neutral (no Echelon palette ships in it): the Fides brand is `ui/fides.brand.json`, compiled and contrast-checked by Forma's brand compiler in `scripts/build-ui.sh`; `ui/fides.css` holds no colour literal, and Chromium shows the heading and control colours are the manifest's.
- Depends on: FID-UX-001
- Acceptance: Screens render with a non-Echelon brand manifest with no Echelon colour.
- Positive test: Rendered sign-in screen uses the supplied manifest's tokens.
- Negative test: Rendering with the example non-Echelon brand shows no Echelon palette value.
- Evidence: ui/fides.brand.json; ui/fides.css; ui/index.html; scripts/build-ui.sh; tests/Fides.Tests/UiEngineTests.fs; tests/browser/ui-check.mjs; scripts/verify-ui-browser.sh
- Levels achieved: unit, browser-wasm
- Levels required: browser-wasm

**FID-UX-004** Fides MUST have its own application logo and a landing page that states what Fides is, what signing in shares with the application, and links to privacy and support information.

- Priority: P2
- Owner: Fides.UI
- Status: implemented-unverified
- Change: added
- Source: WI-0022 phase 2E
- Rationale: People must recognise the sign-in boundary (SEC-THR-121). Implemented by WI-0031 (2026-12-04): the logo is an inline SVG mark beside the text name (`ui/fides-mark.svg` is the favicon and brand asset), and the landing screen states what Fides is, what signing in shares, and links to the configured privacy and support pages; it passes axe WCAG 2.2 AA, 320px reflow, 200% text, text spacing and keyboard checks in Chromium. Unverified because the required manual accessibility audit has not been recorded.
- Depends on: FID-UX-003
- Acceptance: Logo asset and landing screen exist and pass accessibility checks.
- Positive test: Landing page renders with the logo and its text alternative.
- Negative test: Missing logo asset shows the text name, never a broken image.
- Evidence: ui/index.html; ui/fides-mark.svg; src/Fides.UI/Engine.fs; tests/Fides.Tests/UiEngineTests.fs; tests/browser/ui-check.mjs; scripts/verify-ui-browser.sh
- Levels achieved: unit, browser-wasm
- Levels required: browser-wasm, manual-accessibility

**FID-UX-005** Fides MUST provide a dedicated sign-in screen and a dedicated callback screen; the callback screen MUST complete or refuse the callback before rendering any application content.

- Priority: P1
- Owner: Fides.UI
- Status: implemented-unverified
- Change: added
- Source: WI-0022 phase 2E
- Rationale: The callback page handles codes; it must do nothing else. Implemented by WI-0031 (2026-12-04): `/sign-in` and `/auth/callback` are separate screens; the callback consumes the tab's pending sign-in, replaces the address to drop `code` and `state`, and shows only its progress indicator until the exchange answers; an invalid or replayed state shows S5 and no application content. Verified against the exchange core and simulated GitHub, and in Chromium. Recorded as implemented-unverified, not verified, because FID-TEST-014 keeps every requirement in `requirements/ui-catalog.json` unverified until Dokimos accepts browser observations under `requirements/observations` (WI-0067); the unit and Chromium evidence above passes.
- Depends on: FID-UX-003, FID-IDN-005
- Acceptance: Screens exist per the screen inventory.
- Positive test: Callback with a valid state shows progress and then the application.
- Negative test: Callback with an invalid state shows the "sign-in could not be completed" screen and no application content.
- Evidence: src/Fides.UI/Engine.fs; ui/index.html; tests/Fides.Tests/UiEngineTests.fs; tests/browser/ui-check.mjs; scripts/verify-ui-browser.sh
- Levels achieved: unit, simulated-provider, browser-wasm
- Levels required: browser-wasm

**FID-UX-006** Every asynchronous wait in a Fides flow (redirect to the provider, callback exchange, session restore, refresh that blocks the UI, sign-out) MUST show a visible, branded Forma loading indicator with an accessible name; a blank screen or a bare text-only "Loading" MUST NOT appear.

- Priority: P1
- Owner: Fides.UI
- Status: implemented-unverified
- Change: added
- Source: WI-0022 phase 2E; Forma 0.14.0 `.ef-startup`, `spinner`, `aria-busy`
- Rationale: A blank wait during sign-in looks like a failure or a phishing page. Implemented by WI-0031 (2026-12-04): start-up (before the engine and its configuration load), the redirect to GitHub, the callback exchange and sign-out each show a Forma `.forma-startup` spinner with an accessible name and the Fides identity, with a slow note after 3 s; the redirect indicator appears within 100 ms, no sampled frame is blank, and an exchange that does not answer within the configured timeout shows S8. The screens never block on a refresh, so that wait has no screen. Recorded as implemented-unverified, not verified, because FID-TEST-014 keeps every requirement in `requirements/ui-catalog.json` unverified until Dokimos accepts browser observations under `requirements/observations` (WI-0067); the unit and Chromium evidence above passes.
- Depends on: FID-UX-003
- Acceptance: Rendered verification of each wait state; slow and timed-out variants shown.
- Positive test: Each wait state shows the indicator within 100 ms.
- Negative test: With the exchange delayed, no frame is blank and no bare "Loading" text is shown; a wait beyond the timeout shows the outage screen.
- Evidence: ui/index.html; ui/fides.css; src/Fides.UI/Engine.fs; tests/Fides.Tests/UiEngineTests.fs; tests/browser/ui-check.mjs; scripts/verify-ui-browser.sh
- Levels achieved: unit, browser-wasm
- Levels required: browser-wasm

**FID-UX-007** Error, recovery and session-expiration screens MUST be accessible, state what happened in plain language, offer the recovery action, and show an Aegis-style reference without any secret.

- Priority: P1
- Owner: Fides.UI
- Status: implemented-unverified
- Change: added
- Source: WI-0022 phase 2E; Forma requirements/AEGIS-FAULT-PRESENTATION.md
- Rationale: People recover from errors they understand. Implemented by WI-0031 (2026-12-04): one screen per problem (S5..S10) with plain wording, the recovery action for its class, the GitHub account-recovery sentence where the inventory requires it, and a random `FID-XXXXX` reference; no protocol code, token or provider text is shown, and an unknown refusal shows the outage screen. Recorded as implemented-unverified, not verified, because FID-TEST-014 keeps every requirement in `requirements/ui-catalog.json` unverified until Dokimos accepts browser observations under `requirements/observations` (WI-0067); the unit and Chromium evidence above passes.
- Depends on: FID-UX-003
- Acceptance: One screen per refusal family in the inventory.
- Positive test: Each session state and callback outcome maps to a screen.
- Negative test: No screen shows a code, token or provider text; an unknown refusal shows the generic outage screen.
- Evidence: src/Fides.UI/Failures.fs; src/Fides.UI/Copy.fs; ui/index.html; tests/Fides.Tests/UiFailureTests.fs; tests/Fides.Tests/UiEngineTests.fs; tests/browser/ui-check.mjs; scripts/verify-ui-browser.sh
- Levels achieved: unit, browser-wasm
- Levels required: browser-wasm

**FID-UX-008** Fides screens MUST meet WCAG 2.2 level AA.

- Priority: P1
- Owner: Fides.UI
- Status: implemented-unverified
- Change: added
- Source: WI-0022 phase 2E; Forma A11Y-001
- Rationale: Sign-in must be usable by everyone. Implemented by WI-0031 (2026-12-04): every screen passes axe-core 4.13 (WCAG 2.0/2.1/2.2 A and AA tags, with the 2.2 target-size rule turned on) with no violation, reflows at 320px, keeps its heading and actions at 200% text and under WCAG 1.4.12 text spacing, stops its spinner under reduced motion and keeps control edges in forced colours; the scan detects seeded contrast and target-size failures. Unverified because the manual audit is not recorded, and axe has no focus-not-obscured rule, so that seeded failure is not yet detected.
- Depends on: FID-UX-005
- Acceptance: Automated checks pass and a manual audit is recorded per release.
- Positive test: Automated accessibility scan of each screen.
- Negative test: Contrast, focus-not-obscured and target-size failures are detected by the scan in a seeded defective screen.
- Evidence: ui/index.html; ui/fides.css; tests/browser/ui-check.mjs; scripts/verify-ui-browser.sh
- Levels achieved: browser-wasm
- Levels required: browser-wasm, manual-accessibility

**FID-UX-009** Every Fides flow MUST be operable by keyboard alone and by screen reader: focus moves to the new screen's heading on each state change, and state changes are announced through a live region.

- Priority: P1
- Owner: Fides.UI
- Status: implemented-unverified
- Change: added
- Source: WI-0022 phase 2E
- Rationale: State changes during sign-in are otherwise silent for screen-reader users. Implemented by WI-0031 (2026-12-04): each screen change moves focus to its heading through Limen's focus capability, a polite live region announces it, the lifetime warning is announced without taking focus, and the whole flow is driven by keyboard in Chromium with no trap and no focus on a hidden element. Unverified because no screen-reader walkthrough has been recorded.
- Depends on: FID-UX-008
- Acceptance: Keyboard-only and screen-reader walkthroughs recorded.
- Positive test: Keyboard-only sign-in completes.
- Negative test: No keyboard trap; focus never lands on a hidden element.
- Evidence: src/Fides.UI/Engine.fs; ui/index.html; tests/Fides.Tests/UiEngineTests.fs; tests/browser/ui-check.mjs; scripts/verify-ui-browser.sh
- Levels achieved: unit, browser-wasm
- Levels required: browser-wasm, manual-accessibility

**FID-UX-010** The UI MUST distinguish authentication failure (who you are could not be established), authorization denial (you are signed in but not permitted) and provider outage (try again later), each with its own wording and recovery action, derived from typed states and refusals.

- Priority: P1
- Owner: Fides.UI
- Status: implemented-unverified
- Change: added
- Source: WI-0022 phase 2E; Limen NotPermitted vs NotFound
- Rationale: Telling a denied user to "sign in again", or an outage victim that they are denied, misleads. Implemented by WI-0031 (2026-12-04): `FailureClass.ofCause` maps every callback outcome, session state, transport failure and refusal to exactly one class; the test reads the table in UI-REQUIREMENTS-AND-SCREENS.md section 3 so the document and the code cannot drift; each class has its own wording and recovery, shown in Chromium. Recorded as implemented-unverified, not verified, because FID-TEST-014 keeps every requirement in `requirements/ui-catalog.json` unverified until Dokimos accepts browser observations under `requirements/observations` (WI-0067); the unit and Chromium evidence above passes.
- Depends on: FID-UX-007
- Acceptance: A pure mapping from every state and refusal to one of the three classes, tested exhaustively.
- Positive test: Each refusal maps to its class.
- Negative test: No refusal maps to more than one class; `repository_access_denied` is authorization, not authentication; `provider_unavailable` is never shown as denial.
- Evidence: src/Fides.UI/Failures.fs; src/Fides.UI/Copy.fs; tests/Fides.Tests/UiFailureTests.fs; tests/Fides.Tests/UiEngineTests.fs; tests/browser/ui-check.mjs; scripts/verify-ui-browser.sh
- Levels achieved: unit, browser-wasm
- Levels required: unit, browser-wasm

**FID-UX-011** Folio MUST be used only where a printable security or administration document is actually required; none is required today.

- Priority: P3
- Owner: Owner decision
- Status: deferred
- Change: added
- Source: WI-0022 phase 2E; Folio 0.4.1 (print component system)
- Rationale: No printable document has been identified.
- Depends on: none
- Acceptance: Revisit when an audit export or recovery sheet is requested.
- Positive test: n/a until a document is required.
- Negative test: n/a: no document exists.
- Evidence: none
- Levels achieved: none
- Levels required: document

**FID-UX-012** Fides screens MUST present Aegis faults through Forma's fault components (`fault-blocking`, `fault-inline`, `fault-reference`, `recovery-actions`) once a browser Aegis sink exists; until then they present the client's typed states only.

- Priority: P2
- Owner: Fides.UI
- Status: blocked
- Change: added
- Source: DF-FIDES-2026-0009 item 5; Aegis has no browser sink
- Rationale: Consistent fault presentation across Echelon applications.
- Depends on: FID-UX-007
- Acceptance: Aegis browser sink released.
- Positive test: A classified client fault renders with its reference.
- Negative test: Fault details with secret context render redacted.
- Evidence: none
- Levels achieved: none
- Levels required: browser-wasm

**FID-UX-013** Sign-in and callback screens MUST NOT be framable (`frame-ancestors 'none'`), MUST reach the provider by top-level navigation (no embedded web view or iframe), and MUST show the provider's real address.

- Priority: P1
- Owner: Application
- Status: implemented-unverified
- Change: added
- Source: RFC 9700 section 4.15 (clickjacking); SEC-THR-121
- Rationale: Framed sign-in is a clickjacking and phishing vector. Implemented by WI-0031 (2026-12-04) for the Fides screens: `docs/client/UI.md` states the hosting policy; in Chromium the page is served with `frame-ancestors 'none'`, framing it is blocked, sign-in is a same-tab link to the provider and the provider's host is shown. Unverified because the acceptance is a header check on each consuming deployment, and nothing is deployed.
- Depends on: FID-UX-005
- Acceptance: Hosting guidance and a header check for each consuming application.
- Positive test: The callback page response carries `frame-ancestors 'none'`.
- Negative test: Embedding the callback page in a frame is blocked by the browser.
- Evidence: docs/client/UI.md; ui/index.html; src/Fides.UI/Engine.fs; tests/Fides.Tests/UiEngineTests.fs; tests/browser/ui-check.mjs; scripts/verify-ui-browser.sh
- Levels achieved: unit, browser-wasm
- Levels required: browser-wasm

**FID-UX-014** An application using Fides MUST ship a Content Security Policy that forbids inline and third-party script (`script-src 'self'` with hashes or nonces only, `object-src 'none'`, `base-uri 'none'`) and SHOULD enable Trusted Types.

- Priority: P0
- Owner: Application
- Status: implemented-unverified
- Change: added
- Source: DF-FIDES-2026-0015; SEC-THR-106
- Rationale: Every retention mode is readable by script in the origin; CSP is the main control. Implemented by WI-0031 (2026-12-04) for the Fides screens: `docs/client/UI.md` states the policy (`script-src 'self' 'wasm-unsafe-eval'`, `object-src 'none'`, `base-uri 'none'`, enforced Trusted Types with no policy); the WebAssembly screens run under it in Chromium and an injected inline script does not run. Unverified because each consumer's deployment must be checked before production, and nothing is deployed.
- Depends on: FID-CLI-002
- Acceptance: The client guide states the policy; each consumer's deployment is checked before production.
- Positive test: A Fides-using page works under the policy (WASM needs `'wasm-unsafe-eval'` only).
- Negative test: An injected inline script is blocked by the policy.
- Evidence: docs/client/UI.md; ui/index.html; tests/Fides.Tests/UiEngineTests.fs; tests/browser/ui-check.mjs; scripts/verify-ui-browser.sh
- Levels achieved: unit, browser-wasm
- Levels required: browser-wasm

**FID-UX-015** The UI SHOULD warn before a session reaches its maximum lifetime and MUST let the person re-authenticate without losing the current route.

- Priority: P2
- Owner: Fides.UI
- Status: implemented-unverified
- Change: added
- Source: WI-0022 phase 2E (session-expiration screens)
- Rationale: Unexpected sign-outs lose work. Implemented by WI-0031 (2026-12-04): a Limen schedule capability raises a non-modal warning `warnBeforeSeconds` before `maxLifetimeSeconds`; re-authenticating carries the current route through sign-in and returns to it; the record crossing the navigation holds no identity, so signing in as someone else returns only to the route; at the lifetime the session-expired screen is shown. Recorded as implemented-unverified, not verified, because FID-TEST-014 keeps every requirement in `requirements/ui-catalog.json` unverified until Dokimos accepts browser observations under `requirements/observations` (WI-0067); the unit and Chromium evidence above passes.
- Depends on: FID-SES-001, FID-UX-002
- Acceptance: Warning shown at a configurable lead time.
- Positive test: Warning appears and re-authentication resumes the route.
- Negative test: Re-authentication as a different principal does not resume the previous principal's unsaved data.
- Evidence: src/Fides.UI/Engine.fs; src/Fides.UI/Configuration.fs; ui/index.html; tests/Fides.Tests/UiEngineTests.fs; tests/browser/ui-check.mjs; scripts/verify-ui-browser.sh
- Levels achieved: unit, simulated-provider, browser-wasm
- Levels required: browser-wasm

## 16. Operational security (FID-OPS)

**FID-OPS-001** The client secret MUST be held only by reference in configuration and read from the secret store at runtime; a cached secret MUST expire within five minutes so rotation takes effect.

- Priority: P0
- Owner: Fides.Hosting
- Status: implemented-verified
- Change: added
- Source: DF-FIDES-2026-0005; FID-HOST-002
- Rationale: Secrets in configuration leak through deployment tooling.
- Depends on: FID-HOST-002
- Acceptance: Configuration rejects anything but a reference; the cache expires.
- Positive test: SecretsTests: the secret cache serves a warm secret until it expires.
- Negative test: ConfigurationTests: the configuration holds a secret reference, never a secret; SecretsTests: the secret cache does not keep a failure.
- Evidence: src/Fides.Hosting/SecretCache.fs; src/Fides/Configuration.fs; tests/Fides.Tests/ConfigurationTests.fs
- Levels achieved: unit
- Levels required: unit

**FID-OPS-002** Platform logs outside Fides's code (API Gateway access logs, Lambda platform lines) MUST NOT record headers, bodies or query strings.

- Priority: P0
- Owner: Fides.Hosting.Aws
- Status: implemented-verified
- Change: added
- Source: SEC-THR-113
- Rationale: The template's access log format holds only request id, route, status, latency and integration status; a test now pins exactly that set.
- Depends on: FID-EXC-005
- Acceptance: A template test asserts the access log format fields are exactly the allowed set.
- Positive test: The format holds the allowed fields.
- Negative test: Adding `$context.authorizer`, a header or a query field fails the test.
- Evidence: infrastructure/aws/fides-exchange.template.json (AccessLogSettings); tests/Fides.Hosting.Aws.Tests/OperationsTemplateTests.fs
- Levels achieved: unit
- Levels required: unit

**FID-OPS-003** Configuration faults and provider contract violations MUST raise an operator alarm, not only a log line.

- Priority: P1
- Owner: Fides.Hosting.Aws
- Status: implemented-verified
- Change: added
- Source: DF-FIDES-2026-0009; SEC-THR-115
- Rationale: `configuration_unavailable` means sign-in is down for everyone.
- Depends on: FID-EXC-005
- Acceptance: The template declares a metric filter and alarm on `FIDES.CONFIGURATION.UNAVAILABLE` and `FIDES.PROVIDER.CONTRACT_VIOLATION` (and on `FIDES.HOST.UNEXPECTED` and a burst of `FIDES.PROVIDER.UNAVAILABLE`), notifying an SNS topic.
- Positive test: OperationsTemplateTests: the template alarms on configuration faults and provider contract violations.
- Negative test: OperationsTemplateTests: a template without the filters, the alarms or a notification target fails.
- Evidence: infrastructure/aws/fides-exchange.template.json; tests/Fides.Hosting.Aws.Tests/OperationsTemplateTests.fs; docs/runbooks/provider-incident.md
- Levels achieved: unit
- Levels required: unit

**FID-OPS-004** Every audit line and Aegis fault MUST carry a correlation identifier (the platform request id), and every exchange response MUST return it in a header so a person's support reference can be traced.

- Priority: P1
- Owner: Fides.Hosting
- Status: implemented-verified
- Change: added
- Source: WI-0022 phase 2F (audit events with correlation identifiers)
- Rationale: Audit lines and Aegis faults carry the API Gateway request id as `correlationId`, and every response returns it as `X-Fides-Request-Id` (docs/architecture/EXCHANGE-PROTOCOL.md section 4.1).
- Depends on: FID-EXC-005
- Acceptance: Audit line and fault scope hold the id; response header `X-Fides-Request-Id`.
- Positive test: OperationalTests: the correlation id in the response header is the id in the audit line and in the Aegis fault.
- Negative test: OperationalTests: a correlation id the caller supplies is never trusted (no log injection); only a safe platform id is used.
- Evidence: src/Fides.Hosting/Host.fs; src/Fides.Hosting/Diagnostics.fs; src/Fides.Hosting.Aws/Translation.fs; src/Fides.Hosting.Aws/Function.fs; tests/Fides.Hosting.Aws.Tests/OperationalTests.fs
- Levels achieved: unit, emulated-host
- Levels required: unit, emulated-host

**FID-OPS-005** The exchange's API MUST enforce stage-level request throttling with operator-set rate and burst, and bounded log retention.

- Priority: P1
- Owner: Fides.Hosting.Aws
- Status: implemented-verified
- Change: added
- Source: WI-0022 phase 2F (rate limiting)
- Rationale: Bounds cost and pressure on GitHub.
- Depends on: FID-HOST-002
- Acceptance: Template parameters drive API Gateway throttling.
- Positive test: TemplateTests: the API uses payload format 2.0, TLS 1.2, throttling and bounded log retention.
- Negative test: The same test fails a template without throttling.
- Evidence: infrastructure/aws/fides-exchange.template.json; tests/Fides.Hosting.Aws.Tests/TemplateTests.fs
- Levels achieved: unit
- Levels required: unit

**FID-OPS-006** The exchange SHOULD limit requests per source and per application, and MUST NOT treat the `Origin` header as authentication of a caller.

- Priority: P2
- Owner: Fides.Hosting.Aws
- Status: blocked
- Change: added
- Source: SEC-THR-114
- Rationale: Non-browser callers can forge `Origin`; stage throttling is global. An API Gateway HTTP API cannot have an AWS WAF web ACL attached, so a per-source limit needs an edge in front of the API: an owner decision (WI-0058).
- Depends on: FID-OPS-005
- Acceptance: An optional WAF rate rule or equivalent documented and templated; threat model states the Origin limit.
- Positive test: Normal traffic passes (to be shown once the edge exists).
- Negative test: A burst from one source is limited while another source is served.
- Evidence: docs/hosting/AWS.md (Operating the exchange); docs/security/THREAT-MODEL.md (SEC-THR-114)
- Levels achieved: none
- Levels required: unit

**FID-OPS-007** Security audit events (sign-in success and refusal, refresh, revocation, repository-access denial) MUST record the principal (FID-IDN-003) when known, the application, the outcome and the correlation id, and nothing secret.

- Priority: P1
- Owner: Fides.Hosting
- Status: implemented-verified
- Change: added
- Source: WI-0022 phase 2F (audit events)
- Rationale: Incident response needs who, not only what.
- Depends on: FID-OPS-004, FID-IDN-003
- Acceptance: Audit record type extended; leak scans still pass.
- Positive test: OperationalTests: a sign-in audit names the provider-qualified principal, the application and the outcome.
- Negative test: OperationalTests: a refusal before identity is established names no principal; no secret, token, code or verifier appears in any log line or Aegis event for any operation.
- Evidence: src/Fides/Exchange.fs; src/Fides/Service.fs; src/Fides.Hosting/Host.fs; tests/Fides.Hosting.Aws.Tests/OperationalTests.fs
- Levels achieved: unit, emulated-host
- Levels required: unit, emulated-host

**FID-OPS-008** Configuration MUST be validated at start-up and a deployment MUST fail closed on any problem; loopback (`http://localhost`) redirects and origins MUST be refused unless the environment explicitly opts in.

- Priority: P0
- Owner: Fides.Core
- Status: implemented-verified
- Change: added
- Source: WI-0022 phase 2F (secure configuration, environment separation)
- Rationale: A permissive production configuration is a silent vulnerability.
- Depends on: FID-TB-003
- Acceptance: Parsing reports every problem; loopback needs `allowLoopback`.
- Positive test: ConfigurationTests: the acceptance fixture's configuration parses.
- Negative test: ConfigurationTests: loopback redirects and origins are allowed only when the configuration opts in.
- Evidence: src/Fides/Configuration.fs; src/Fides.Hosting.Aws/Program.fs; tests/Fides.Tests/ConfigurationTests.fs
- Levels achieved: unit
- Levels required: unit

**FID-OPS-009** Builds MUST use pinned dependencies, third-party actions pinned by commit SHA, and a dependency vulnerability check whose failure blocks release; each release MUST include a software bill of materials.

- Priority: P1
- Owner: Fides.Release
- Status: implemented-verified
- Change: added
- Source: WI-0022 phase 2F (supply chain); SEC-THR-116
- Rationale: Pinned NuGet versions and SDK, every workflow action pinned by commit SHA, a vulnerability gate in the release build and a weekly scan, and a CycloneDX SBOM in the release are in place and tested locally; the v0.3.0 release run (https://github.com/kemiller2002/fides/actions/runs/47077943600) passed the gate before packing and published the CycloneDX 6.3.2 SBOM, covered by the checksums, the manifest and the build-provenance attestation (WI-0060).
- Depends on: FID-CLI-004
- Acceptance: Workflows pinned by SHA; `dotnet list package --vulnerable` gate; SBOM asset in the release.
- Positive test: SupplyChainTests: every package reference is one exact version, every action is pinned by SHA, and the release builds the SBOM and covers it with checksums and attestation.
- Negative test: SupplyChainTests: the vulnerability gate fails a known-vulnerable package and anything it cannot prove clean; a floating version or an action pinned by tag is detected.
- Evidence: .github/workflows/release.yml; .github/workflows/vulnerability-scan.yml; scripts/check-vulnerabilities.sh; scripts/generate-sbom.sh; release/echelon.release-input.json; tests/Fides.Tests/SupplyChainTests.fs; docs/runbooks/rehearsals/2026-12-03-release-evidence.md
- Levels achieved: unit, integration
- Levels required: integration

**FID-OPS-010** Consumers MUST verify the Sigstore attestation and checksum of every Fides release asset before use; the install path (Conditor) MUST refuse an unverified asset.

- Priority: P1
- Owner: Fides.Release
- Status: implemented-unverified
- Change: added
- Source: DF-FIDES-2026-0006
- Rationale: scripts/verify-release-asset.sh refuses a modified asset and one whose attestation does not verify, and tests show it; every v0.3.0 release asset passed it or its attestation (docs/runbooks/rehearsals/2026-12-03-release-evidence.md); Conditor has not been shown installing the genuine and refusing a tampered Fides asset, which needs an owner-approved echelon-current set selecting Fides 0.3.0 (WI-0060).
- Depends on: FID-CLI-004
- Acceptance: Evidence from Conditor's refusal of a tampered Fides asset.
- Positive test: SupplyChainTests: a genuine, attested asset is accepted.
- Negative test: SupplyChainTests: a modified asset is refused before its attestation is consulted; an unattested or unlisted asset is refused.
- Evidence: scripts/verify-release-asset.sh; scripts/deploy-aws.sh; tests/Fides.Tests/SupplyChainTests.fs; .conditor/lock.json; docs/client/README.md; docs/runbooks/rehearsals/2026-12-03-release-evidence.md
- Levels achieved: unit, document
- Levels required: integration

**FID-OPS-011** The threat model MUST be maintained under Tutela's model and re-reviewed when a decision in it is accepted, when a provider or server-side component is added, and before the first production deployment.

- Priority: P1
- Owner: Fides.Governance
- Status: implemented-unverified
- Change: added
- Source: WI-0022 phase 2F (threat modeling)
- Rationale: A threat model is a living record.
- Depends on: FID-TB-001
- Acceptance: THREAT-MODEL.md reviewed by the owner.
- Positive test: RunbookTests: every threat in the model names requirements that exist.
- Negative test: RunbookTests: a threat naming an undeclared requirement is found.
- Evidence: docs/security/THREAT-MODEL.md; tests/Fides.Tests/RunbookTests.fs
- Levels achieved: document, unit
- Levels required: document, unit

**FID-OPS-012** Incident-response runbooks MUST exist for client-secret compromise, a leaked token class, a compromised release and a provider-side incident, each with detection signal, containment steps and the requirement it relies on.

- Priority: P1
- Owner: Operator
- Status: implemented-unverified
- Change: added
- Source: WI-0022 phase 2F (incident response)
- Rationale: Rotation under pressure fails without a rehearsed procedure. The runbooks exist and tests check their structure; none has been rehearsed (WI-0059).
- Depends on: FID-OPS-011
- Acceptance: Runbooks committed and rehearsed once in the test environment.
- Positive test: RunbookTests: a runbook exists for each incident class with a detection signal, containment steps and its requirements; a rehearsal record is the live evidence.
- Negative test: n/a: procedure; rehearsal evidence stands in.
- Evidence: docs/runbooks/README.md; docs/runbooks/client-secret-compromise.md; docs/runbooks/leaked-token-class.md; docs/runbooks/compromised-release.md; docs/runbooks/provider-incident.md; tests/Fides.Tests/RunbookTests.fs
- Levels achieved: document
- Levels required: document, live-provider

**FID-OPS-013** Every deployment MUST pass a smoke test (preflight from a registered origin, a refused unregistered origin, and one live sign-in) before it is relied on. The owner decided on 2026-11-10 to run a production environment only, without a separate test environment.

- Priority: P1
- Owner: Operator
- Status: implemented-unverified
- Change: added
- Source: DF-FIDES-2026-0005; FID-HOST-003 revision; owner decision of 2026-11-10 (production only)
- Rationale: The template has never been deployed. Without a test environment, the smoke test is the only check before relying on production. scripts/smoke-test.sh is run in tests against the real exchange code behind a local listener.
- Depends on: FID-HOST-003, FID-TEST-010
- Acceptance: `scripts/smoke-test.sh` (and `scripts/deploy-aws.sh check`) passes against the deployed exchange and a live sign-in succeeds; the result is recorded as evidence. The script is tested here; it waits for the operator to deploy (WI-0059).
- Positive test: Live sign-in succeeds.
- Negative test: Unregistered origin is refused live.
- Evidence: scripts/smoke-test.sh; scripts/deploy-aws.sh (check); tests/Fides.Hosting.Aws.Tests/SmokeTestScriptTests.fs
- Levels achieved: emulated-host
- Levels required: live-provider

**FID-OPS-014** Client-secret rotation MUST be possible without downtime (GitHub Apps allow a second client secret) and MUST be rehearsed in the test environment.

- Priority: P1
- Owner: Operator
- Status: implemented-unverified
- Change: added
- Source: WI-0022 phase 2F (secret rotation)
- Rationale: The documented procedure has never been run.
- Depends on: FID-OPS-001, FID-OPS-013
- Acceptance: Rehearsal record with no failed sign-in during the change.
- Positive test: Sign-in works throughout rotation.
- Negative test: After the old secret is deleted, the exchange stops using it within the cache lifetime.
- Evidence: docs/runbooks/client-secret-rotation.md; docs/hosting/AWS.md; scripts/smoke-test.sh (--repeat watches a rotation); tests/Fides.Tests/BindingKeyTests.fs (a client-secret rotation leaves sessions signed in, WI-0051); tests/Fides.Tests/TenantModelTests.fs and TenantExchangeTests.fs (a client-secret rotation leaves tenant proofs valid, WI-0062)
- Levels achieved: document
- Levels required: live-provider

## 17. Reliability and performance (FID-REL)

**FID-REL-001** The exchange SHOULD answer within these proposed targets, excluding GitHub's own time: p95 under 300 ms warm, p99 under 2 s including cold start; end-to-end sign-in p95 under 4 s. The targets need owner approval.

- Priority: P2
- Owner: Owner decision
- Status: blocked
- Change: added
- Source: WI-0022 phase 2G (explicit latency targets, proposed)
- Rationale: Without targets, regressions are invisible.
- Depends on: FID-OPS-013
- Acceptance: Owner approves the numbers; measured in the test environment.
- Positive test: Load test within targets.
- Negative test: n/a: a performance target, not a control.
- Evidence: none
- Levels achieved: none
- Levels required: live-provider

**FID-REL-002** The exchange SHOULD target 99.9% monthly availability (proposed for owner approval), and a signed-in person MUST keep working while the exchange is down until the access token expires.

- Priority: P2
- Owner: Owner decision
- Status: blocked
- Change: added
- Source: WI-0022 phase 2G (availability targets, proposed)
- Rationale: The stateless design keeps sessions alive through short outages.
- Depends on: FID-REL-001
- Acceptance: Owner approves; the second clause tested in the client.
- Positive test: Exchange down, valid access token: data operations continue.
- Negative test: Exchange down, token needing refresh: `provider_unavailable`, session kept, no grant.
- Evidence: none
- Levels achieved: none
- Levels required: unit, live-provider

**FID-REL-003** Provider failures MUST be classified deterministically: 5xx, 429, a 403 on the identity call, a timeout or a transport failure are `provider_unavailable`; unexpected shapes are `provider_contract_violation`.

- Priority: P0
- Owner: Fides.Core
- Status: implemented-verified
- Change: added
- Source: WI-0022 phase 2G (deterministic behaviour under provider failures)
- Rationale: Non-deterministic classification produces wrong UI and wrong retries.
- Depends on: FID-EXC-004
- Acceptance: Pure classification functions over HTTP outcomes.
- Positive test: ProviderTests: provider failures are outages.
- Negative test: ProviderTests: transport failures are outages.
- Evidence: src/Fides/GitHub.fs; tests/Fides.Tests/ProviderTests.fs
- Levels achieved: unit
- Levels required: unit

**FID-REL-004** Concurrent token requests in one client MUST share one refresh, across threads, and a refused refresh MUST adopt a newer sibling session before reporting `revoked`.

- Priority: P0
- Owner: Fides.Client
- Status: implemented-verified
- Change: added
- Source: WI-0017; WI-0022 phase 2G (concurrent refresh)
- Rationale: Refresh tokens are single use.
- Depends on: FID-CLI-001
- Acceptance: Exactly one refresh call for many concurrent callers.
- Positive test: ClientTests: concurrent token requests share one refresh.
- Negative test: ClientTests: a refused refresh adopts a session another tab already rotated instead of revoking.
- Evidence: src/Fides.Client/FidesClient.fs; tests/Fides.Tests/ClientTests.fs
- Levels achieved: unit
- Levels required: unit

**FID-REL-005** Cross-tab messages MUST name only what happened and MUST NOT carry a token; a `signed_in` message MUST only prompt a store read.

- Priority: P1
- Owner: Fides.Client
- Status: implemented-verified
- Change: added
- Source: WI-0022 phase 2G (browser-tab synchronization); SEC-THR-123
- Rationale: Messages are readable by every same-origin script.
- Depends on: FID-CLI-003
- Acceptance: Messages are `fides:<application>:<event>`.
- Positive test: ClientTests: cross-tab messages name what happened and never carry a token.
- Negative test: ClientTests: a message for another application is ignored.
- Evidence: src/Fides.Client/FidesClient.fs; tests/Fides.Tests/ClientTests.fs
- Levels achieved: unit
- Levels required: unit

**FID-REL-006** Token expiry MUST be evaluated on one clock: the client MUST derive the access-token deadline from the lifetime (`expires_in`) measured on its own clock at receipt, or correct for the exchange's clock, and MUST tolerate at least five minutes of browser clock skew.

- Priority: P0
- Owner: Fides.Client
- Status: implemented-verified
- Change: added
- Source: WI-0022 phase 2G (clock skew); SEC-THR-112
- Rationale: Violation: the exchange computes absolute expiries on its clock; the client compares them with the browser clock. Resolved by WI-0024 (2026-11-29).
- Depends on: FID-CLI-001
- Acceptance: Protocol carries a lifetime or server time; client tests with skewed clocks.
- Positive test: Browser 10 minutes fast: refresh happens at the right lifetime.
- Negative test: Browser 10 minutes slow: an expired token is never handed to Arca.
- Evidence: src/Fides/Protocol.fs (encodeGrantAt, decodeGrantReceivedAt); src/Fides/Service.fs; src/Fides.Client/Tokens.fs; src/Fides.Client/SignIn.fs; tests/Fides.Tests/ClientCorrectnessTests.fs; tests/Fides.Tests/ClientEndToEndTests.fs
- Levels achieved: unit, simulated-provider
- Levels required: unit, simulated-provider

**FID-REL-007** Expiry boundaries MUST be exact and fail closed: a token at its expiry instant is expired; the refresh margin applies before expiry; a refresh token at its expiry instant cannot be used.

- Priority: P1
- Owner: Fides.Client
- Status: implemented-verified
- Change: added
- Source: WI-0022 phase 2G (expiration boundaries)
- Rationale: `Tokens.decide` implements these comparisons; no test pins the boundary instants. Resolved by WI-0024 (2026-11-29).
- Depends on: FID-REL-006
- Acceptance: Boundary tests at expiry minus margin, expiry, and refresh expiry.
- Positive test: One tick before the margin: use the token.
- Negative test: At the refresh-token expiry instant: `expired`, no refresh call.
- Evidence: src/Fides.Client/Tokens.fs (decide, afterUnauthorized); tests/Fides.Tests/ClientCorrectnessTests.fs
- Levels achieved: unit
- Levels required: unit

**FID-REL-008** A pending sign-in's lifetime MUST be evaluated on the browser's clock only, and a pending sign-in dated in the future MUST be refused as expired.

- Priority: P1
- Owner: Fides.Client
- Status: implemented-verified
- Change: added
- Source: WI-0022 phase 2G (clock boundaries)
- Rationale: A future-dated pending record would extend its life.
- Depends on: FID-EXC-001
- Acceptance: Both pending and callback times come from the client clock port.
- Positive test: ClientAcceptanceTests `callback-succeeds`.
- Negative test: ClientTests: a pending sign-in from the future is refused as expired.
- Evidence: src/Fides.Client/SignIn.fs; tests/Fides.Tests/ClientTests.fs
- Levels achieved: unit
- Levels required: unit

**FID-REL-009** Timeouts and retries MUST be contractual and documented: each provider call times out at 10 s, the function at 15 s, the API integration at 20 s; the exchange MUST NOT retry a code exchange; refresh MAY be retried by the client only on a later token request.

- Priority: P1
- Owner: Fides.Hosting
- Status: implemented-unverified
- Change: added
- Source: WI-0022 phase 2G (timeout and retry contracts)
- Rationale: Values exist in code and template but are not stated in the protocol or tested together.
- Depends on: FID-REL-003
- Acceptance: EXCHANGE-PROTOCOL.md states them; a test asserts the ordering provider < function < integration.
- Positive test: A slow provider yields `provider_unavailable` within the function timeout.
- Negative test: A code exchange is attempted exactly once even when the provider times out.
- Evidence: src/Fides.Hosting.Aws/Function.fs; infrastructure/aws/fides-exchange.template.json
- Levels achieved: none
- Levels required: unit, emulated-host

**FID-REL-010** Recovery after any failure MUST NOT grant access without a valid token: during and after an outage the token provider MUST answer `provider_unavailable` until a refresh succeeds.

- Priority: P0
- Owner: Fides.Client
- Status: implemented-verified
- Change: added
- Source: WI-0022 phase 2G (graceful recovery without unauthorized access)
- Rationale: Implemented; the acceptance scenario `expired-session-outage` covers it under FID-CLI-003 but does not declare this requirement. Resolved by WI-0024 (2026-11-29).
- Depends on: FID-EXC-004
- Acceptance: A scenario declares FID-REL-010.
- Positive test: Recovery: the next token request after the outage refreshes and succeeds.
- Negative test: During the outage, no token is returned for an expired access token.
- Evidence: src/Fides.Client/FidesClient.fs; src/Fides.Client/Tokens.fs (afterUnauthorized); tests/Fides.Acceptance/Scenarios.fs (`expired-session-outage`, `unauthorized-outage`); tests/Fides.Tests/ClientCorrectnessTests.fs; tests/Fides.Tests/ClientEndToEndTests.fs
- Levels achieved: unit, simulated-provider
- Levels required: unit, simulated-provider

## 18. Central authority (FID-CEN)

Added by WI-0076 from the centralized launch priority (LAUNCH-01 to LAUNCH-13, intake INPUT-c841d5e2973613ed) and DF-FIDES-2026-0020. FID-CEN-001 to 018 are verified against the GitHub simulator and an in-memory or faked store only. Nothing here has run against real GitHub, real AWS or a real browser; FID-CEN-019 to 022 hold that gap, and FID-DATA-009 stays in force until FID-CEN-019 is met and the owner approves.

| Launch requirement | Requirements |
|---|---|
| LAUNCH-01 | FID-CEN-001, FID-CEN-002 |
| LAUNCH-02 | FID-CEN-003, FID-CEN-004 |
| LAUNCH-03 | FID-CEN-005, FID-CEN-006, FID-CEN-009 |
| LAUNCH-04 | FID-CEN-007, FID-CEN-008, FID-CEN-018 |
| LAUNCH-05 | FID-CEN-011, FID-CEN-013 |
| LAUNCH-06 | FID-CEN-012, FID-CEN-014 |
| LAUNCH-07 | FID-CEN-021 |
| LAUNCH-08 | FID-CEN-011, FID-CEN-014 |
| LAUNCH-09 | FID-CEN-008, FID-CEN-009, FID-CEN-010, FID-CEN-013 |
| LAUNCH-10 | FID-CEN-015, FID-CEN-016, FID-CEN-018 |
| LAUNCH-11 | FID-CEN-019, FID-CEN-020 |
| LAUNCH-12 | FID-CEN-017 |
| LAUNCH-13 | FID-CEN-022 |

**FID-CEN-001** Each environment MUST have exactly one Fides authority with one GitHub App and one upstream callback, `<issuer>/oauth2/callback`; registering a downstream application MUST NOT require a GitHub App, a GitHub callback or a GitHub secret of its own.

- Priority: P0
- Owner: Fides.Authority
- Status: implemented-verified
- Change: added
- Source: LAUNCH-01; DF-FIDES-2026-0020
- Rationale: GitHub allows ten callbacks per App; per-application Apps do not scale past that and scatter credentials.
- Depends on: FID-PRV-002
- Acceptance: Every authorization request sent to GitHub carries the one callback, whichever application began it.
- Positive test: Thirteen registered applications sign in through the same callback.
- Negative test: A GitHub callback for a sign-in this authority did not begin is refused.
- Evidence: src/Fides.Authority/Oidc.fs (authorize, callback); src/Fides.Authority/Registry.fs (callback); tests/Fides.Tests/Central/CentralOidcTests.fs (WI-0076)
- Levels achieved: unit, simulated-provider
- Levels required: unit, simulated-provider

**FID-CEN-002** The authority MUST serve only registered applications: a client is identified by an exact `client_id` and exact redirect URIs, and a registration that is malformed, duplicates an id, uses a non-HTTPS origin or shares an origin with another client MUST be refused at start-up.

- Priority: P0
- Owner: Fides.Authority
- Status: implemented-verified
- Change: added
- Source: LAUNCH-01, LAUNCH-06; DF-FIDES-2026-0020
- Rationale: An open redirector or a shared origin lets one application take another's codes and tokens.
- Depends on: FID-CEN-001
- Acceptance: An unknown client or redirect gets an error page, never a redirect.
- Positive test: A registered client with its exact redirect proceeds.
- Negative test: An unregistered client, an inexact redirect, a duplicate id and a shared origin are each refused.
- Evidence: src/Fides.Authority/Registry.fs (parseWith, clientOfOrigin); src/Fides.Authority/Oidc.fs; tests/Fides.Tests/Central/CentralOidcTests.fs (WI-0076)
- Levels achieved: unit, simulated-provider
- Levels required: unit, simulated-provider

**FID-CEN-003** The authority MUST implement the OpenID Connect authorization code flow for public clients with PKCE S256 only: discovery at `/.well-known/openid-configuration`, no implicit or hybrid response types, no client secret, single-use codes bound to client, redirect and verifier that expire within 60 seconds, and refusal of any duplicated parameter.

- Priority: P0
- Owner: Fides.Authority
- Status: implemented-verified
- Change: added
- Source: LAUNCH-02; DF-FIDES-2026-0020
- Rationale: A standard protocol lets applications use the flow without Fides-specific trust decisions; every downgrade is a known attack.
- Depends on: FID-CEN-002
- Acceptance: Discovery, authorize and token endpoints behave as the cited specifications require for the supported profile.
- Positive test: A code is redeemed once with its verifier.
- Negative test: Missing or plain PKCE, `response_type=token`, a replayed code, a wrong verifier, another client, an expired code and a duplicated parameter are each refused.
- Evidence: src/Fides.Authority/Oidc.fs (discovery, authorize, token'); src/Fides.Authority/Web.fs (pairs); tests/Fides.Tests/Central/CentralOidcTests.fs (WI-0076)
- Levels achieved: unit, simulated-provider
- Levels required: unit, simulated-provider

**FID-CEN-004** Tokens the authority issues MUST be RS256 JWTs signed with keys of at least 2048 bits whose public halves alone are published at the JWKS endpoint, and every token presented to the authority MUST be verified for signature, issuer, audience, type and expiry.

- Priority: P0
- Owner: Fides.Authority
- Status: implemented-verified
- Change: added
- Source: LAUNCH-02, LAUNCH-04; DF-FIDES-2026-0020
- Rationale: An unverified or mis-scoped token is a forged identity.
- Depends on: FID-CEN-003
- Acceptance: ID tokens carry `aud = client_id`; access tokens carry the gateway audience, `client_id` and `sid` and live five minutes.
- Positive test: The published keys verify an issued token.
- Negative test: A forged, altered, `alg=none`, wrong-type, wrong-audience, wrong-issuer or expired token is refused; the JWKS holds no private parameter.
- Evidence: src/Fides.Authority/Jose.fs; tests/Fides.Tests/Central/CentralOidcTests.fs (WI-0076)
- Levels achieved: unit, simulated-provider
- Levels required: unit, simulated-provider

**FID-CEN-005** A person signed in to the authority MUST be able to sign in to any other registered application, on any registered origin, without a further GitHub prompt, by top-level redirect only; the central session cookie MUST be host-only (`__Host-`), `HttpOnly`, `Secure` and `SameSite=Lax`.

- Priority: P0
- Owner: Fides.Authority
- Status: implemented-verified
- Change: added
- Source: LAUNCH-03; DF-FIDES-2026-0020
- Rationale: Single sign-on across domains cannot rely on third-party cookies; the cookie is the only browser-held session credential.
- Depends on: FID-CEN-003
- Acceptance: A second application completes sign-in with no request to GitHub.
- Positive test: A second application on another registrable domain signs in with one redirect.
- Negative test: Without the session cookie the second application is sent to GitHub; the cookie is never readable by script or sent to another host.
- Evidence: src/Fides.Authority/Sessions.fs; src/Fides.Authority/Oidc.fs (authorize); tests/Fides.Tests/Central/CentralSessionTests.fs; tests/Fides.Tests/Central/CentralClientTests.fs (WI-0076)
- Levels achieved: unit, simulated-provider
- Levels required: unit, simulated-provider

**FID-CEN-006** The upstream sign-in MUST be bound to the browser that began it and usable once, and a session identifier MUST be created only after GitHub has authenticated the person.

- Priority: P0
- Owner: Fides.Authority
- Status: implemented-verified
- Change: added
- Source: LAUNCH-03; DF-FIDES-2026-0020
- Rationale: Defends login CSRF and session fixation.
- Depends on: FID-CEN-005
- Acceptance: The upstream `state` is honoured only with the matching flow cookie, once.
- Positive test: The browser that began sign-in completes it.
- Negative test: Another browser's callback, a replayed callback and a pre-set session cookie are each refused or ignored.
- Evidence: src/Fides.Authority/Oidc.fs (callback); src/Fides.Authority/Sessions.fs (start); tests/Fides.Tests/Central/CentralSessionTests.fs (WI-0076)
- Levels achieved: unit, simulated-provider
- Levels required: unit, simulated-provider

**FID-CEN-007** GitHub access and refresh tokens and the App's client secret MUST stay on the server: the GitHub grant MUST be stored sealed (AES-256-GCM, bound to its session), the store MUST be keyed by digests of secrets rather than the secrets, and no response to a browser or application MUST contain a GitHub credential.

- Priority: P0
- Owner: Fides.Authority
- Status: implemented-verified
- Change: added
- Source: LAUNCH-04; DF-FIDES-2026-0020
- Rationale: The reason for the central authority: application browser code never holds a GitHub credential.
- Depends on: FID-CEN-005
- Acceptance: Every response of a full sign-in and gateway call is searched for the GitHub tokens.
- Positive test: Sign-in and data access work with only Fides tokens in the browser.
- Negative test: No GitHub token appears in any response body, header or redirect; a store dump holds no plaintext GitHub token or session key.
- Evidence: src/Fides.Authority/Records.fs (sealGrant, openGrant, digest); tests/Fides.Tests/Central/CentralOidcTests.fs; tests/Fides.Tests/Central/CentralGatewayTests.fs (WI-0076)
- Levels achieved: unit, simulated-provider
- Levels required: unit, simulated-provider

**FID-CEN-008** The authority MUST renew the GitHub user token on the server before it expires, spending each rotating GitHub refresh token at most once under concurrency.

- Priority: P0
- Owner: Fides.Authority
- Status: implemented-verified
- Change: added
- Source: LAUNCH-04, LAUNCH-09; DF-FIDES-2026-0020
- Rationale: GitHub refresh tokens are single-use; a double spend ends the grant.
- Depends on: FID-CEN-007
- Acceptance: Concurrent requests near expiry produce one renewal.
- Positive test: A gateway call after the GitHub token expires succeeds without the application noticing.
- Negative test: A second concurrent renewal waits and answers 503 with `Retry-After` rather than spending the refresh token again.
- Evidence: src/Fides.Authority/Sessions.fs (grant); tests/Fides.Tests/Central/CentralGatewayTests.fs (WI-0076)
- Levels achieved: unit, simulated-provider
- Levels required: unit, simulated-provider

**FID-CEN-009** Application credentials MUST be short-lived and bounded by the central session: refresh tokens rotate on every use, belong to one client, and reuse of a spent token MUST end its family; sessions MUST end at an idle limit and an absolute limit; `max_age` and `prompt=login` MUST force re-authentication at GitHub.

- Priority: P0
- Owner: Fides.Authority
- Status: implemented-verified
- Change: added
- Source: LAUNCH-03, LAUNCH-09; DF-FIDES-2026-0020
- Rationale: Bounds the damage of a stolen application credential.
- Depends on: FID-CEN-005
- Acceptance: Lifetimes come from the registration document with safe defaults (access 5 min, idle 8 h, absolute 24 h).
- Positive test: A refresh returns new tokens and a new refresh token.
- Negative test: A replayed refresh token ends the family; another client's refresh token is refused; idle and absolute expiry refuse refresh and gateway calls.
- Evidence: src/Fides.Authority/Oidc.fs (token'); src/Fides.Authority/Sessions.fs; tests/Fides.Tests/Central/CentralSessionTests.fs (WI-0076)
- Levels achieved: unit, simulated-provider
- Levels required: unit, simulated-provider

**FID-CEN-010** Logout MUST end the central session and every application credential derived from it at once, including unexpired access tokens; local sign-out MUST end one application's credentials only; revoking upstream consent MUST withdraw the grant at GitHub; a GitHub grant that cannot be renewed MUST end the session.

- Priority: P0
- Owner: Fides.Authority
- Status: implemented-verified
- Change: added
- Source: LAUNCH-09; DF-FIDES-2026-0020
- Rationale: Access tokens are checked against the live session on every gateway call, so revocation is immediate rather than bounded by token lifetime.
- Depends on: FID-CEN-009
- Acceptance: RP-initiated logout requires an `id_token_hint`; RFC 7009 revocation is served.
- Positive test: Logout in one application signs the person out of the other.
- Negative test: An unexpired access token is refused after logout; logout without a valid hint does not end a session.
- Evidence: src/Fides.Authority/Logout.fs (logout); src/Fides.Authority/Oidc.fs (revoke); tests/Fides.Tests/Central/CentralSessionTests.fs; tests/Fides.Tests/Central/CentralGatewayTests.fs; tests/Fides.Tests/Central/CentralClientTests.fs (WI-0076)
- Levels achieved: unit, simulated-provider
- Levels required: unit, simulated-provider

**FID-CEN-011** Repository operations MUST go through the Arca gateway at `<issuer>/arca`, which MUST call GitHub with the signed-in person's user token, never an installation token, and MUST NOT disclose that token to the caller.

- Priority: P0
- Owner: Fides.Authority
- Status: implemented-verified
- Change: added
- Source: LAUNCH-05, LAUNCH-08; DF-FIDES-2026-0020; DF-FIDES-2026-0019
- Rationale: GitHub remains the authority for what the person may do; Arca keeps its interface by pointing its API base at the gateway.
- Depends on: FID-CEN-007
- Acceptance: Arca's GitHub adapter works unchanged with `ApiBase = <issuer>/arca` and a Fides access token.
- Positive test: An application reads and writes its repository.
- Negative test: The response carries no GitHub credential; a request without a valid Fides access token is refused 401.
- Evidence: src/Fides.Authority/Gateway.fs; tests/Fides.Tests/Central/CentralGatewayTests.fs; tests/Fides.Tests/Central/CentralClientTests.fs (WI-0076)
- Levels achieved: unit, simulated-provider
- Levels required: unit, simulated-provider

**FID-CEN-012** The gateway MUST enforce application isolation on every operation: the token's registered client decides the repositories and actions (read or write) allowed, whatever the person may do at GitHub, and a token MUST be refused when presented from an origin that is not its client's.

- Priority: P0
- Owner: Fides.Authority
- Status: implemented-verified
- Change: added
- Source: LAUNCH-06; DF-FIDES-2026-0020; supersedes the mechanism of FID-DATA-009 once live-verified
- Rationale: With one shared App the person's GitHub token reaches every repository they can; isolation must therefore be enforced by the server on each call.
- Depends on: FID-CEN-011
- Acceptance: Policy is the intersection of the registration and GitHub's own answer.
- Positive test: An application with write access writes to its own repository.
- Negative test: Another application's repository, a write by a read-only client and a cross-origin use of a token are each refused 403 before GitHub is called.
- Evidence: src/Fides.Authority/Gateway.fs; src/Fides.Authority/Registry.fs (allowed); tests/Fides.Tests/Central/CentralGatewayTests.fs (WI-0076)
- Levels achieved: unit, simulated-provider
- Levels required: unit, simulated-provider

**FID-CEN-013** GitHub's refusals MUST stand: when GitHub denies the person or the grant has been withdrawn, the gateway MUST deny the operation and MUST NOT substitute other authority.

- Priority: P0
- Owner: Fides.Authority
- Status: implemented-verified
- Change: added
- Source: LAUNCH-05, LAUNCH-09; DF-FIDES-2026-0019
- Rationale: Membership and repository access change at GitHub and take effect on the next call.
- Depends on: FID-CEN-011
- Acceptance: GitHub 401/403/404 reach the application as denials.
- Positive test: A permitted person succeeds.
- Negative test: A person without write or read access, and a person whose authorization was withdrawn, are denied.
- Evidence: src/Fides.Authority/Gateway.fs; tests/Fides.Tests/Central/CentralGatewayTests.fs; tests/Fides.Tests/Central/CentralSessionTests.fs (WI-0076)
- Levels achieved: unit, simulated-provider
- Levels required: unit, simulated-provider

**FID-CEN-014** The gateway MUST forward only an allowlist of repository data operations (contents, git data, branches, commits, compare, rules, repository metadata and the caller's `/user`) with literal path segments, and MUST refuse everything else.

- Priority: P0
- Owner: Fides.Authority
- Status: implemented-verified
- Change: added
- Source: LAUNCH-06, LAUNCH-08; DF-FIDES-2026-0020
- Rationale: A generic proxy would expose administration, secrets and other repositories through path tricks.
- Depends on: FID-CEN-012
- Acceptance: Unlisted families, encoded separators, dot segments and absolute URLs are refused.
- Positive test: A contents read is forwarded.
- Negative test: Collaborator, hook, secret and organisation endpoints, `..` and `%2f` paths are refused without calling GitHub.
- Evidence: src/Fides.Authority/Gateway.fs (target); tests/Fides.Tests/Central/CentralGatewayTests.fs (WI-0076)
- Levels achieved: unit, simulated-provider
- Levels required: unit, simulated-provider

**FID-CEN-015** The authority MUST fail closed: when its session store or GitHub cannot be reached, no protected operation proceeds, no token is issued and no session is assumed.

- Priority: P0
- Owner: Fides.Authority
- Status: implemented-verified
- Change: added
- Source: LAUNCH-10; FID-REL-010
- Rationale: An outage must not become access.
- Depends on: FID-CEN-009
- Acceptance: Store failure answers 503; GitHub failure answers 502; neither consumes a credential.
- Positive test: Service resumes when the dependency returns, with the same refresh token.
- Negative test: During a store or GitHub outage sign-in, refresh and gateway calls are refused.
- Evidence: src/Fides.Authority/Sessions.fs; src/Fides.Hosting.Aws/DynamoStore.fs; tests/Fides.Tests/Central/CentralSessionTests.fs; tests/Fides.Hosting.Aws.Tests/CentralAwsTests.fs (WI-0076)
- Levels achieved: unit, simulated-provider
- Levels required: unit, simulated-provider

**FID-CEN-016** The AWS Lambda host MUST run the authority only when given both a registration document and a session table, and MUST keep session state in DynamoDB with conditional creation, atomic single-use take and expiry.

- Priority: P1
- Owner: Fides.Hosting.Aws
- Status: implemented-verified
- Change: added
- Source: LAUNCH-10; DF-FIDES-2026-0020
- Rationale: Reuses the existing Lambda and API Gateway host; DynamoDB is the smallest managed state that gives atomic single use.
- Depends on: FID-CEN-015
- Acceptance: A sign-in and a repository call run through the Lambda function, the store adapter and GitHub over HTTP.
- Positive test: The function serves discovery, sign-in and a gateway call.
- Negative test: A half-configured function refuses to start as an authority; an expired or already-taken record is missing.
- Evidence: src/Fides.Hosting.Aws/Function.fs (startup, handleCentral); src/Fides.Hosting.Aws/DynamoStore.fs; src/Fides.Hosting.Aws/Translation.fs; tests/Fides.Hosting.Aws.Tests/CentralAwsTests.fs (WI-0076)
- Levels achieved: unit, simulated-provider
- Levels required: unit, simulated-provider

**FID-CEN-017** The client library MUST offer a central client with the same interface as the exchange client that signs in through the authority, verifies the ID token's issuer, audience, nonce and expiry, keeps its session in tab storage only, renews before expiry once, and signs out through the authority.

- Priority: P0
- Owner: Fides.Client
- Status: implemented-verified
- Change: added
- Source: LAUNCH-12; DF-FIDES-2026-0020
- Rationale: Applications adopt the authority by changing configuration and one constructor.
- Depends on: FID-CEN-003, FID-CLI-001
- Acceptance: `CentralClient.create` yields a `FidesClient`.
- Positive test: An application signs in and reaches its data through the gateway; a second signs in with no GitHub prompt.
- Negative test: A callback with another state, and an ID token for another client, issuer or nonce, are refused.
- Evidence: src/Fides.Client/CentralClient.fs; tests/Fides.Tests/Central/CentralClientTests.fs (WI-0076)
- Levels achieved: unit, simulated-provider
- Levels required: unit, simulated-provider

**FID-CEN-018** The authority's AWS template MUST grant the function only its own table and its own secrets, route only the authority's paths, and embed no secret value.

- Priority: P0
- Owner: Fides.Hosting.Aws
- Status: implemented-verified
- Change: added
- Source: LAUNCH-04, LAUNCH-10
- Rationale: Least privilege for the component that holds every GitHub grant.
- Depends on: FID-CEN-016
- Acceptance: IAM statements name the table and three secret parameters; no wildcard resource.
- Positive test: The template declares the table with TTL and encryption.
- Negative test: A wildcard resource, an extra route or an inline secret fails the test.
- Evidence: infrastructure/aws/fides-authority.template.json; tests/Fides.Hosting.Aws.Tests/CentralAwsTests.fs (WI-0076)
- Levels achieved: unit
- Levels required: unit

**FID-CEN-019** Before the central authority serves any person other than the owner, FID-CEN-001 to 018 MUST be verified live: a real isolated test GitHub App with the single callback, the deployed AWS stack, two registered applications, cross-application isolation, logout, GitHub token renewal and withdrawal of authorization, with the evidence recorded and the owner's approval.

- Priority: P0
- Owner: Operator
- Status: blocked
- Change: added
- Source: LAUNCH-11; DF-FIDES-2026-0016; DF-FIDES-2026-0020
- Rationale: A property of real GitHub or real AWS is never verified by simulation. No test GitHub App, AWS account, domain or credentials were available to WI-0076.
- Depends on: FID-CEN-018
- Acceptance: docs/hosting/AWS-AUTHORITY.md live checklist completed with recorded evidence; owner approval recorded as a decision.
- Positive test: Two applications sign in through one live App and reach their own repositories.
- Negative test: Live: one application's token is refused on the other's repository; a logged-out token is refused; a withdrawn authorization is refused.
- Evidence: none
- Levels achieved: none
- Levels required: live-provider

**FID-CEN-020** The central sign-in, cross-application SSO and sign-out MUST be verified in a real browser with the client running as WebAssembly, including the cookie attributes the browser actually enforces.

- Priority: P0
- Owner: Fides.Client
- Status: implemented-unverified
- Change: added
- Source: LAUNCH-11, LAUNCH-12
- Rationale: Cookie prefixes, SameSite and cross-origin form posts are enforced by browsers, not by the simulator harness.
- Depends on: FID-CEN-017
- Acceptance: A browser run signs in to two origins and signs out of both.
- Positive test: Second origin signs in without a GitHub prompt.
- Negative test: Script cannot read the session cookie; a cross-origin token request from an unregistered origin fails.
- Evidence: src/Fides.Client/CentralClient.fs; tests/Fides.Tests/Central (in-process). scripts/verify-central-browser.sh passed in Chromium on 2026-12-22 with JavaScript clients through request routing: cookies, cross-site sign-on, isolation and logout, but not the WebAssembly client and not the browser's CORS enforcement
- Levels achieved: unit, simulated-provider
- Levels required: browser-wasm

**FID-CEN-021** Onboarding a customer organisation MUST use a separate installation of the shared App on selected repositories, and the authority MUST validate the installation-to-organisation mapping and carry the tenant in issued tokens before any customer organisation is served.

- Priority: P1
- Owner: Fides.Authority
- Status: missing
- Change: added
- Source: LAUNCH-07; FID-ORG
- Rationale: The first release enforces repository policy per application and relies on GitHub for per-person access; it carries no tenant claim and validates no installation mapping.
- Depends on: FID-CEN-012
- Acceptance: A tenant-qualified policy and its tests exist; two organisations are isolated live.
- Positive test: A member of organisation A reaches A's repository.
- Negative test: A member of A is refused on B's repository through the same application.
- Evidence: none
- Levels achieved: none
- Levels required: unit, simulated-provider, live-provider

**FID-CEN-022** Applications using the direct exchange MUST be migrated to the central authority by a versioned plan that preserves their repositories and state, revokes legacy grants, and retires the per-application exchange once no application depends on it.

- Priority: P1
- Owner: Fides.Governance
- Status: missing
- Change: added
- Source: LAUNCH-13
- Rationale: The exchange and the authority coexist in this release; only Chrona is integrated.
- Depends on: FID-CEN-019
- Acceptance: A migration plan is recorded and each application's cut-over is evidenced.
- Positive test: A migrated application keeps its data.
- Negative test: A legacy refresh token is refused after cut-over.
- Evidence: none
- Levels achieved: none
- Levels required: document, live-provider

**FID-CEN-023** When the ID token hint of a logout and the browser's central session belong to the same person, logout MUST end both sessions; when they belong to different people, logout MUST end the hint's session only, MUST ask before it ends the browser's session, and MUST NOT end that session without an explicit yes from the browser that holds it.

- Priority: P0
- Owner: Fides.Authority
- Status: implemented-verified
- Change: added
- Source: Owner approval, 2026-12-28; FID-CEN-010
- Rationale: The hint proves who asks and nothing about anyone else. Logout used to clear the browser's cookie whoever it belonged to: another person lost single sign-on without being asked, and the session behind the cookie lived on.
- Depends on: FID-CEN-005, FID-CEN-010, FID-CEN-015
- Acceptance: The question names the browser's own account and the application, and never the other person; the answer is a form post bound to the browser's session and to one question, works once and expires; a post from another site is refused; the return address is checked before the question and again after it; no keeps the session and the cookie; upstream consent is withdrawn only for the hint's person; a store failure is never answered as signed out.
- Positive test: Yes ends the browser's session and returns to the application; the same person's second session ends without a question.
- Negative test: A replayed, late, guessed or cross-site answer, or one without the session's cookie, ends nothing; markup in a name is shown as text.
- Evidence: src/Fides.Authority/Logout.fs; src/Fides.Authority/Web.fs (question, crossSite, text); src/Fides.Authority/Records.fs (Question); tests/Fides.Tests/Central/CentralSignOutTests.fs; tests/Fides.Tests/Central/CentralClientTests.fs; tests/Fides.Hosting.Aws.Tests/CentralAwsTests.fs; scripts/verify-central-browser.sh passed in Chromium on 2026-12-28 through request routing
- Levels achieved: unit, simulated-provider
- Levels required: unit, simulated-provider
