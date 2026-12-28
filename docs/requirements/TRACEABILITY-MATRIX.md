---
id: FIDES-TRACEABILITY-MATRIX
title: Fides requirement traceability matrix
status: draft
version: 0.3.0
created: 2026-11-09
updated: 2026-11-09
owners:
  - fides
related_documents:
  - docs/requirements/FIDES-REQUIREMENTS.md
  - docs/requirements/VERIFICATION-PLAN.md
tags: [requirements, traceability, verification]
provenance:
  contributions:
    EXE-20261109T142541284Z-a3f0d18d:
      operations: [created]
      at: 2026-11-09T14:44:51.093Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Fides requirements expansion and security architecture review (WI-0022)"
    EXE-20261109T154841724Z-a435eb94:
      operations: [modified]
      at: 2026-11-09T15:50:41.713Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Record the owner's acceptance of DF-FIDES-2026-0010..0015 on 2026-11-09 (WI-0023)"
    EXE-20261110T194345450Z-8d542457:
      operations: [modified]
      at: 2026-11-10T19:47:42.000Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Operator deployment script and production-only smoke-test requirement (WI-0041)"
    EXE-20261111T150817979Z-d906ff87:
      operations: [modified]
      at: 2026-11-11T15:13:11.644Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Shared Echelon GitHub App and command-line App creation (WI-0042, owner decision of 2026-11-11)"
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
      at: 2026-12-04T21:12:37.670Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Fides UI on Forma and Limen (WI-0031)"
---

# Fides requirement traceability matrix

Requirement to implementation to test, generated from
[`FIDES-REQUIREMENTS.md`](FIDES-REQUIREMENTS.md) by
`tests/Fides.Tests/RequirementsCatalogue.fs` (FID-TEST-005). The test suite
fails when this section differs from the catalogue. To regenerate after
editing the catalogue:

```bash
FIDES_REGENERATE_MATRIX=1 dotnet test tests/Fides.Tests -c Release --filter "FullyQualifiedName~RequirementsCatalogueTests"
```

Status meanings: `implemented-verified` means a test declares the
requirement (`[<Trait("Verifies", ID)>]`) and the achieved levels include
every required level; `implemented-unverified` means behaviour or a
document exists but the required evidence does not; `missing`, `blocked`
and `deferred` mean no implementation. A `live-provider` level is never
satisfied by the GitHub simulator.

<!-- matrix:start -->
<!-- Generated from docs/requirements/FIDES-REQUIREMENTS.md by tests/Fides.Tests/RequirementsCatalogue.fs. Do not edit by hand: run the tests with FIDES_REGENERATE_MATRIX=1. -->

## Summary by family and status

| Family | implemented-verified | implemented-unverified | missing | blocked | deferred | Total |
|---|---:|---:|---:|---:|---:|---:|
| Repository context | 3 | 0 | 0 | 0 | 0 | 3 |
| Trust boundaries | 6 | 0 | 0 | 0 | 0 | 6 |
| Provider model | 4 | 0 | 0 | 0 | 0 | 4 |
| Code-for-token exchange | 5 | 0 | 0 | 0 | 0 | 5 |
| Hosting | 5 | 0 | 0 | 0 | 0 | 5 |
| Client library | 4 | 0 | 0 | 0 | 0 | 4 |
| Verification obligations | 7 | 3 | 0 | 4 | 0 | 14 |
| A. Identity and authentication | 8 | 0 | 0 | 0 | 2 | 10 |
| A. Sessions | 5 | 4 | 0 | 1 | 0 | 10 |
| A. Non-human identities | 2 | 2 | 0 | 0 | 0 | 4 |
| B. Authorization | 2 | 2 | 7 | 0 | 0 | 11 |
| C. Data-layer security | 5 | 2 | 1 | 0 | 1 | 9 |
| D. Multi-organization | 3 | 1 | 0 | 0 | 3 | 7 |
| E. Application integration and UX | 1 | 12 | 0 | 1 | 1 | 15 |
| F. Operational security | 8 | 5 | 0 | 1 | 0 | 14 |
| G. Reliability and performance | 7 | 1 | 0 | 2 | 0 | 10 |
| H. Central authority | 19 | 1 | 2 | 1 | 0 | 23 |
| **Total** | 94 | 33 | 10 | 10 | 7 | 154 |

## Summary by family and priority

| Family | P0 | P1 | P2 | P3 | Total |
|---|---:|---:|---:|---:|---:|
| Repository context | 0 | 3 | 0 | 0 | 3 |
| Trust boundaries | 6 | 0 | 0 | 0 | 6 |
| Provider model | 2 | 1 | 1 | 0 | 4 |
| Code-for-token exchange | 4 | 1 | 0 | 0 | 5 |
| Hosting | 1 | 3 | 0 | 1 | 5 |
| Client library | 3 | 1 | 0 | 0 | 4 |
| Verification obligations | 9 | 5 | 0 | 0 | 14 |
| A. Identity and authentication | 4 | 2 | 2 | 2 | 10 |
| A. Sessions | 4 | 4 | 2 | 0 | 10 |
| A. Non-human identities | 0 | 3 | 1 | 0 | 4 |
| B. Authorization | 6 | 5 | 0 | 0 | 11 |
| C. Data-layer security | 7 | 0 | 2 | 0 | 9 |
| D. Multi-organization | 1 | 3 | 2 | 1 | 7 |
| E. Application integration and UX | 1 | 10 | 3 | 1 | 15 |
| F. Operational security | 3 | 10 | 1 | 0 | 14 |
| G. Reliability and performance | 4 | 4 | 2 | 0 | 10 |
| H. Central authority | 20 | 3 | 0 | 0 | 23 |
| **Total** | 75 | 58 | 16 | 5 | 154 |

