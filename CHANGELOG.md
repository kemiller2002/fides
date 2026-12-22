# Changelog

## 0.4.0 (2026-12-22)

Adds the central authority (DF-FIDES-2026-0020, FID-CEN): one GitHub App and
one GitHub callback per environment, with applications registered at Fides
instead of at GitHub. Additive: the exchange, its protocol and its client are
unchanged. Verified against the GitHub simulator, a faked DynamoDB and a real
Chromium only. It has not run against real GitHub or AWS, so the owner-only
restriction of DF-FIDES-2026-0016 stays in force (FID-CEN-019).

### Added

- `EchelonFoundry.Fides.Authority`, a new package: an OpenID Connect provider
  for public clients (authorization code with PKCE S256, discovery, JWKS,
  RS256, rotating refresh tokens with reuse detection, RP-initiated logout,
  revocation), central sessions in a host-only HttpOnly cookie, GitHub
  credentials sealed on the server and renewed there, and the Arca gateway at
  `<issuer>/arca`, which confines each application to the repositories and
  actions its registration lists and calls GitHub as the signed-in person.
- `Fides.Client`: `CentralClient.create`, the same `FidesClient` interface
  over the authority. Its host posts form-encoded requests to the issuer.
- `Fides.Hosting`: `Host.handleCentral`; `Effect` gains a `Store` operation
  that hosts without an authority answer with `StoreFailed`.
- `Fides.Hosting.Aws`: the function runs as the authority when
  `FIDES_AUTHORITY_CONFIGURATION` and `FIDES_AUTHORITY_TABLE` are set, with
  session state in DynamoDB. Template
  `infrastructure/aws/fides-authority.template.json`; instructions in
  `docs/hosting/AWS-AUTHORITY.md`.
- `scripts/verify-central-browser.sh`: cross-site sign-on, isolation and
  logout in a real Chromium.

### Upgrade notes

- Nothing changes for an application that stays on the exchange.
- To move an application: register it in the authority's configuration, use
  `CentralClient.create`, and set Arca's GitHub `ApiBase` to `<issuer>/arca`.
  See `docs/architecture/CENTRAL-AUTHORITY.md`.

### Not done

- Live verification (FID-CEN-019), the WebAssembly client in a browser
  (FID-CEN-020), organisation tenancy (FID-CEN-021) and migration of the
  remaining applications (FID-CEN-022).

## 0.3.0 (2026-12-03)

The first release since 0.2.0 (protocol 1.2.0). It carries the exchange and
client protocol from 1.2.0 to 3.0.0, the tenant model, sign out everywhere,
the sealed refresh cookie, the service identity contract and the supply-chain
controls. Nothing in it has been deployed; the live checks each item still
needs are named in its entry below.

### Breaking changes and upgrade notes

Read these before moving an exchange or an application from 0.2.0.

- **Licence.** 0.3.0 is the first release published under the PolyForm
  Noncommercial License 1.0.0 (`PackageLicenseExpression`
  `PolyForm-Noncommercial-1.0.0` on every package). 0.2.0 carried no licence.
- **Protocol 2.0.0 (breaking).** Refresh tokens are application-bound and
  opaque. Bare 1.x refresh tokens and a `/v1/revoke` without `refreshToken`
  are refused by default; `"unboundGrants": "accept"` keeps them for a
  migration window. New refusal `grant_not_bound` (403).
- **Protocol 2.4.0 (breaking for operators).** The exchange configuration
  requires `bindingKey`, and the AWS template the parameter
  `BindingKeySecretArn`. Create the secret before deploying
  (`scripts/deploy-aws.sh` does it on first use). Bound refresh tokens made
  before 2.4.0 (`fgb1.`) are refused once, so those sessions sign in again.
- **Protocol 2.5.0.** Tenant-context proofs are signed with the binding key; a
  proof from 2.4.0 is `tenant_context_invalid` once. No client change.
- **Protocol 3.0.0 (a new major wire version, `/v2`).** `/v2/token`,
  `/v2/refresh`, `/v2/revoke`, `/v2/revoke-grant` and `/v2/organization` keep
  the refresh token in a sealed `HttpOnly` cookie. `/v1` is unchanged and still
  served, so a client that stays on `/v1` is not affected; a client that moves
  to `/v2` (`FidesClient.createCookieSession`) needs an exchange with the new
  `sealingKey` and `exchangeOrigin` and the template's `SealingKeySecretArn`,
  and its stored `/v1` session is discarded (the person signs in again).
- **AWS template.** New routes (`/v1/revoke-grant`, `/v1/organization`, the
  ten `/v2` routes), parameters (`BindingKeySecretArn`, `SealingKeySecretArn`,
  `AlarmEmail`) and alarms. Redeploy the template with the 0.3.0 Lambda
  package; `scripts/deploy-aws.sh` now defaults to 0.3.0.
- **.NET API changes (source-breaking for F# record construction and for
  callers of the changed functions).** EchelonFoundry.Fides: `Identity` gains
  `AuthenticatedAt`; `IdentityProvider` gains `MembershipsRequest`,
  `ReadMemberships`, `GrantRevocationRequest` and `ReadGrantRevocation`;
  `Configuration.Clients` is keyed by client name, `Application` gains
  `Client`, `IsolationDomain` and `Tenants`, `ProviderClient` gains
  `Provider`, `RevokeRequest` gains `RefreshToken`; `GrantBinding.bind`,
  `refreshable`, `revocable` and `owns` and `Tenancy.sign` and `verify` take
  the binding keys; `Service.AuditRecord` gains `Principal`;
  `Principal.create` refuses a provider id ending `-installation` or `-bot`.
  EchelonFoundry.Fides.Client: `SignIn.completed` and `Tokens.refreshed` take
  the request instant; `FidesClient` and `Session` gain members.
  EchelonFoundry.Fides.Hosting: `Diagnostics.scope` and `Host.auditLine` take
  the correlation id.
- **Dependencies.** EchelonFoundry.Aegis.Core 1.0.0 -> 2.0.2 (a major version;
  WI-0046, WI-0047) and EchelonFoundry.Arca.Core 0.1.0 -> 0.7.1 (WI-0049).
  An application that pins either must move to at least these versions.

### Release supply chain (WI-0060)

- The release run is the first to publish the CycloneDX SBOM
  (`fides-sbom.cdx.json`, CycloneDX tool pinned at 6.3.2) after the
  dependency vulnerability gate. How the run is recorded as FID-OPS-009 and
  FID-OPS-010 evidence, and the Conditor check still to do, are in
  `docs/runbooks/release-evidence.md`.
- A test holds the changelog and the deployment script's default version to
  the version in `Directory.Build.props`.

### Changes in detail

Authorization ownership and data authority (WI-0032; FID-AUZ-001, FID-AUZ-002, FID-AUZ-010, FID-DATA-002, FID-DATA-007). No library change.

- `docs/architecture/ENFORCEMENT-POINT-INVENTORY.md`: the enforcement point and class of each protected operation of Chrona, Summa and Signal, read from their source at stated commits. All three are advisory for every capability finer than a repository; nothing is server-enforced. FID-AUZ-002 stays `missing`; the applications' own lists are WI-0068.
- `AUTHORIZATION-OWNERSHIP.md` reviewed (section 6): its data-boundary rows cited DF-FIDES-2026-0013, superseded by DF-FIDES-2026-0016; citations corrected in it, SECURITY-ARCHITECTURE.md, FID-AUZ-002 and FID-DATA-002 (FID-AUZ-004 and FID-DATA-002 sources updated).
- GitHub App least privilege: a test now holds the hosting guide's permission rows equal to the deployment script's App manifest (Contents write, Metadata read, nothing at account level). The live check of a registered App is WI-0069.
- FID-AUZ-001 and FID-DATA-007 are now `implemented-verified` (unit): no public Fides API is an authorization decision (the one decision-named function, `Tenancy.permits`, is a tenant-scope filter and is allowed by name), and the principal reaches the Arca commit as `Arca-Actor: github:<subject>`. FID-DATA-002 gains the simulated-provider level; it stays `implemented-unverified` until WI-0063.
- 10 new tests in `AuthorizationOwnershipTests`.


Dokimos requirement verification and a Praxis requirement catalogue (WI-0034; FID-TEST-014, FID-OPS-011). No library change.