## Summary by change

| Family | retained | revised | added | Total |
|---|---:|---:|---:|---:|
| Repository context | 3 | 0 | 0 | 3 |
| Trust boundaries | 5 | 1 | 0 | 6 |
| Provider model | 4 | 0 | 0 | 4 |
| Code-for-token exchange | 4 | 1 | 0 | 5 |
| Hosting | 4 | 1 | 0 | 5 |
| Client library | 3 | 1 | 0 | 4 |
| Verification obligations | 2 | 0 | 12 | 14 |
| A. Identity and authentication | 0 | 0 | 10 | 10 |
| A. Sessions | 0 | 0 | 10 | 10 |
| A. Non-human identities | 0 | 0 | 4 | 4 |
| B. Authorization | 0 | 0 | 11 | 11 |
| C. Data-layer security | 0 | 0 | 9 | 9 |
| D. Multi-organization | 0 | 0 | 7 | 7 |
| E. Application integration and UX | 0 | 0 | 15 | 15 |
| F. Operational security | 0 | 0 | 14 | 14 |
| G. Reliability and performance | 0 | 0 | 10 | 10 |
| H. Central authority | 0 | 0 | 23 | 23 |
| **Total** | 25 | 4 | 125 | 154 |

## Requirement to implementation to test

| Requirement | Priority | Owner | Status | Change | Evidence (implementation and tests) | Levels achieved | Levels required |
|---|---|---|---|---|---|---|---|
| FID-CTX-001 | P1 | Fides.Governance | implemented-verified | retained | PROJECT-CHARTER.md; tests/Fides.Tests/RepositoryContextTests.fs | unit | unit |
| FID-CTX-002 | P1 | Fides.Governance | implemented-verified | retained | tests/Fides.Tests/RepositoryContext.fs; tests/Fides.Tests/RepositoryContextTests.fs | unit | unit |
| FID-CTX-003 | P1 | Fides.Governance | implemented-verified | retained | tests/Fides.Tests/RepositoryContextTests.fs | unit | unit |
| FID-TB-001 | P0 | Fides.Governance | implemented-verified | retained | docs/architecture/TRUST-BOUNDARIES.md; docs/architecture/SECURITY-ARCHITECTURE.md; tests/Fides.Tests/TrustBoundaryModelTests.fs | document, unit | document, unit |
| FID-TB-002 | P0 | Fides.Governance | implemented-verified | retained | docs/architecture/TRUST-BOUNDARIES.md section 3; tests/Fides.Tests/SecretsTests.fs | document, unit | document, unit |
| FID-TB-003 | P0 | Fides.Core | implemented-verified | retained | src/Fides/Exchange.fs; src/Fides/Configuration.fs; tests/Fides.Tests/ExchangeSecurityTests.fs; tests/Fides.Tests/ConfigurationTests.fs | document, unit, simulated-provider | unit, simulated-provider |
| FID-TB-004 | P0 | Fides.Governance | implemented-verified | revised | docs/architecture/TRUST-BOUNDARIES.md section 5; docs/architecture/AUTHORIZATION-OWNERSHIP.md | document, unit, simulated-provider | document, unit |
| FID-TB-005 | P0 | Fides.Client | implemented-verified | retained | src/Fides.Client/FidesClient.fs; tests/Fides.Tests/ClientTests.fs; tests/Fides.Tests/Acceptance/ClientAcceptanceTests.fs | document, unit, simulated-provider | unit, simulated-provider |
| FID-TB-006 | P0 | Fides.Governance | implemented-verified | retained | research/decisions/DF-FIDES-2026-0007--what-github-proves-and-what-fides-owns.md | document, unit | document |
| FID-PRV-001 | P1 | Fides.Core | implemented-verified | retained | src/Fides/Provider.fs; tests/Fides.Tests/ProviderTests.fs | unit | unit |
| FID-PRV-002 | P0 | Fides.Core | implemented-verified | retained | src/Fides/GitHub.fs; tests/Fides.Tests/ProviderTests.fs | unit, simulated-provider | unit, simulated-provider |
| FID-PRV-003 | P0 | Fides.Core | implemented-verified | retained | src/Fides/GitHub.fs; tests/Fides.Tests/ProviderTests.fs; tests/Fides.Tests/ClientEndToEndTests.fs | unit, simulated-provider, browser-wasm | unit, simulated-provider |
| FID-PRV-004 | P2 | Fides.Core | implemented-verified | retained | src/Fides/Provider.fs; tests/Fides.Tests/ProviderCatalogTests.fs | unit | unit |
| FID-EXC-001 | P0 | Fides.Core | implemented-verified | retained | src/Fides/Exchange.fs; src/Fides/Pkce.fs; src/Fides.Client/SignIn.fs; tests/Fides.Tests/PkceTests.fs; tests/Fides.Tests/ExchangeSecurityT... | unit, simulated-provider, browser-wasm | unit, simulated-provider |
| FID-EXC-002 | P1 | Fides.Core | implemented-verified | retained | src/Fides/Effect.fs; tests/Fides.Tests/CoreBoundaryTests.fs | unit | unit |
| FID-EXC-003 | P0 | Fides.Core | implemented-verified | revised | src/Fides.Client/FidesClient.fs; tests/Fides.Tests/Acceptance/ClientAcceptanceTests.fs; tests/Fides.Tests/Acceptance/ExchangeAcceptanceTe... | unit, simulated-provider | unit, simulated-provider |
| FID-EXC-004 | P0 | Fides.Core | implemented-verified | retained | src/Fides/Exchange.fs; tests/Fides.Tests/Acceptance/ExchangeAcceptanceTests.fs; tests/Fides.Hosting.Aws.Tests/FunctionTests.fs | unit, simulated-provider, emulated-host | unit, simulated-provider |
| FID-EXC-005 | P0 | Fides.Hosting | implemented-verified | retained | src/Fides/Secrets.fs; src/Fides.Hosting/Diagnostics.fs; tests/Fides.Hosting.Aws.Tests/DiagnosticsTests.fs; tests/Fides.Tests/SecretsTests.fs | unit, simulated-provider, emulated-host | unit, emulated-host |
| FID-HOST-001 | P1 | Fides.Hosting | implemented-verified | retained | src/Fides/Service.fs; src/Fides.Hosting.Aws/Translation.fs; tests/Fides.Hosting.Aws.Tests/TranslationTests.fs | unit | unit |
| FID-HOST-002 | P1 | Fides.Hosting.Aws | implemented-verified | retained | src/Fides.Hosting.Aws; tests/Fides.Hosting.Aws.Tests/RuntimeEmulationTests.fs; tests/Fides.Hosting.Aws.Tests/SecretsTests.fs | unit, emulated-host | unit, emulated-host |
| FID-HOST-003 | P1 | Fides.Hosting.Aws | implemented-verified | revised | infrastructure/aws/fides-exchange.template.json; tests/Fides.Hosting.Aws.Tests/TemplateTests.fs | unit | unit |
| FID-HOST-004 | P3 | Fides.Hosting | implemented-verified | retained | tests/Fides.Acceptance/Conformance.fs; tests/Fides.Hosting.Aws.Tests/ConformanceTests.fs | unit, emulated-host | unit |
| FID-HOST-005 | P0 | Fides.Core | implemented-verified | retained | src/Fides/Service.fs; tests/Fides.Tests/ExchangeSecurityTests.fs; tests/Fides.Hosting.Aws.Tests/FunctionTests.fs | unit, simulated-provider, emulated-host | unit, emulated-host |
| FID-CLI-001 | P0 | Fides.Client | implemented-verified | retained | src/Fides.Client; src/Fides.Arca/TokenBridge.fs; tests/Fides.Client.Wasm; tests/Fides.Tests/ArcaBridgeTests.fs | unit, simulated-provider, browser-wasm | unit, browser-wasm |
| FID-CLI-002 | P0 | Fides.Client | implemented-verified | revised | src/Fides.Client/Model.fs; src/Fides.Client/FidesClient.fs; tests/Fides.Tests/ClientTests.fs | unit | unit |
| FID-CLI-003 | P0 | Fides.Client | implemented-verified | retained | src/Fides.Client/Model.fs; tests/Fides.Tests/ClientTests.fs; tests/Fides.Tests/Acceptance/ClientAcceptanceTests.fs | unit, simulated-provider | unit |
| FID-CLI-004 | P1 | Fides.Release | implemented-verified | retained | .github/workflows/release.yml; release/echelon.release-input.json; tests/Fides.Tests/ReleaseTests.fs | unit | unit |
| FID-TEST-001 | P0 | Fides.Governance | implemented-verified | retained | tests/Fides.Acceptance/Scenarios.fs; tests/Fides.Tests/Acceptance | unit, simulated-provider | simulated-provider |
| FID-TEST-002 | P1 | Fides.Hosting | implemented-verified | retained | tests/Fides.Acceptance/Conformance.fs | unit, emulated-host | emulated-host |
| FID-TEST-003 | P0 | Fides.Governance | implemented-verified | added | tests/Fides.Tests/RequirementsCatalogue.fs; tests/Fides.Tests/RequirementsCatalogueTests.fs | unit | unit |
| FID-TEST-004 | P0 | Fides.Governance | implemented-verified | added | tests/Fides.Tests/RequirementsCatalogueTests.fs | unit | unit |
| FID-TEST-005 | P1 | Fides.Governance | implemented-verified | added | docs/requirements/TRACEABILITY-MATRIX.md | unit | unit |
| FID-TEST-006 | P0 | Fides.Governance | implemented-unverified | added | tests/Fides.Tests/Adversarial/CrossTenantTests.fs (exchange, tenant view and Arca against simulated GitHub, WI-0027); tests/Fides.Tests/A... | unit, simulated-provider | simulated-provider, live-provider |
| FID-TEST-007 | P0 | Fides.Governance | implemented-unverified | added | tests/Fides.Tests/Adversarial/PrivilegeEscalationTests.fs (authority fields, tenant-context forgery, membership election and assignment p... | unit, simulated-provider | unit, simulated-provider, live-provider |
| FID-TEST-008 | P1 | Fides.Governance | implemented-verified | added | tests/Fides.Tests/Adversarial/MalformedInputTests.fs (seeded generators from tests/Fides.Tests/Adversarial/Generators.fs over every excha... | unit, simulated-provider | unit, simulated-provider |
| FID-TEST-009 | P0 | Fides.Governance | implemented-verified | added | tests/Fides.Tests/Adversarial/ArcaAccessTests.fs (Arca's GitHub adapter with a Fides token provider against simulated GitHub: NoToken, Ex... | unit, simulated-provider | unit, simulated-provider |
| FID-TEST-010 | P0 | Fides.Governance | blocked | added | none | none | live-provider |
| FID-TEST-011 | P0 | Fides.Governance | blocked | added | none | none | live-provider |
| FID-TEST-012 | P0 | Fides.Governance | blocked | added | none | none | live-provider |
| FID-TEST-013 | P1 | Fides.Governance | blocked | added | none | none | live-provider |
| FID-TEST-014 | P1 | Fides.Governance | implemented-unverified | added | .github/workflows/dokimos.yml; .github/workflows/requirement-verification.yml; scripts/verify-requirements.sh; requirements/ui-catalog.js... | document, unit, integration | integration |
| FID-IDN-001 | P0 | Fides.Core | implemented-verified | added | src/Fides/GitHub.fs; src/Fides/Protocol.fs; tests/Fides.Tests/ProviderTests.fs | unit, simulated-provider | unit, simulated-provider |
| FID-IDN-002 | P0 | Fides.Core | implemented-verified | added | src/Fides/Exchange.fs; src/Fides/GitHub.fs; tests/Fides.Tests/ProviderTests.fs | unit, simulated-provider | unit, simulated-provider |
| FID-IDN-003 | P1 | Fides.Client | implemented-verified | added | src/Fides/Provider.fs (Principal, Identity.principal); src/Fides/Protocol.fs; docs/client/README.md; tests/Fides.Tests/IdentityModelTests.fs | unit | unit |
| FID-IDN-004 | P0 | Fides.Client | implemented-verified | added | src/Fides.Client/FidesClient.fs (pendingKey); tests/Fides.Tests/ClientCorrectnessTests.fs | unit | unit |
| FID-IDN-005 | P0 | Fides.Client | implemented-verified | added | src/Fides.Client/FidesClient.fs; tests/Fides.Tests/ClientTests.fs | unit | unit |
| FID-IDN-006 | P3 | Fides.Core | deferred | added | none | none | unit, simulated-provider |
| FID-IDN-007 | P3 | Fides.Core | deferred | added | none | none | unit |
| FID-IDN-008 | P2 | Fides.Governance | implemented-verified | added | docs/client/README.md (Identity: principal, authentication time, recovery); docs/requirements/UI-REQUIREMENTS-AND-SCREENS.md (S5, S10); d... | document | document |
| FID-IDN-009 | P1 | Fides.Client | implemented-verified | added | src/Fides.Client/FidesClient.fs (signIn, completeCallback); tests/Fides.Tests/ClientCorrectnessTests.fs; tests/Fides.Tests/ClientEndToEnd... | unit, simulated-provider | unit, simulated-provider |
| FID-IDN-010 | P2 | Fides.Client | implemented-verified | added | src/Fides/Provider.fs (Identity.AuthenticatedAt, authenticatedWithin); src/Fides/Service.fs; src/Fides.Client/SignIn.fs; tests/Fides.Test... | unit | unit |
| FID-SES-001 | P1 | Fides.Client | implemented-verified | added | src/Fides.Client/Lifecycle.fs (SessionPolicy, Lifecycle.verdict); src/Fides.Client/FidesClient.fs (createWith: token, reportUnauthorized,... | unit | unit |
| FID-SES-002 | P2 | Fides.Client | implemented-verified | added | src/Fides.Client/Lifecycle.fs (SessionPolicy, Lifecycle.verdict); src/Fides.Client/FidesClient.fs (createWith: recordActivity, verdictFor... | unit | unit |
| FID-SES-003 | P1 | Fides.Client | implemented-unverified | added | src/Fides.Client/Lifecycle.fs (RefreshLock); src/Fides.Client/FidesClient.fs (createWith: acquireLock, refreshLocked); tests/Fides.Tests/... | unit | unit, browser-wasm |
| FID-SES-004 | P0 | Fides.Core | blocked | added | none | none | simulated-provider, live-provider |
| FID-SES-005 | P0 | Fides.Client | implemented-verified | added | src/Fides.Client/FidesClient.fs (reportUnauthorized); src/Fides.Client/Tokens.fs (afterUnauthorized); tests/Fides.Acceptance/Scenarios.fs... | unit, simulated-provider | unit, simulated-provider |
| FID-SES-006 | P0 | Fides.Client | implemented-unverified | added | src/Fides.Client/FidesClient.fs; tests/Fides.Tests/ClientTests.fs | unit | unit, live-provider |
| FID-SES-007 | P1 | Fides.Client | implemented-verified | added | src/Fides.Client/FidesClient.fs; tests/Fides.Tests/ClientTests.fs | unit | unit |
| FID-SES-008 | P0 | Fides.Client | implemented-unverified | added | docs/client/README.md; docs/architecture/EXCHANGE-PROTOCOL.md; research/decisions/DF-FIDES-2026-0019--sealed-refresh-cookie-design.md; sr... | document, unit, simulated-provider, emulated-host, browser-wasm | unit, simulated-provider, emulated-host, browser-wasm, live-provider |
| FID-SES-009 | P1 | Fides.Client | implemented-verified | added | src/Fides.Client/FidesClient.fs (restore); tests/Fides.Tests/ClientCorrectnessTests.fs | unit | unit |
| FID-SES-010 | P2 | Fides.Core | implemented-unverified | added | src/Fides/Exchange.fs (revokeWholeGrant); src/Fides/GrantBinding.fs (owns); src/Fides/GitHub.fs (grantRevocation, readGrantRevocation); s... | unit, simulated-provider, emulated-host | unit, simulated-provider, emulated-host, live-provider |
| FID-SVC-001 | P1 | Fides.Core | implemented-verified | added | src/Fides/ServiceIdentity.fs; tests/Fides.Tests/ServiceIdentityTests.fs; docs/architecture/SERVICE-IDENTITY.md | unit | unit |
| FID-SVC-002 | P1 | Fides.Core | implemented-unverified | added | src/Fides/ServiceIdentity.fs; tests/Fides.Tests/ServiceIdentityTests.fs; docs/architecture/SERVICE-IDENTITY.md | unit, simulated-provider | unit, simulated-provider, live-provider |
| FID-SVC-003 | P1 | Fides.Core | implemented-unverified | added | src/Fides/ServiceIdentity.fs; tests/Fides.Tests/ServiceIdentityTests.fs; docs/architecture/SERVICE-IDENTITY.md | unit, simulated-provider | unit, simulated-provider, live-provider |
| FID-SVC-004 | P2 | Fides.Core | implemented-verified | added | src/Fides/ServiceIdentity.fs; tests/Fides.Tests/ServiceIdentityTests.fs; docs/architecture/SERVICE-IDENTITY.md | unit | unit |
| FID-AUZ-001 | P0 | Fides.Governance | implemented-verified | added | docs/architecture/AUTHORIZATION-OWNERSHIP.md; docs/architecture/ENFORCEMENT-POINT-INVENTORY.md; tests/Fides.Tests/AuthorizationOwnershipT... | document, unit | document, unit |
| FID-AUZ-002 | P0 | Application | missing | added | none (the inventory documents the gap; it is not evidence of enforcement: docs/architecture/ENFORCEMENT-POINT-INVENTORY.md) | none | simulated-provider, live-provider |
| FID-AUZ-003 | P0 | Application | missing | added | none | none | unit |
| FID-AUZ-004 | P0 | Application | missing | added | none | none | live-provider |
| FID-AUZ-005 | P1 | Application | missing | added | none | none | unit |
| FID-AUZ-006 | P1 | Application | missing | added | none | none | live-provider |
| FID-AUZ-007 | P0 | Application | missing | added | none | none | unit, live-provider |
| FID-AUZ-008 | P1 | Fides.Core | implemented-verified | added | src/Fides/Exchange.fs (renew, requireRepository); src/Fides.Client/Tokens.fs; tests/Fides.Tests/ApplicationBindingTests.fs (WI-0025) | unit, simulated-provider | unit, simulated-provider |
| FID-AUZ-009 | P0 | Fides.Core | implemented-unverified | added | src/Fides/GrantBinding.fs; src/Fides/Exchange.fs; tests/Fides.Tests/ApplicationBindingTests.fs; tests/Fides.Tests/BindingKeyTests.fs (bin... | unit, simulated-provider | unit, simulated-provider, live-provider |
| FID-AUZ-010 | P1 | Operator | implemented-unverified | added | docs/hosting/AWS.md; scripts/deploy-aws.sh (manifest_json); tests/Fides.Hosting.Aws.Tests/TemplateTests.fs; tests/Fides.Tests/Authorizati... | document, unit | unit, live-provider |
| FID-AUZ-011 | P1 | Application | missing | added | none | none | live-provider |
| FID-DATA-001 | P0 | Fides.Arca | implemented-verified | added | src/Fides.Arca/TokenBridge.fs; tests/Fides.Tests/ArcaBridgeTests.fs | unit | unit |
| FID-DATA-002 | P0 | Arca | implemented-unverified | added | docs/architecture/SECURITY-ARCHITECTURE.md; docs/architecture/ENFORCEMENT-POINT-INVENTORY.md; tests/Fides.Tests/Adversarial/ArcaAccessTes... | document, simulated-provider | document, live-provider |
| FID-DATA-003 | P0 | Application | implemented-verified | added | src/Fides/Tenancy.fs; src/Fides/Exchange.fs; tests/Fides.Tests/TenantModelTests.fs (proof under current and previous binding keys, tamper... | unit, simulated-provider | unit, simulated-provider |
| FID-DATA-004 | P0 | Arca | implemented-unverified | added | src/Fides/Configuration.fs (tenants, tenantOverlaps); src/Fides/Tenancy.fs (permits); tests/Fides.Tests/TenantModelTests.fs; tests/Fides.... | unit, simulated-provider | live-provider |
| FID-DATA-005 | P2 | Strata | deferred | added | none | none | integration |
| FID-DATA-006 | P0 | Fides.Core | implemented-verified | added | src/Fides/Configuration.fs (clients, client, isolationDomain); src/Fides/Exchange.fs; tests/Fides.Tests/ApplicationBindingTests.fs (WI-00... | unit, simulated-provider | unit, simulated-provider |
| FID-DATA-007 | P2 | Arca | implemented-verified | added | src/Fides/Provider.fs (Principal); tests/Fides.Tests/AuthorizationOwnershipTests.fs; docs/architecture/ENFORCEMENT-POINT-INVENTORY.md | unit | unit |
| FID-DATA-008 | P0 | Fides.Core | implemented-verified | added | src/Fides/Exchange.fs; src/Fides/GitHub.fs (repositoryAccessRequest); tests/Fides.Tests/ApplicationBindingTests.fs (WI-0025) | unit | unit |
| FID-DATA-009 | P0 | Operator | missing | added | none | none | unit, live-provider |
| FID-ORG-001 | P1 | Application | implemented-verified | added | src/Fides/Provider.fs (OrganizationKey, Membership); src/Fides/Tenancy.fs; src/Fides/Configuration.fs (tenants); src/Fides/GitHub.fs (rea... | unit | unit |
| FID-ORG-002 | P1 | Application | implemented-verified | added | src/Fides/Provider.fs (OrganizationKey, Membership); src/Fides/Tenancy.fs; src/Fides/Exchange.fs (tenancy); src/Fides/GitHub.fs; tests/Fi... | unit, simulated-provider | unit |
| FID-ORG-003 | P1 | Application | implemented-unverified | added | src/Fides.Client/FidesClient.fs (SwitchOrganization, OnOrganizationChanged); src/Fides.Client/Organizations.fs; src/Fides/Exchange.fs (sw... | unit, simulated-provider, browser-wasm | unit, browser-wasm |
| FID-ORG-004 | P2 | Application | deferred | added | none | none | unit, live-provider |
| FID-ORG-005 | P3 | Application | deferred | added | none | none | unit |
| FID-ORG-006 | P2 | Application | deferred | added | none | none | unit, live-provider |
| FID-ORG-007 | P0 | Application | implemented-verified | added | src/Fides/Exchange.fs (tenancy, switch); src/Fides/Tenancy.fs (requested, verify); tests/Fides.Tests/TenantModelTests.fs; tests/Fides.Tes... | unit, simulated-provider | unit, simulated-provider |
| FID-UX-001 | P1 | Fides.Client | implemented-unverified | added | src/Fides.Client/FidesClient.fs (ClientPorts); scripts/verify-wasm.sh | browser-wasm | unit, browser-wasm |
| FID-UX-002 | P1 | Fides.Client | implemented-unverified | added | src/Fides.UI/Routes.fs; src/Fides.UI/Engine.fs; ui/routes.json; tests/Fides.Tests/UiEngineTests.fs; tests/browser/ui-check.mjs; scripts/v... | unit, simulated-provider, browser-wasm | browser-wasm |
| FID-UX-003 | P1 | Fides.UI | implemented-verified | added | ui/fides.brand.json; ui/fides.css; ui/index.html; scripts/build-ui.sh; tests/Fides.Tests/UiEngineTests.fs; tests/browser/ui-check.mjs; sc... | unit, browser-wasm | browser-wasm |
| FID-UX-004 | P2 | Fides.UI | implemented-unverified | added | ui/index.html; ui/fides-mark.svg; src/Fides.UI/Engine.fs; tests/Fides.Tests/UiEngineTests.fs; tests/browser/ui-check.mjs; scripts/verify-... | unit, browser-wasm | browser-wasm, manual-accessibility |
| FID-UX-005 | P1 | Fides.UI | implemented-unverified | added | src/Fides.UI/Engine.fs; ui/index.html; tests/Fides.Tests/UiEngineTests.fs; tests/browser/ui-check.mjs; scripts/verify-ui-browser.sh | unit, simulated-provider, browser-wasm | browser-wasm |
| FID-UX-006 | P1 | Fides.UI | implemented-unverified | added | ui/index.html; ui/fides.css; src/Fides.UI/Engine.fs; tests/Fides.Tests/UiEngineTests.fs; tests/browser/ui-check.mjs; scripts/verify-ui-br... | unit, browser-wasm | browser-wasm |
| FID-UX-007 | P1 | Fides.UI | implemented-unverified | added | src/Fides.UI/Failures.fs; src/Fides.UI/Copy.fs; ui/index.html; tests/Fides.Tests/UiFailureTests.fs; tests/Fides.Tests/UiEngineTests.fs; t... | unit, browser-wasm | browser-wasm |
| FID-UX-008 | P1 | Fides.UI | implemented-unverified | added | ui/index.html; ui/fides.css; tests/browser/ui-check.mjs; scripts/verify-ui-browser.sh | browser-wasm | browser-wasm, manual-accessibility |
| FID-UX-009 | P1 | Fides.UI | implemented-unverified | added | src/Fides.UI/Engine.fs; ui/index.html; tests/Fides.Tests/UiEngineTests.fs; tests/browser/ui-check.mjs; scripts/verify-ui-browser.sh | unit, browser-wasm | browser-wasm, manual-accessibility |
| FID-UX-010 | P1 | Fides.UI | implemented-unverified | added | src/Fides.UI/Failures.fs; src/Fides.UI/Copy.fs; tests/Fides.Tests/UiFailureTests.fs; tests/Fides.Tests/UiEngineTests.fs; tests/browser/ui... | unit, browser-wasm | unit, browser-wasm |
| FID-UX-011 | P3 | Owner decision | deferred | added | none | none | document |
| FID-UX-012 | P2 | Fides.UI | blocked | added | none | none | browser-wasm |
| FID-UX-013 | P1 | Application | implemented-unverified | added | docs/client/UI.md; ui/index.html; src/Fides.UI/Engine.fs; tests/Fides.Tests/UiEngineTests.fs; tests/browser/ui-check.mjs; scripts/verify-... | unit, browser-wasm | browser-wasm |
| FID-UX-014 | P0 | Application | implemented-unverified | added | docs/client/UI.md; ui/index.html; tests/Fides.Tests/UiEngineTests.fs; tests/browser/ui-check.mjs; scripts/verify-ui-browser.sh | unit, browser-wasm | browser-wasm |
| FID-UX-015 | P2 | Fides.UI | implemented-unverified | added | src/Fides.UI/Engine.fs; src/Fides.UI/Configuration.fs; ui/index.html; tests/Fides.Tests/UiEngineTests.fs; tests/browser/ui-check.mjs; scr... | unit, simulated-provider, browser-wasm | browser-wasm |
| FID-OPS-001 | P0 | Fides.Hosting | implemented-verified | added | src/Fides.Hosting/SecretCache.fs; src/Fides/Configuration.fs; tests/Fides.Tests/ConfigurationTests.fs | unit | unit |
| FID-OPS-002 | P0 | Fides.Hosting.Aws | implemented-verified | added | infrastructure/aws/fides-exchange.template.json (AccessLogSettings); tests/Fides.Hosting.Aws.Tests/OperationsTemplateTests.fs | unit | unit |
| FID-OPS-003 | P1 | Fides.Hosting.Aws | implemented-verified | added | infrastructure/aws/fides-exchange.template.json; tests/Fides.Hosting.Aws.Tests/OperationsTemplateTests.fs; docs/runbooks/provider-inciden... | unit | unit |
| FID-OPS-004 | P1 | Fides.Hosting | implemented-verified | added | src/Fides.Hosting/Host.fs; src/Fides.Hosting/Diagnostics.fs; src/Fides.Hosting.Aws/Translation.fs; src/Fides.Hosting.Aws/Function.fs; tes... | unit, emulated-host | unit, emulated-host |
| FID-OPS-005 | P1 | Fides.Hosting.Aws | implemented-verified | added | infrastructure/aws/fides-exchange.template.json; tests/Fides.Hosting.Aws.Tests/TemplateTests.fs | unit | unit |
| FID-OPS-006 | P2 | Fides.Hosting.Aws | blocked | added | docs/hosting/AWS.md (Operating the exchange); docs/security/THREAT-MODEL.md (SEC-THR-114) | none | unit |
| FID-OPS-007 | P1 | Fides.Hosting | implemented-verified | added | src/Fides/Exchange.fs; src/Fides/Service.fs; src/Fides.Hosting/Host.fs; tests/Fides.Hosting.Aws.Tests/OperationalTests.fs | unit, emulated-host | unit, emulated-host |
| FID-OPS-008 | P0 | Fides.Core | implemented-verified | added | src/Fides/Configuration.fs; src/Fides.Hosting.Aws/Program.fs; tests/Fides.Tests/ConfigurationTests.fs | unit | unit |
| FID-OPS-009 | P1 | Fides.Release | implemented-verified | added | .github/workflows/release.yml; .github/workflows/vulnerability-scan.yml; scripts/check-vulnerabilities.sh; scripts/generate-sbom.sh; rele... | unit, integration | integration |
| FID-OPS-010 | P1 | Fides.Release | implemented-unverified | added | scripts/verify-release-asset.sh; scripts/deploy-aws.sh; tests/Fides.Tests/SupplyChainTests.fs; .conditor/lock.json; docs/client/README.md... | unit, document | integration |
| FID-OPS-011 | P1 | Fides.Governance | implemented-unverified | added | docs/security/THREAT-MODEL.md; tests/Fides.Tests/RunbookTests.fs | document, unit | document, unit |
| FID-OPS-012 | P1 | Operator | implemented-unverified | added | docs/runbooks/README.md; docs/runbooks/client-secret-compromise.md; docs/runbooks/leaked-token-class.md; docs/runbooks/compromised-releas... | document | document, live-provider |
| FID-OPS-013 | P1 | Operator | implemented-unverified | added | scripts/smoke-test.sh; scripts/deploy-aws.sh (check); tests/Fides.Hosting.Aws.Tests/SmokeTestScriptTests.fs | emulated-host | live-provider |
| FID-OPS-014 | P1 | Operator | implemented-unverified | added | docs/runbooks/client-secret-rotation.md; docs/hosting/AWS.md; scripts/smoke-test.sh (--repeat watches a rotation); tests/Fides.Tests/Bind... | document | live-provider |
| FID-REL-001 | P2 | Owner decision | blocked | added | none | none | live-provider |
| FID-REL-002 | P2 | Owner decision | blocked | added | none | none | unit, live-provider |
| FID-REL-003 | P0 | Fides.Core | implemented-verified | added | src/Fides/GitHub.fs; tests/Fides.Tests/ProviderTests.fs | unit | unit |
| FID-REL-004 | P0 | Fides.Client | implemented-verified | added | src/Fides.Client/FidesClient.fs; tests/Fides.Tests/ClientTests.fs | unit | unit |
| FID-REL-005 | P1 | Fides.Client | implemented-verified | added | src/Fides.Client/FidesClient.fs; tests/Fides.Tests/ClientTests.fs | unit | unit |
| FID-REL-006 | P0 | Fides.Client | implemented-verified | added | src/Fides/Protocol.fs (encodeGrantAt, decodeGrantReceivedAt); src/Fides/Service.fs; src/Fides.Client/Tokens.fs; src/Fides.Client/SignIn.f... | unit, simulated-provider | unit, simulated-provider |
| FID-REL-007 | P1 | Fides.Client | implemented-verified | added | src/Fides.Client/Tokens.fs (decide, afterUnauthorized); tests/Fides.Tests/ClientCorrectnessTests.fs | unit | unit |
| FID-REL-008 | P1 | Fides.Client | implemented-verified | added | src/Fides.Client/SignIn.fs; tests/Fides.Tests/ClientTests.fs | unit | unit |
| FID-REL-009 | P1 | Fides.Hosting | implemented-unverified | added | src/Fides.Hosting.Aws/Function.fs; infrastructure/aws/fides-exchange.template.json | none | unit, emulated-host |
| FID-REL-010 | P0 | Fides.Client | implemented-verified | added | src/Fides.Client/FidesClient.fs; src/Fides.Client/Tokens.fs (afterUnauthorized); tests/Fides.Acceptance/Scenarios.fs (`expired-session-ou... | unit, simulated-provider | unit, simulated-provider |
| FID-CEN-001 | P0 | Fides.Authority | implemented-verified | added | src/Fides.Authority/Oidc.fs (authorize, callback); src/Fides.Authority/Registry.fs (callback); tests/Fides.Tests/Central/CentralOidcTests... | unit, simulated-provider | unit, simulated-provider |
| FID-CEN-002 | P0 | Fides.Authority | implemented-verified | added | src/Fides.Authority/Registry.fs (parseWith, clientOfOrigin); src/Fides.Authority/Oidc.fs; tests/Fides.Tests/Central/CentralOidcTests.fs (... | unit, simulated-provider | unit, simulated-provider |
| FID-CEN-003 | P0 | Fides.Authority | implemented-verified | added | src/Fides.Authority/Oidc.fs (discovery, authorize, token'); src/Fides.Authority/Web.fs (pairs); tests/Fides.Tests/Central/CentralOidcTest... | unit, simulated-provider | unit, simulated-provider |
| FID-CEN-004 | P0 | Fides.Authority | implemented-verified | added | src/Fides.Authority/Jose.fs; tests/Fides.Tests/Central/CentralOidcTests.fs (WI-0076) | unit, simulated-provider | unit, simulated-provider |
| FID-CEN-005 | P0 | Fides.Authority | implemented-verified | added | src/Fides.Authority/Sessions.fs; src/Fides.Authority/Oidc.fs (authorize); tests/Fides.Tests/Central/CentralSessionTests.fs; tests/Fides.T... | unit, simulated-provider | unit, simulated-provider |
| FID-CEN-006 | P0 | Fides.Authority | implemented-verified | added | src/Fides.Authority/Oidc.fs (callback); src/Fides.Authority/Sessions.fs (start); tests/Fides.Tests/Central/CentralSessionTests.fs (WI-0076) | unit, simulated-provider | unit, simulated-provider |
| FID-CEN-007 | P0 | Fides.Authority | implemented-verified | added | src/Fides.Authority/Records.fs (sealGrant, openGrant, digest); tests/Fides.Tests/Central/CentralOidcTests.fs; tests/Fides.Tests/Central/C... | unit, simulated-provider | unit, simulated-provider |
| FID-CEN-008 | P0 | Fides.Authority | implemented-verified | added | src/Fides.Authority/Sessions.fs (grant); tests/Fides.Tests/Central/CentralGatewayTests.fs (WI-0076) | unit, simulated-provider | unit, simulated-provider |
| FID-CEN-009 | P0 | Fides.Authority | implemented-verified | added | src/Fides.Authority/Oidc.fs (token'); src/Fides.Authority/Sessions.fs; tests/Fides.Tests/Central/CentralSessionTests.fs (WI-0076) | unit, simulated-provider | unit, simulated-provider |
| FID-CEN-010 | P0 | Fides.Authority | implemented-verified | added | src/Fides.Authority/Logout.fs (logout); src/Fides.Authority/Oidc.fs (revoke); tests/Fides.Tests/Central/CentralSessionTests.fs; tests/Fid... | unit, simulated-provider | unit, simulated-provider |
| FID-CEN-011 | P0 | Fides.Authority | implemented-verified | added | src/Fides.Authority/Gateway.fs; tests/Fides.Tests/Central/CentralGatewayTests.fs; tests/Fides.Tests/Central/CentralClientTests.fs (WI-0076) | unit, simulated-provider | unit, simulated-provider |
| FID-CEN-012 | P0 | Fides.Authority | implemented-verified | added | src/Fides.Authority/Gateway.fs; src/Fides.Authority/Registry.fs (allowed); tests/Fides.Tests/Central/CentralGatewayTests.fs (WI-0076) | unit, simulated-provider | unit, simulated-provider |
| FID-CEN-013 | P0 | Fides.Authority | implemented-verified | added | src/Fides.Authority/Gateway.fs; tests/Fides.Tests/Central/CentralGatewayTests.fs; tests/Fides.Tests/Central/CentralSessionTests.fs (WI-0076) | unit, simulated-provider | unit, simulated-provider |
| FID-CEN-014 | P0 | Fides.Authority | implemented-verified | added | src/Fides.Authority/Gateway.fs (target); tests/Fides.Tests/Central/CentralGatewayTests.fs (WI-0076) | unit, simulated-provider | unit, simulated-provider |
| FID-CEN-015 | P0 | Fides.Authority | implemented-verified | added | src/Fides.Authority/Sessions.fs; src/Fides.Hosting.Aws/DynamoStore.fs; tests/Fides.Tests/Central/CentralSessionTests.fs; tests/Fides.Host... | unit, simulated-provider | unit, simulated-provider |
| FID-CEN-016 | P1 | Fides.Hosting.Aws | implemented-verified | added | src/Fides.Hosting.Aws/Function.fs (startup, handleCentral); src/Fides.Hosting.Aws/DynamoStore.fs; src/Fides.Hosting.Aws/Translation.fs; t... | unit, simulated-provider | unit, simulated-provider |
| FID-CEN-017 | P0 | Fides.Client | implemented-verified | added | src/Fides.Client/CentralClient.fs; tests/Fides.Tests/Central/CentralClientTests.fs (WI-0076) | unit, simulated-provider | unit, simulated-provider |
| FID-CEN-018 | P0 | Fides.Hosting.Aws | implemented-verified | added | infrastructure/aws/fides-authority.template.json; tests/Fides.Hosting.Aws.Tests/CentralAwsTests.fs (WI-0076) | unit | unit |
| FID-CEN-019 | P0 | Operator | blocked | added | none | none | live-provider |
| FID-CEN-020 | P0 | Fides.Client | implemented-unverified | added | src/Fides.Client/CentralClient.fs; tests/Fides.Tests/Central (in-process). scripts/verify-central-browser.sh passed in Chromium on 2026-1... | unit, simulated-provider | browser-wasm |
| FID-CEN-021 | P1 | Fides.Authority | missing | added | none | none | unit, simulated-provider, live-provider |
| FID-CEN-022 | P1 | Fides.Governance | missing | added | none | none | document, live-provider |
| FID-CEN-023 | P0 | Fides.Authority | implemented-verified | added | src/Fides.Authority/Logout.fs; src/Fides.Authority/Web.fs (question, crossSite, text); src/Fides.Authority/Records.fs (Question); tests/F... | unit, simulated-provider | unit, simulated-provider |
<!-- matrix:end -->