- Verified the Dokimos pin: `conditor.json` and the quality gate were already 0.11.1 (WI-0048), the latest release; the remaining 0.2.0 text in the verification and readiness documents is corrected.
- `requirements/ui-catalog.json` (`praxis.requirement-catalog/1`) decomposes seven FID-UX requirements into screens and controls; `requirements/ui-verification-manifest.json` is its compilation (29 mandatory obligations).
- New `Requirement verification` workflow and `scripts/verify-requirements.sh`: checks the manifest is current, runs the checksum-pinned Dokimos 0.11.1 `verification requirements`, uploads the report. Dokimos reports NOT ACCEPTED (0% verified) because there is no UI yet; the probes are WI-0067.
- The threat model records its re-review triggers and a review log (FID-OPS-011); owner review remains WI-0061.
- New tests: `RequirementVerificationTests` (catalogue, manifest freshness, pin, honesty) and two review-cadence tests in `RunbookTests`.


Sealed HttpOnly refresh cookie, wire `/v2`, protocol 3.0.0 (WI-0064; FID-SES-008 evidence; DF-FIDES-2026-0019).
`/v1` is unchanged and served alongside. Nothing was deployed and no secret was created.

- **Protocol 3.0.0 (additive endpoints, breaking only for a client that moves)**: `/v2/token`,
  `/v2/refresh`, `/v2/revoke`, `/v2/revoke-grant` and `/v2/organization`. Except for `retention:
  memory`, no response carries `refreshToken`; the exchange sets a per-application
  `__Secure-fides-<application>` cookie (`Path=/v2; Secure; HttpOnly; SameSite=Strict`, host-only,
  `Max-Age` only for `persistent`), sealed with AES-256-GCM under HKDF from a new operator
  `sealingKey` (`current` / `previous`, rotated like the binding key). Every refresh sets a new
  cookie; revoke always deletes it. New refusals `cookie_missing` and `cookie_invalid` (401).
  `/v2` answers `Access-Control-Allow-Credentials: true` for the exact registered origin, refuses a
  `cross-site` `Sec-Fetch-Site`, an unregistered origin and a non-JSON body, and every verb but
  `POST` and `OPTIONS`. A deployment without `sealingKey`, and an application off the exchange's
  site, get `not_found` from `/v2`.
- **EchelonFoundry.Fides (additive)**: `CookieSeal`, `Configuration.Cookies` (`sealingKey` and
  `exchangeOrigin`, given together, optional), `Configuration.sameSite` / `servesCookies`, an
  `Entropy` effect for the nonce, `Protocol.V2`, `CookieRetention`, the two refusals,
  `SecretKind.SealingKey`.
- **EchelonFoundry.Fides.Client (additive)**: `FidesClient.createCookieSession` (`createOn Wire2`).
  A session in tab or device storage keeps no refresh token (a non-secret marker stands in);
  `MemoryOnly` gets no cookie and does not survive a reload (owner decision); a stored `/v1`
  session is discarded, not migrated; a lost cookie ends the session as `expired`. The host's
  `PostToExchange` must send credentials on `/v2` paths. `createWith` and `create` are unchanged.
- **AWS hosting**: the Lambda adapter maps API Gateway's `cookies` list to the `Cookie` header and
  `Set-Cookie` to the response's `cookies`; the template adds `SealingKeySecretArn`, the
  `ReadSealingKeySecretOnly` IAM statement, `sealingKey` / `exchangeOrigin` in the function
  configuration and the ten `/v2` routes; `scripts/deploy-aws.sh` creates the sealing key secret
  once and never prints or replaces it.
- **Decision**: DF-FIDES-2026-0019 is `accepted` on the owner's timed-out defaults (OWNER-2026-11-30-05;
  the owner may still override): `MemoryOnly` is not cookie-resumed, `auth.echelonfoundry.com` is the
  exchange host, `/v1` stays until every Echelon client is on `/v2` with at least 90 days' notice, a
  forced re-sign-in is acceptable.
- **Requirements**: FID-SES-008 stays `implemented-unverified`, now with unit, simulated-provider,
  emulated-host and browser-wasm levels; the live-provider level is WI-0066. SEC-THR-124 is mitigated
  (simulated, emulated, Chromium); SEC-THR-125 stays open; SEC-THR-106 is reduced, not closed.
- **Tests**: `CookieSealTests`, `SealedCookieExchangeTests`, `CookieClientTests`, `CookieBrowserFixtureTests`,
  the Lambda adapter and template tests, a `/v2` client flow in `Fides.Client.Wasm`, and
  `tests/browser/cookie-check.mjs` in Chromium (CI job `cookie-browser`).

Service identity contract (WI-0039; FID-SVC-001..004 evidence; DF-FIDES-2026-0014).
Simulated installation API only; nothing was deployed.

- **EchelonFoundry.Fides (additive)**: `ServiceIdentity.fs` adds `PrincipalKind` (the cases of Arca's
  `IdentityKind`), `ServicePrincipal` (`github-installation:<id>`, `github-bot:<id>`), `Scope`, `Operation`,
  `ServiceToken.mint` (App JWT, installation token as an effect run in the service's runtime), `TokenCache`,
  `ServiceCredential.accept` (refuses user-to-server tokens) and `ServiceAudit`. New secret kinds
  `AppPrivateKey` and `InstallationToken`. The exchange does not reference any of it.
- **EchelonFoundry.Fides (behaviour)**: `Principal.create` refuses a provider id ending `-installation` or
  `-bot`, so a person's principal text can never equal a service principal's.
- **Protocol (documentation only)**: section 8 states that installation tokens are not exchange endpoints.
- **Requirements**: FID-SVC-001 and FID-SVC-004 `implemented-verified`; FID-SVC-002 and FID-SVC-003
  `implemented-unverified` (live GitHub is WI-0065). SEC-THR-126 and SEC-THR-127 added.
- **Tests**: `ServiceIdentityTests`, with a simulator that verifies the App JWT signature.

Token retention guidance and the sealed-cookie design (WI-0040; FID-SES-008 evidence; DF-FIDES-2026-0015, DF-FIDES-2026-0019).
Documentation and tests only; no released behaviour changed and nothing was deployed.

- **Client guide 1.4.0**: states that `Persistent` keeps a six-month refresh token readable by
  page script, that applications must not enable persistence by default, and that a strict
  Content Security Policy is a condition of use.
- **Protocol 2.5.1 (documentation only)**: section 7 designs the sealed `HttpOnly` refresh cookie
  as wire `/v2` (protocol 3.0.0): per-application `__Secure-` cookie, AES-256-GCM under a new
  operator `sealingKey`, same-site exchange host, CSRF and verification plan. Design only.
- **DF-FIDES-2026-0019 (draft)**: records the choices and four owner questions that gate the
  build. FID-SES-008 moves from `missing` to `implemented-unverified`; the cookie itself is
  WI-0064. SEC-THR-124 and SEC-THR-125 record the design's own threats.
- **Tests**: `RetentionGuidanceTests` (guide, no default persistence, design present).

Adversarial verification suite (WI-0027; FID-TEST-006..009 evidence).
Nothing here was deployed.

- **EchelonFoundry.Fides (fix)**: a request string holding half of a surrogate
  pair written as a JSON escape (for example `"\ud800"`) no longer makes the
  exchange throw. `JsonRead` now reads it as no text, so the request is
  `malformed_request` (400) instead of an unhandled exception that a host
  answered `internal_error` (500) and counted as a fault. Found by the generated
  bodies in `MalformedInputTests`. No wire change.
- **Tests only**: seeded generators (no new dependency), cross-tenant,
  privilege-escalation, malformed-input and Arca unauthorized-access suites.
  The Arca suite runs `EchelonFoundry.Arca.GitHub` 0.7.1 (the same vendored,
  hash-locked feed as Arca.Core) against the GitHub simulator; it is a test
  reference only and no shipped package gains it.

Tenant-proof key (WI-0062; FID-DATA-003, FID-ORG-007 and FID-OPS-014 evidence; DF-FIDES-2026-0018).
Nothing here was deployed.

- **Protocol 2.5.0 (compatible with 2.4.0)**: the tenant-context `proof`
  (`tenancy.active.proof`, sent back as `tenantContext.proof`) is made with the
  operator binding key from 2.4.0, not a key derived from the provider client
  secret: signed with `current`, verified under `current` or `previous`, refused
  once `previous` is removed. It stays an opaque string, so clients need no
  change; a proof made by a 2.4.0 exchange is `tenant_context_invalid` once (no
  client-secret fallback: nothing was deployed). Rotating the client secret no
  longer voids tenant proofs.
- **No new secret or configuration**: the same `bindingKey` secret and the same
  rotation procedure cover grant bindings and tenant proofs. The derivation
  label differs (`fides-tenant-context-v2`), so a binding tag is never a proof.
- **EchelonFoundry.Fides (API change)**: `Tenancy.sign` and `Tenancy.verify`
  take the `GrantBinding.BindingKeys` as their first argument.

Grant-binding key (WI-0051; FID-AUZ-009 and FID-OPS-014 evidence; DF-FIDES-2026-0017).
Nothing here was deployed.

- **Protocol 2.4.0 (compatible with 2.3.0)**: refresh-token bindings are signed
  with an operator-held binding key, not a key derived from the provider client
  secret, so rotating the client secret no longer signs everyone out. The token
  stays opaque to clients, its prefix becomes `fgb2.`; a 2.3 (`fgb1.`) token is
  `refresh_rejected` once (no client-secret fallback: nothing was deployed).
- **Exchange configuration**: `bindingKey` (a secret-store reference) is
  required. The secret holds `{"current": ..., "previous": ...}` (`previous`
  optional, keys of at least 32 characters). A binding is made with `current`
  and verifies under either; a missing or unusable secret is
  `configuration_unavailable`.
- **AWS template**: new required parameter `BindingKeySecretArn` and a
  read-only statement for it in the function role. **Operator action:** create
  the secret and supply the parameter before deploying (`scripts/deploy-aws.sh`
  does both on first use). See `docs/hosting/AWS.md` and the rotation runbook.
- **EchelonFoundry.Fides (API change)**: `Configuration.BindingKey`,
  `GrantBinding.BindingKeys`/`parseKeys`, `SecretKind.BindingKey`/`BindingKey`;
  `GrantBinding.bind/refreshable/revocable/owns` take the keys.
- Follow-up WI-0062 moved tenant-context proofs to the same key (DF-FIDES-2026-0018).

Operational security (WI-0030; FID-OPS-002, 003, 004 and 007 implemented and
verified; FID-OPS-009..014 implemented or documented, not verified against a
live environment; FID-OPS-006 blocked, WI-0058). Nothing here was deployed.

- **Correlation ids (FID-OPS-004)**: every response carries
  `X-Fides-Request-Id`, the API Gateway request id (a random 32-hex id when the
  platform gives none); a response with CORS headers also exposes it with
  `Access-Control-Expose-Headers`. The same id is `correlationId` in the audit
  line and in every Aegis fault. A header from the caller is never read.
  Additive: no protocol version change (`docs/architecture/EXCHANGE-PROTOCOL.md`
  section 4.1).
- **Principal in audit (FID-OPS-007)**: the audit line gains `principal`
  (`github:583231`) once the exchange has identified the person, including a
  refusal after identification (repository or organization access denied), and
  `correlationId`. **API change** in EchelonFoundry.Fides:
  `Service.AuditRecord` gains `Principal`; `Exchange.runAudited` and
  `Exchange.Audited` are new (`Exchange.run` is unchanged). In
  EchelonFoundry.Fides.Hosting: `Diagnostics.scope` takes the correlation id;
  `Host.handleCorrelated`, `Host.CorrelationHeader`, `Host.platformId` and
  `Host.correlationId` are new; `Host.auditLine` takes the correlation id.
  A test scans every operation's log and Aegis output for any secret, token,
  code or verifier.
- **AWS template**: an SNS topic (parameter `AlarmEmail`, empty by default,
  output `AlarmTopicArn`) and CloudWatch alarms on the function log group for
  `FIDES.CONFIGURATION.UNAVAILABLE`, `FIDES.PROVIDER.CONTRACT_VIOLATION`,
  `FIDES.HOST.UNEXPECTED` (one occurrence each) and a burst of
  `FIDES.PROVIDER.UNAVAILABLE` (five in five minutes) (FID-OPS-003); the access
  log format is pinned to exactly five fields by a test (FID-OPS-002).
- **Supply chain (FID-OPS-009, FID-OPS-010)**: every workflow action pinned by
  commit SHA; exact package and SDK versions checked by a test; a dependency
  vulnerability gate (`scripts/check-vulnerabilities.sh`) in the release build
  and in a weekly `vulnerability-scan.yml`; a CycloneDX SBOM
  (`fides-sbom.cdx.json`, generator pinned) in each release, covered by the
  checksums, the attestation and the release manifest;
  `scripts/verify-release-asset.sh` refuses a modified or unattested asset.
  The first release run is WI-0060.
- **Operations (FID-OPS-012..014)**: `scripts/smoke-test.sh` (tested against
  the real exchange behind a local listener; passes only with a confirmed live
  sign-in) and runbooks under `docs/runbooks/` for client-secret compromise, a
  leaked token class, a compromised release, a provider incident and secret
  rotation with a rehearsal record. None is rehearsed (WI-0059).
- Not done: per-source and per-application rate limits, which need an edge in
  front of the HTTP API (WI-0058); owner review of the threat model (WI-0061).

Sign out everywhere (WI-0053; FID-SES-010 implemented, verified in simulation
and through the AWS adapter, not against live GitHub: WI-0057).

- **Protocol 2.3.0 (additive, compatible with 2.2.0)**: `POST /v1/revoke-grant`
  (`application`, `accessToken`, `refreshToken`; `204`) revokes the person's
  whole GitHub App grant with `DELETE /applications/{client_id}/grant`. It is
  stateless and bound to the issuing application by `GrantBinding`: a pair that
  is missing, unbound (even under `unboundGrants: accept`), malformed, tampered
  or from another application is `grant_not_bound` before GitHub is called.
  Only a GitHub `204` confirms; a `404` or `422` is `identity_revoked`, an
  outage `provider_unavailable`. No new refusal code. The revocation ends the
  person's tokens in every application sharing the App (disclose it).
- **AWS template**: gains `POST` and `OPTIONS` routes for `/v1/revoke-grant`;
  redeploy it before an application calls the new client operation.
- **EchelonFoundry.Fides**: `GrantRevocation` capability and
  `IdentityProvider.GrantRevocationRequest`/`ReadGrantRevocation` (**API
  change**: a provider record gains two fields); `Exchange.RevokeGrant` and
  `GrantRevoked`; `GrantBinding.owns`; `Protocol.RevokeGrantPath`.
- **EchelonFoundry.Fides.Client**: `FidesClient.SignOutEverywhere` (**API
  change**: the record gains a member). It refreshes first if the access token
  is stale, clears every store and broadcasts `signed_out` as `SignOut` does,
  then calls the exchange. `RevocationFailed` means not confirmed.
- Not done: a live-provider test (WI-0057); a push to other applications.

Tenant model (WI-0037; FID-ORG-001, FID-ORG-002, FID-ORG-007, FID-DATA-003;
FID-ORG-003 and FID-DATA-004 implemented, not fully verified). Verified in
simulation and in WebAssembly, not against live GitHub.

- **Protocol 2.2.0 (additive, compatible with 2.1.0)**: a token response and a
  new `POST /v1/organization` carry `tenancy` (memberships and the active
  tenant with its configured repositories and a proof only the exchange can
  make); `POST /v1/refresh` accepts an optional `tenantContext`; two refusals,
  `organization_access_denied` and `tenant_context_invalid` (both 403). An
  application with no `tenants` configured sees no change. The AWS template
  gains `POST` and `OPTIONS` routes for `/v1/organization`; redeploy it before
  an application configures tenants.
- **EchelonFoundry.Fides**: `OrganizationKey` (`github-org:9919`, the numeric
  id only), `Membership`, the `OrganizationMemberships` capability and
  `IdentityProvider.MembershipsRequest`/`ReadMemberships` (**API change**: a
  provider record gains two fields); `Tenant`, `Application.Tenants` and the
  `tenants` configuration (each an organization id and its `owner/name`
  repositories; a folder, a repository shared by two organizations or an
  organization listed twice is refused); `TenantContext` (private constructor)
  and the `Tenancy` functions. Membership is GitHub's, read with the person's
  own token at every sign-in, refresh and switch; nothing is stored or
  inferred from an e-mail address. `JsonRead` readers no longer throw on a
  non-object element.
- **EchelonFoundry.Fides.Client**: `FidesClient.Tenancy`, `SwitchOrganization`
  and `OnOrganizationChanged` (**API change**: the `FidesClient` and `Session`
  records gain members). A switch clears the previous organization first,
  whatever its outcome, and a stored tenancy that does not read is no session.
- Not done: organization administration, invitations and delegation (WI-0038,
  deferred); the live cross-tenant test and a UI switcher (WI-0055).

Session lifecycle (WI-0029; FID-SES-001, FID-SES-002, FID-SES-003; FID-SES-010
was open, done in WI-0053 above). Verified by unit tests only, not in a real browser or against live
GitHub. No protocol change.

- **EchelonFoundry.Fides.Client**: new `SessionPolicy` (`create`, `unlimited`)
  and `FidesClient.createWith`; `FidesClient.create` is unchanged and applies no
  limit. A maximum lifetime (from `Identity.AuthenticatedAt`, never extended by
  refresh) and an idle timeout (from the last token request) end the session as
  `expired` without a refresh, on the client's clock, failing closed on an
  unknown or future time.
- A refresh takes a lease in local storage (`fides.<application>.refresh-lock`)
  and adopts a sibling tab's newer stored session, so two tabs make one
  exchange call. Browser storage has no compare-and-swap; the limits are in
  `docs/client/README.md`. A tab that cannot take the lock does not refresh.
- Not done: "sign out everywhere" (FID-SES-010; done later in WI-0053, above);
  the browser-level test of the lock is WI-0054.

Identity model (WI-0028; FID-IDN-003, FID-IDN-008, FID-IDN-010; FID-IDN-006 and
FID-IDN-007 stay deferred). Verified by unit tests only, not against live GitHub.

- **Protocol 2.1.0 (additive, compatible with 2.0.0)**: the token response's
  `identity` gains `principal` (`github:<subject>`) and `authenticatedAt`.
  Nothing is removed or changed; older clients ignore the fields and a new
  client reads an identity without them.
- **EchelonFoundry.Fides**: new `Principal` (`Principal.create`, `parse`,
  `value`) and `Identity.principal`, the only key for users, memberships and
  audit; `Identity.authenticatedWithin maxAge now identity`, which fails
  closed. **API change**: `Identity` gains `AuthenticatedAt: DateTimeOffset option`
  (providers leave it `None`; the exchange sets it at `/v1/token`).
- **EchelonFoundry.Fides.Client**: sign-in records the authentication time on
  the browser's clock and refresh keeps it. A session stored before this
  change restores with an unknown time, which is not recent.
- **Documentation**: the client guide and the S5 and S10 screens state that
  account recovery is GitHub's and that Fides cannot detect a recovered
  account; applications needing that assurance require recent authentication.

Application-bound exchange (WI-0025; FID-DATA-006, FID-AUZ-009, FID-AUZ-008,
FID-DATA-008). Verified by unit tests and against the GitHub simulator only,
not against live GitHub.

- **Protocol 2.0.0 (breaking for revocation and 1.x refresh tokens)**: the
  `refreshToken` in a token response is now an opaque, application-bound
  token (`fgb1.<refresh tag>.<access tag>.<provider token>`, HMAC-SHA256
  under a key derived from the application's client secret). `/v1/refresh`
  refuses, as `refresh_rejected` and before GitHub is called, a refresh token
  issued through another application, even one on the same shared App.
  `/v1/revoke` takes the session's `refreshToken` with the access token and
  refuses an access token issued through another application with the new
  code `grant_not_bound` (403). `/v1/refresh` repeats the required-repository
  check with the new token; when it fails, the token is revoked and the
  refresh answers `repository_access_denied`.
- **Compatibility**: clients before 2.0 keep refreshing unchanged, because
  they treat the refresh token as opaque. Bare 1.x refresh tokens and
  revocations without `refreshToken` are refused by default. The exchange
  configuration's `"unboundGrants": "accept"` keeps them for a migration
  window and upgrades each session on its next refresh. Rotating the client
  secret invalidates bound refresh tokens.
- **EchelonFoundry.Fides**: configuration can name a provider client per
  application (`clients` and `client` on the application) and an
  `isolationDomain`, which defaults to the client's name. A configuration
  that puts two isolation domains on one client (even under two names) is
  refused. The existing `providers` form is unchanged and still means one
  shared client and one domain (DF-FIDES-2026-0016); splitting the App is
  WI-0043. **API change**: `Configuration.Clients` is keyed by client name;
  `Application` gains `Client` and `IsolationDomain`; `ProviderClient` gains
  `Provider`; `RevokeRequest` gains `RefreshToken`; new module
  `GrantBinding` and new refusal `GrantNotBound`.
- **EchelonFoundry.Fides.Client**: sign-out sends the bound refresh token
  with the revocation. A refresh answered with `repository_access_denied` or
  `identity_revoked` ends the session as `revoked`. `FidesClient`,
  `TokenProvider` and the Arca bridge are unchanged.

Client correctness (WI-0024; FID-REL-006, FID-REL-007, FID-REL-010,
FID-SES-005, FID-SES-009, FID-IDN-004, FID-IDN-009). Verified by unit tests
and against the GitHub simulator only, not against live GitHub.

- **Protocol 1.3.0 (additive)**: token responses also carry
  `accessTokenExpiresIn` and `refreshTokenExpiresIn`, the remaining lifetimes
  in seconds on the exchange's clock (`Protocol.encodeGrantAt`). Existing
  fields are unchanged; older clients ignore the new ones.
- **EchelonFoundry.Fides.Client**: expiry is evaluated on one clock. Token
  deadlines are the request instant on the browser's clock plus the
  lifetime (`Protocol.decodeGrantReceivedAt`), so browser clock skew no longer
  refreshes early or hands Arca an expired token. Responses from an older
  exchange without lifetimes are read as before.
- **EchelonFoundry.Fides.Client**: `ReportUnauthorized` now makes one refresh
  attempt before declaring the session `revoked`; only a refused refresh
  grant revokes. During an outage the session is kept as
  `provider_unavailable` and the rejected token is never handed out again.
- **EchelonFoundry.Fides.Client**: a failed sign-in (including a provider
  outage) by a signed-in person keeps the session and its `signed_in` state;
  starting a re-sign-in no longer shows `signing_in` over a live session.
- **API change**: `SignIn.completed` and `Tokens.refreshed` take the request
  instant (`DateTimeOffset`) as a new argument before the outcome; new pure
  decision `Tokens.afterUnauthorized`. `FidesClient`, `TokenProvider` and the
  Arca bridge are unchanged.
- **Acceptance catalogue**: `revoked-identity-reported` now expects the
  refresh attempt (refused, then `revoked`); new scenarios
  `unauthorized-refreshes` and `unauthorized-outage`.

Persisted 401 mark (WI-0050; FID-REL-010, FID-SES-009).

- **EchelonFoundry.Fides.Client**: the expiry mark a 401 puts on the rejected
  access token is written through to the session or local store, so a reload
  during an outage no longer restores and hands out the rejected token. It is
  written only by the holder of the refresh claim and only while the store
  still holds that very grant unmarked (new pure decision
  `Tokens.markToPersist`), so a grant renewed by this or another tab is never
  overwritten. Memory-only sessions write nothing.

## 0.2.0 (2026-10-08)

- **EchelonFoundry.Fides.Arca** (new): Arca's token provider backed by the
  Fides client, built against EchelonFoundry.Arca.Core 0.1.0 (WI-0016).
- **EchelonFoundry.Fides.Hosting**: unexpected failures at the exchange host
  are classified through Aegis 1.0.0 and answered with `internal_error`;
  provider and configuration failures are reported to Aegis; exception
  messages never reach a sink (WI-0014). Requires FSharp.Core 10.1.400
  (.NET SDK 10.0.400 or later).

## 0.1.0 (2026-10-08)

First release: the minimal single sign-on slices (WI-0003 to WI-0010, WI-0017).
Distributed as Sigstore-attested GitHub release assets; nuget.org publication
starts once `NUGET_USER` is set (DF-FIDES-2026-0006).

- **EchelonFoundry.Fides**: the pure core. Provider model with the GitHub App
  provider (expiring user-to-server tokens with refresh), PKCE S256, the
  stateless code-for-token exchange with exact redirect-URI and origin
  allow-lists, and the host-neutral HTTP service. Every effect is data.
- **EchelonFoundry.Fides.Client**: the WebAssembly client. Sign-in, callback,
  typed session states, retention modes, single-flight refresh, cross-tab
  messages, and a token provider mirroring Arca 0.1.0's port.
- **EchelonFoundry.Fides.Hosting**: the cloud-neutral hosting runtime.
- **fides-exchange-linux-arm64.zip**: the AWS Lambda package
  (`provided.al2023`, arm64). Deploy it with
  `infrastructure/aws/fides-exchange.template.json` as `docs/hosting/AWS.md`
  describes. Nothing is deployed by the release.
