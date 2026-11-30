---
id: FIDES-EXCHANGE-PROTOCOL
title: Fides exchange and client protocol
status: accepted
version: 3.0.0
created: 2026-10-08
updated: 2026-11-30
owners:
  - fides
related_documents:
  - docs/architecture/TRUST-BOUNDARIES.md
  - docs/requirements/FIDES-REQUIREMENTS.md
tags: [protocol, exchange, client, oauth]
provenance:
  contributions:
    EXE-20261008T085052343Z-fb043497:
      operations: [created]
      at: 2026-10-08T08:56:08.794Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Public exchange and client contract the acceptance scenarios target (FID-TEST-001)"
    EXE-20261008T090220646Z-b33143d6:
      operations: [modified]
      at: 2026-10-08T09:08:47.664Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Pin instant format, no-store, JSON content type, token discard on refusal and credential rejection (WI-0007)"
    EXE-20261008T093828040Z-3faec4b1:
      operations: [modified]
      at: 2026-10-08T09:48:37.177Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Token-provider results mirror Arca's port; outage is provider_unavailable (WI-0009)"
    EXE-20261008T102659947Z-c29ed82a:
      operations: [modified]
      at: 2026-10-08T10:31:04.196Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Host failure answer internal_error (WI-0014)"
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
      at: 2026-11-30T19:35:22Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Tenant proofs under the binding key (WI-0062)"
    EXE-20261130T200606576Z-3717a985:
      operations: [modified]
      at: 2026-11-30T20:10:11.308Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Retention guidance and sealed refresh cookie design (WI-0040)"
    EXE-20261130T201337119Z-8d1ade66:
      operations: [modified]
      at: 2026-11-30T20:19:56.381Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Service identity contract (WI-0039)"
    EXE-20261130T205910610Z-dbdf814c:
      operations: [modified]
      at: 2026-11-30T21:21:09Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Sealed HttpOnly refresh cookie, wire /v2 (WI-0064)"
---

# Fides exchange and client protocol

This is the public contract between the Fides client (in the browser), the
Fides exchange (server side) and the applications. The acceptance tests
(`tests/Fides.Tests/Acceptance`) are written against it, not against
internal types, so the implementation can change without the tests moving.

## 1. Sign-in sequence

1. The client generates a `state` (32 random bytes, base64url) and a PKCE
   `code_verifier` (32 random bytes, base64url, 43 characters), stores both
   with the creation time for this tab, and navigates to the provider's
   authorize URL with `client_id`, `redirect_uri`, `state`,
   `code_challenge = BASE64URL(SHA256(code_verifier))` and
   `code_challenge_method=S256`.
2. The provider redirects to `redirect_uri?code=...&state=...` (or
   `?error=access_denied&state=...` when the person declines).
3. The client consumes the stored pending sign-in (single use), checks the
   state, removes `code` and `state` from the address bar, and calls
   `POST /v1/token`.
4. The exchange validates, calls the provider, resolves the identity, checks
   the required repository if the application registered one, and returns
   the tokens and identity.

## 2. Exchange endpoints

All requests are `application/json` bodies of at most 8 KiB, sent with the
browser's `Origin` header. Unknown fields are ignored; missing or wrongly
typed required fields are `malformed_request`.

| Method and path | Body | Success |
|---|---|---|
| `POST /v1/token` | `application`, `code`, `codeVerifier`, `redirectUri` | `200` with tokens and `identity` |
| `POST /v1/refresh` | `application`, `refreshToken`, `tenantContext` (2.2, optional) | `200` with tokens |
| `POST /v1/revoke` | `application`, `accessToken`, `refreshToken` (2.0) | `204`, no body |
| `POST /v1/organization` (2.2) | `application`, `accessToken`, `refreshToken`, `organization` | `200` with `tenancy` |
| `POST /v1/revoke-grant` (2.3) | `application`, `accessToken`, `refreshToken` (both required) | `204`, no body |
| `OPTIONS` any of the above | none | `204` with CORS headers for a registered origin |

A token response is:

```json
{
  "accessToken": "…",
  "accessTokenExpiresAt": "2026-10-08T17:00:00Z",
  "accessTokenExpiresIn": 28800,
  "refreshToken": "…",
  "refreshTokenExpiresAt": "2027-04-08T09:00:00Z",
  "refreshTokenExpiresIn": 15811200,
  "identity": {
    "provider": "github", "subject": "583231", "login": "octocat", "name": "The Octocat",
    "principal": "github:583231", "authenticatedAt": "2026-10-08T09:00:00Z"
  }
}
```

Instants are UTC ISO 8601 with a `Z`. `accessTokenExpiresIn` and
`refreshTokenExpiresIn` (added in 1.3.0, WI-0024) are each token's remaining
lifetime in whole seconds, rounded down, measured on the exchange's clock when
it answers. The instants are on the exchange's clock, so a client MUST NOT
compare them with its own: it places both deadlines on its own clock as the
instant it sent the request plus the lifetime (FID-REL-006). The request
precedes the answer, so the deadline can only err early, and browser clock
skew of any size has no effect. A client reading a response without the
lifetimes (an exchange before 1.3.0) falls back to the instants. Every response carries
`Cache-Control: no-store`. `identity` is present on `/v1/token` only. `subject` is the provider's
stable numeric account id; `login` is a display value.

### 2.0 Identity fields (2.1.0, WI-0028)

2.1.0 adds two fields to `identity`, additive only; a 2.0.0 client ignores
them and a 2.1.0 client reads a 2.0.0 identity without them.

- `principal` (FID-IDN-003): `<provider>:<subject>`, for example
  `github:583231`; the only key applications use for people, memberships and
  audit. It is derived from `provider` and `subject`; a reader derives it
  itself and never trusts a supplied value. Omitted when the provider or
  subject cannot form one (empty, or a provider containing `:`).
- `authenticatedAt` (FID-IDN-010): the instant the exchange answered the
  token request, UTC ISO 8601, on the exchange's clock. A client MUST NOT
  compare it with its own clock: it records the authentication time as the
  instant it sent the `/v1/token` request, on its own clock (FID-REL-006),
  and keeps that value across refreshes, which carry no identity. A session
  stored before 2.1.0 has no authentication time; a reader treats an unknown
  time as not recent. Applications ask `Identity.authenticatedWithin` before
  a sensitive action.

Fides does not link identities across providers, by e-mail or otherwise
(FID-IDN-006, deferred), and account recovery is the provider's: Fides cannot
detect a recovered or taken-over account (FID-IDN-008; docs/client/README.md).

### 2.1 Application-bound grants (2.0.0, WI-0025)

Refresh and revocation are bound to the application whose sign-in issued the
grant (FID-AUZ-009), without server-side state (DF-FIDES-2026-0012):

- The `refreshToken` in every token response is opaque to clients:
  `fgb2.<refresh tag>.<access tag>.<provider refresh token>`. Each tag is an
  HMAC-SHA256 under a key derived from the operator's grant-binding key and
  the provider client id, over the purpose, the application id and the token
  (2.4.0, DF-FIDES-2026-0017; `fgb1`, keyed from the client secret, is
  refused).
  A client stores it and sends it back unchanged; clients before 2.0 already
  did, so they need no change to refresh.
- `POST /v1/refresh` accepts only a refresh token whose refresh tag is the
  requesting application's. Anything else is `refresh_rejected`, answered
  before the provider is called, so a token issued through application A is
  never refreshed through application B, even when both share one provider
  client (DF-FIDES-2026-0016).
- `POST /v1/revoke` carries the session's bound `refreshToken` with the
  access token; the access tag must be the requesting application's for
  exactly that access token. Otherwise it is `grant_not_bound`, before the
  provider is called.
- If the application has a required repository, `POST /v1/refresh` repeats
  the check with the new token (FID-AUZ-008). A token that can no longer read
  it is revoked and the refresh answers `repository_access_denied`; the
  client ends the session (`revoked`). An outage during that check revokes
  the new token too and answers `provider_unavailable`: the refresh grant is
  then spent, and the person signs in again.
- Every provider request other than the code exchange, refresh and
  revocation carries only the user's token (FID-DATA-008).

**Compatibility.** Rotating the client secret does not invalidate bound
refresh tokens (2.4.0). The binding key is a separate operator secret named
by `bindingKey` in the exchange configuration, holding `current` and an
optional `previous`: tags are made with `current` and verify under either, so
the key rotates while sessions are live, and a token made under a key that is
no longer held is `refresh_rejected`. A refresh token issued before 2.0 (a bare provider token) and a
revocation without `refreshToken` are 1.x requests: the exchange refuses
them unless the operator sets `"unboundGrants": "accept"` in its
configuration for a migration window. With `accept`, a 1.x refresh returns a
bound token, so each session upgrades on its next refresh. Under the default
(`refuse`), a 1.x session's next refresh is `refresh_rejected` and the
person signs in once more; a client before 2.0 signing out gets
`grant_not_bound`, and its local session is cleared regardless.

**Provider clients.** The exchange configuration can name a provider client
(for GitHub, an App) per application (`clients`, and `client` on the
application), and every operation for that application uses that client
only (FID-DATA-006). An application's `isolationDomain` defaults to its
client's name; a configuration that puts two isolation domains on one client
is refused. Under DF-FIDES-2026-0016 every Echelon application still shares
one App, and so one domain, until WI-0043 splits it.

**Binding key (2.4.0, WI-0051).** 2.4.0 is compatible: the `refreshToken` was
already opaque, so no request or response changes and a 2.3.0 client needs no
change. Only the exchange's keying changed (DF-FIDES-2026-0017): tags are made
with an operator-held binding key rather than a key derived from the client
secret, so a client-secret rotation signs nobody out. A token issued by a
2.3.0 exchange (`fgb1`) is `refresh_rejected` after the upgrade and the person
signs in once. The exchange needs the secret at `bindingKey` before it starts;
without it, or with an unusable one, every operation is
`configuration_unavailable`.

### 2.2 Organizations and tenants (2.2.0, WI-0037)

**Tenant proof key (2.5.0, WI-0062).** 2.5.0 is compatible: `proof` was already
an opaque string, so no field, shape or path changes and a 2.4.0 client needs
no change. Only the exchange's keying changed (DF-FIDES-2026-0018): the proof
is made with the binding key described under 2.1 (current to sign, current or
previous to verify) instead of a key derived from the client secret, so a
client-secret rotation no longer makes a held proof `tenant_context_invalid`.
A proof made by a 2.4.0 exchange does not verify after the upgrade (no
fallback: nothing was deployed); a tenanted application's first refresh then
answers `tenant_context_invalid` and the person signs in once. Dropping the
previous binding key ends the proofs made under it the same way; a refresh
re-proves under the current key.

2.2.0 is additive. Nothing changes for an application that configures no
tenants (`tenants` in its exchange configuration): its responses carry no
`tenancy`, its refresh requests carry no `tenantContext`, and `/v1/organization`
refuses it. A 2.1.0 client reads a 2.2.0 token response by ignoring `tenancy`;
it then holds no organization, which for a tenanted application means no data
access, so it fails closed.

**The model** (DF-FIDES-2026-0011). A tenant is an organization, by the
provider's immutable numeric id (FID-ORG-001), and the repositories the
operator configured for it (FID-DATA-004). The organization key is
`<provider>-org:<id>`, for example `github-org:9919`; never a name. Membership
is not stored. At every sign-in, refresh and switch the exchange asks GitHub
for the person's active organization memberships (`GET
/user/memberships/orgs?state=active&per_page=100`) **with the person's own
token alone** (FID-DATA-008), and keeps the organizations that are also
configured tenants of the application. A pending invitation is not a
membership. A person in more than 100 organizations is shown the first 100,
which can only deny. Nothing is inferred from an e-mail address, a login or
anything a client sends.

**The response.** A token response (`/v1/token`, `/v1/refresh`) and a switch
response carry:

```json
"tenancy": {
  "memberships": [ { "organization": "github-org:9919", "login": "acme" } ],
  "active": {
    "organization": "github-org:9919",
    "repositories": [ "acme/data", "acme/admin" ],
    "proof": "…"
  }
}
```

`memberships` are the eligible organizations (`login` is for display only).
`active` is absent when the person has no active organization. Its
`repositories` come from the operator's configuration, never from a request.
The `proof` is an HMAC-SHA256 under a key derived from the operator's
grant-binding key and the provider client id (purpose `fides-tenant-context-v2`,
distinct from the grant-binding tags), over the application id, the person's
principal and the organization key (2.5.0, DF-FIDES-2026-0018). It is made with
the current binding key and verifies under the current or the previous one.
Only the exchange can make it, and it does not verify for another person,
application or organization. It is opaque to clients and the exchange stores
nothing: a client keeps it only as part of its session.

**Who is active.** At sign-in the only eligible organization is active; with
several, none is (Fides never guesses). `POST /v1/organization` makes one
active. A client MUST treat the response as a view: a reader that cannot read
`tenancy` (`active` not among `memberships`, an empty or malformed repository
list) treats the response as `provider_contract_violation` and keeps no
organization.

**Refresh.** A client sends back the `active` it holds as `tenantContext`
(`{"organization": "...", "proof": "..."}`). The exchange re-derives
memberships from the new token, verifies the proof for this person and
application, and keeps the organization only while the person is still a member
of it. It never takes an organization from the request without both. A present
`tenantContext` that does not verify is `tenant_context_invalid` (the new token
is revoked, not returned). A person who belongs to no eligible organization any
more is `organization_access_denied` (also revoked, not returned); the client
ends the session as `revoked`. A person who lost only the active one keeps the
session with no active organization.

**Switching.** `POST /v1/organization` carries `accessToken`, the session's
bound `refreshToken` (as `/v1/revoke` does, so the access token is shown to be
this application's: otherwise `grant_not_bound`, before the provider is
called) and `organization`, a key. An `organization` that is not a key of the
application's provider is `malformed_request` before the provider is called.
The exchange resolves the person (`GET /user`), derives memberships again, and
answers `200 {"tenancy": ...}` with that organization active, or
`organization_access_denied` when the person is not a member of it or it is
not a configured tenant. No repository of any organization is contacted for
the decision. An expired access token is `identity_revoked`; a client
refreshes first.

**Client behaviour** (FID-ORG-003). `FidesClient.SwitchOrganization` clears the
active organization before it asks, whatever the answer, so nothing of the
previous organization survives a refused switch; it makes no request at all for
an organization that is not among the session's memberships. The client tells
the application through `OnOrganizationChanged` on every change of the active
organization (a switch, a refresh that ended a membership, a sibling tab's
switch, sign-out) so the application drops organization-scoped data and views.

### 2.3 Sign out everywhere (2.3.0, WI-0053)

2.3.0 is additive: a new path and no change to any existing request or
response. A 2.2.0 client simply never calls it, and a 2.2.0 exchange answers it
`not_found`, which a 2.3.0 client reports as an unconfirmed revocation.

`POST /v1/revoke-grant` ends the person's whole grant for the GitHub App
(FID-SES-010, DF-FIDES-2026-0004, 0012). The exchange has no list of sessions,
so the grant at the provider is the only global handle; revoking it needs the
OAuth client secret, which is why this is an exchange operation and not a
client one. The body is the same as `/v1/revoke`: `application`, `accessToken`
and the session's bound `refreshToken`. The exchange calls `DELETE
/applications/{client_id}/grant` with the person's access token in the body and
the client credentials as Basic authorization, and answers `204`.

- **Stateless and bound.** Nothing is recorded. The exchange acts only for a
  grant this application issued: the `refreshToken` must be a bound token
  (`fgb2.…`) whose access tag covers exactly this `accessToken` and whose
  refresh tag verifies for this application (FID-AUZ-009). A token pair from
  another application (even on the same shared client), a missing,
  malformed, tampered or swapped `refreshToken`, and a 1.x unbound token are
  `grant_not_bound` and the provider is not called. Unlike `/v1/revoke`, this
  holds whatever `unboundGrants` is set to, because the effect reaches
  other applications.
- **Disclosure.** Revoking the grant revokes every token the person holds for
  the App, in every application that shares it (DF-FIDES-2026-0016: today, all
  of Echelon). Those applications find out at their next refresh or API call
  (`refresh_rejected`, a 401) and end the session as `revoked`; there is no
  push to a tab of another application. An application MUST say this before it
  offers the action. Another person's grant is untouched.
- **Outcomes.** `204` only when GitHub confirmed (`204`). An outage is
  `provider_unavailable`; rejected client credentials and a provider without
  the `GrantRevocation` capability are `configuration_unavailable`. GitHub
  answering `404` or `422` (for example the access token has expired) is not
  taken as revoked, because it says nothing about the person's other tokens: it
  is `identity_revoked`, and the client can only report the revocation as not
  confirmed.
- **Client** (`FidesClient.SignOutEverywhere`). It first obtains a live access
  token (refreshing if needed), then clears the session from every store and
  broadcasts `signed_out` as `SignOut` does, then calls the exchange. Local
  state is cleared whatever the answer. The result is `RevokedAtProvider` on
  `204`; `RevocationFailed code` for any refusal or outage (the revocation was
  not confirmed, and the person may still be signed in elsewhere);
  `NothingToRevoke` only when there was no session. When no token can be had
  (an outage during the refresh), the result is `RevocationFailed`.

## 3. Refusals

A refusal is `{"error": "<code>"}` with the status below and nothing else:
no description, no echo of the request, no provider text. The codes are the
contract.

| Code | Status | Meaning | Provider called? |
|---|---|---|---|
| `malformed_request` | 400 | Body is not JSON, is too large, or lacks a required field | no |
| `unknown_application` | 400 | `application` is not registered | no |
| `origin_not_allowed` | 403 | `Origin` is missing or not registered for the application | no |
| `redirect_uri_not_allowed` | 400 | `redirectUri` is not exactly one of the application's registered URIs | no |
| `invalid_code_verifier` | 400 | `codeVerifier` is not 43-128 characters of `A-Z a-z 0-9 - . _ ~` | no |
| `configuration_unavailable` | 500 | The client secret could not be read, or the provider rejected the exchange's client credentials, or (2.3) the provider cannot revoke a grant | no, or yes when the provider rejected the credentials |
| `code_rejected` | 400 | The provider refused the code: wrong, expired, already used (replayed) or not matching the verifier | yes |
| `refresh_rejected` | 401 | The provider refused the refresh token: revoked, expired or already used; or (2.0) the refresh token is not bound to the requesting application, in which case the provider is not called | yes, or no when unbound |
| `identity_revoked` | 401 | The provider refused the new token when resolving the identity; or (2.3) a whole-grant revocation the provider could not confirm because it no longer accepts the access token | yes |
| `repository_access_denied` | 403 | The application's required repository is not readable with the new token, at sign-in or (2.0) on refresh; the token was revoked and not returned | yes |
| `grant_not_bound` | 403 | A revocation whose `refreshToken` does not bind the access token to the requesting application, or is missing while unbound grants are refused (2.0); for `/v1/revoke-grant` (2.3) a `refreshToken` that is missing, unbound, malformed or not this application's, under any `unboundGrants` setting | no |
| `organization_access_denied` | 403 | (2.2) The person belongs to no organization the application serves at sign-in or refresh, or asked to act in one they are not a member of or the application does not serve; any token obtained was revoked and not returned | yes |
| `tenant_context_invalid` | 403 | (2.2) The `tenantContext` of a refresh does not verify for this person, application and organization; the new token was revoked and not returned | yes |
| `cookie_missing` | 401 | (3.0, `/v2/refresh`) No refresh cookie for the application: the person signs in again | no |
| `cookie_invalid` | 401 | (3.0, `/v2/refresh`) The refresh cookie is repeated, does not open under a current or previous sealing key, was sealed for another application, is tampered, or is past its expiry | no |
| `provider_unavailable` | 503 | The provider failed, timed out or rate-limited; nothing was issued to the client | yes |
| `provider_contract_violation` | 502 | The provider answered in a shape Fides does not accept, including a token without expiry | yes |
| `not_found` | 404 | Unknown path | no |
| `method_not_allowed` | 405 | Known path, wrong method | no |

The exchange never returns a partial result: either the whole token
response or a refusal. Whenever it obtained a token but refuses (identity,
required repository or outage after issuance), it revokes that token before
answering, best effort, so a token that is not handed out does not stay
usable.

Requests must declare `Content-Type: application/json`; anything else is
`malformed_request`.

If the host itself fails unexpectedly, it answers `500` with
`{"error": "internal_error"}` and nothing else, without CORS headers; the
failure is classified through Aegis on the host (DF-FIDES-2026-0009). It is
not a refusal of the request, and a client treats it like
`provider_unavailable`.

## 4. CORS

For a registered origin of the named application (preflight: any registered
origin of any application, since the preflight carries no body), the
exchange answers with `Access-Control-Allow-Origin: <that origin>`,
`Vary: Origin`, `Access-Control-Allow-Methods: POST, OPTIONS`,
`Access-Control-Allow-Headers: content-type` and
`Access-Control-Max-Age: 600`. It never answers `*`. On `/v1` it never allows
credentials; on `/v2` (3.0, section 7.4) it adds `Access-Control-Allow-Credentials:
true` for that exact origin. An unregistered origin gets no CORS headers.

### 4.1 The correlation header (FID-OPS-004)

Every response, including a refusal and `internal_error`, carries
`X-Fides-Request-Id: <id>`: the hosting platform's request id (on AWS, API
Gateway's `$context.requestId`, which the access log records as `requestId`),
or a random 32-hex-character id when the platform gave none. A response that
carries CORS headers also carries `Access-Control-Expose-Headers:
X-Fides-Request-Id`, so a browser application can show it as a support
reference. The same id is `correlationId` in the host's audit line and in
every Aegis fault for the request. The exchange never reads an id from the
request: a caller-supplied `X-Fides-Request-Id`, `X-Request-Id` or similar
header is ignored, so a caller cannot choose the reference or inject a log
line. The header is additive and does not change the protocol version.

## 5. Client callback outcomes

| Outcome | When | Exchange called? |
|---|---|---|
| `state_invalid` | No pending sign-in in this tab, a different `state`, a missing `state`, or a pending sign-in already consumed (replayed callback) | no |
| `state_expired` | The pending sign-in is older than 10 minutes | no |
| `provider_denied` | The callback carries `error` (for example `access_denied`) | no |
| `signed_in` | The exchange returned tokens | yes |
| any exchange refusal code | The exchange refused | yes |

The pending sign-in is removed on every outcome.

## 6. Session states and the token provider

Session states: `signed_out`, `signing_in`, `signed_in`, `expired`,
`revoked`, `provider_unavailable`.

The token provider, which Arca consumes (ARCA-AUTH-001), yields either a
current access token or one of four typed failures. They mirror Arca's
published port (`Arca.TokenUnavailable` in EchelonFoundry.Arca.Core 0.1.0:
`NoToken`, `Expired`, `Revoked`, `ProviderFailed`):

| Result | Arca case | When |
|---|---|---|
| token | `Ok` | Signed in and the access token is valid for at least the refresh margin (5 minutes), refreshing first if needed |
| `none` | `NoToken` | Signed out or signing in |
| `expired` | `Expired` | The access token expired and the refresh token is past its own expiry: the person must sign in again |
| `revoked` | `Revoked` | The provider refused the refresh grant before its expiry, or (2.0) the renewed token can no longer read the application's required repository. A `401` the application reports for the token triggers one refresh attempt first; only a refused grant means revoked (FID-SES-005) |
| `provider_unavailable` | `ProviderFailed` | The token needed refreshing (or was reported with a `401`) and the exchange or provider was unavailable; the session is kept, no token is handed out until a refresh succeeds, and the next call retries (FID-REL-010) |

Refresh tokens are single use, so the client runs at most one refresh at a
time and, when a refresh is refused, first adopts a newer session another
tab may already have stored before it reports `revoked`.

Expiry boundaries are exact and fail closed (FID-REL-007): a token is handed
out only while more than the refresh margin is left; from `expiry - margin`
on, including the expiry instant itself, it is refreshed first; at the
refresh token's expiry instant the session is `expired` and no refresh is
attempted. A sign-in that fails, including during an outage, leaves an
existing session and its state unchanged (FID-IDN-009).

## 7. Sealed refresh cookie, wire `/v2` (3.0.0, WI-0064)

**Status: built; tested simulated, emulated and in a real browser; not yet verified against GitHub.** The
exchange serves `/v2` when its configuration holds a `sealingKey` and an
`exchangeOrigin`; without them `/v2` is `not_found` and nothing here applies.
`/v1` is served unchanged alongside it (7.7). Design: DF-FIDES-2026-0019.
Requirement: FID-SES-008. The tests that carry each claim below are named in
7.8; the live-provider check is open work (WI-0066).

### 7.1 What it fixes, and what it does not

Under `/v1` a refresh token (six months) is returned in the response body, so the
client holds it in memory, session storage or local storage, and any script in
the application's origin can read it (SEC-THR-106). Under `/v2` the exchange
puts it in a cookie the browser sends back and page script cannot read, unless
the application keeps the session in memory only (7.5). After it:

- Injected script can no longer **copy** the refresh token and use it later
  from elsewhere. It can still call the exchange from the victim's own page while
  that page is open (the browser attaches the cookie), and it can still read the
  eight-hour access token. The exposure drops from "six months, anywhere" to
  "while the victim's page is open, from the victim's browser".
- It does **not** protect against a person's device being compromised (a
  process reading the browser's cookie file), and does not change what GitHub
  does with refresh tokens. The sealed value is a bearer credential for the
  exchange, not for GitHub: it is useless to anyone who cannot also send a
  request from a registered origin, but it is not worthless.

### 7.2 Wire changes (a new major wire version)

The path prefix counts incompatible wire revisions of the endpoints; it has
been `/v1` throughout 1.x and 2.x because every change was additive. Removing
`refreshToken` from responses is the first incompatible change, so the
endpoints are `/v2/...` and the document is **3.0.0**.

| Path | Differs from `/v1` |
|---|---|
| `POST /v2/token` | Request adds `retention`: `memory`, `session` (the default) or `persistent` (see 7.5). Unless `memory`, the response omits `refreshToken`, keeps `refreshTokenExpiresAt` and `refreshTokenExpiresIn` (not secret; the client needs the end of the session), and carries `Set-Cookie` |
| `POST /v2/refresh` | No `refreshToken` in the request (`tenantContext` stays); the refresh token comes from the cookie. The response omits `refreshToken` and carries a new `Set-Cookie` (every refresh rotates the token, so every refresh rotates the cookie). A request that does carry `refreshToken` (a client keeping it in memory) is answered as in `/v1`, with no cookie either way |
| `POST /v2/revoke`, `/v2/revoke-grant`, `/v2/organization` | `refreshToken` is read from the cookie when the body has none; `accessToken` stays in the body. Same grant-binding checks (FID-AUZ-009). `/v2/revoke` and `/v2/revoke-grant` always answer with a `Set-Cookie` that deletes the cookie, whatever the provider's answer, and even when no cookie was sent or it did not open (the cookie is then treated as absent and the binding check decides) |

New refusal codes: `cookie_missing` (no cookie for the application on a
refresh, so the person must sign in again; the client reports `expired`) and
`cookie_invalid` (the cookie is repeated, does not open under a current or
previous key, was sealed for another application, is tampered, or is past its
expiry; the same client outcome, logged distinctly). Both are `401`, set no
cookie, never call the provider and carry `Cache-Control: no-store`, like every
response. When the sealing key cannot be read or parsed, a `/v2` sign-in or
refresh that needs it is `configuration_unavailable` before the provider is
called, so an authorization code is not spent on a cookie that cannot be set.

### 7.3 The cookie

```text
Set-Cookie: __Secure-fides-<application>=<sealed>; Path=/v2; Secure; HttpOnly; SameSite=Strict[; Max-Age=<seconds>]
```

- **One per application**, named by the registered application id, so
  applications sharing the exchange (DF-FIDES-2026-0016) never read or overwrite
  one another's. `Path=/v2` keeps it off every other path of the host. `Domain` is
  never set, so it is host-only. The `__Host-` prefix would be better but requires
  `Path=/`; `__Secure-` with a path is the strongest prefix available that keeps
  the narrow path. `HttpOnly`, `Secure` and `SameSite=Strict` are always set; the
  exchange origin must be `https` (a loopback `http` origin only with
  `allowLoopback`).
- **Sealed, not just signed.** The value is `fsc1.<key id>.<nonce>.<ciphertext and
  tag>` (each part base64url), AES-256-GCM from the platform library (no new
  dependency) under a key derived by HKDF-SHA256 from an operator secret,
  `sealingKey`, with its own derivation label. The plaintext is `{application,
  refreshToken (the application-bound `fgb2` token), expiresAt, persistent}`;
  `persistent` is the one field beyond the first design: the exchange reads the
  cookie's lifetime back from the cookie instead of trusting the next request to
  repeat it. The associated data is the format version, the application id and
  the cookie name, so a cookie cannot be replayed against another application or
  under another name, and a changed byte fails authentication. A fresh random
  96-bit nonce is drawn for every seal. The key id is a truncated HMAC of the key
  under a fixed label: it names the key without revealing it.
- **Why encrypt:** the cookie passes through proxies, logs and the person's disk;
  the sealed value must not reveal a provider token to any of them.
- **Keys.** `sealingKey` is a separate operator secret from the binding key and the
  client secret (different purpose, different compromise impact): the secret
  store holds `{"current": "...", "previous": "..."}` (`previous` optional, each
  key at least 32 characters), with the same overlap and rotation procedure as
  DF-FIDES-2026-0017 (`docs/runbooks/client-secret-rotation.md`). A cookie is
  sealed under `current` and opens under `current` or `previous`; the key id
  selects the key. Removing `previous` signs out every person whose cookie was
  sealed under it (`cookie_invalid`, then sign in again).
- **Lifetime.** A `session` cookie has no `Max-Age`. A `persistent` cookie has
  `Max-Age` equal to the refresh token's remaining lifetime at each issue, and
  the sealed `expiresAt` is that deadline: a value past it does not open.
- **Stateless.** No cookie is recorded server-side; DF-FIDES-2026-0004 and the
  statelessness limits in DF-FIDES-2026-0012 are unchanged (a stolen cookie
  cannot be revoked by Fides until the provider rotates the token under it).
- **Size.** About a kilobyte; far below the 4 KiB cookie limit.

### 7.4 Same-site requirement, CORS and CSRF

- **Same site.** Browsers withhold cookies from cross-site requests, so the exchange
  host and every registered origin of an application MUST share a registrable
  domain for that application to use `/v2` (the application at
  `app.echelonfoundry.com`, the exchange at `auth.echelonfoundry.com`; the owner
  accepted `auth.echelonfoundry.com` as the exchange host, OWNER-2026-11-30-05).
  The exchange checks it per application against `exchangeOrigin`, with a fixed
  list of shared suffixes (`*.cloudfront.net`, `*.amazonaws.com`, `*.github.io`
  and similar, and common two-label country suffixes) so hosts under one are
  different sites. An application that is not same-site is served on `/v1` only,
  and `/v2` answers it `not_found` instead of failing silently in browsers. The
  list is an approximation of the public suffix list; the browser, which has
  the whole list, has the last word.
- **CORS with credentials.** On `/v2`, responses and preflights for a registered
  origin add `Access-Control-Allow-Credentials: true`; the allowed origin is
  always that exact origin (never `*`), and `Vary: Origin` stays. `/v1`
  responses never allow credentials. The client sends `credentials: "include"`
  on `/v2` paths (the host's fetch port).
- **CSRF.** `SameSite=Strict` already stops cross-site sends. As defence in depth
  the exchange refuses a `/v2` request, as `origin_not_allowed` before anything
  else is read, when its `Origin` is not a registered origin of the application
  it names or when `Sec-Fetch-Site`, if present, is `cross-site`; and a body that
  is not `application/json` is `malformed_request` (a cross-site form cannot send
  JSON). Nothing reads the cookie on a `GET`; every verb but `POST` and `OPTIONS`
  is `method_not_allowed`.

### 7.5 Retention modes under v2

The refresh token is out of script's reach in the stored modes, so the modes now
govern the **access token** (eight hours) and the cookie's lifetime. Owner
decision (OWNER-2026-11-30-05, question 1): `MemoryOnly` stays strictly in
memory and does not survive a reload, so it gets **no cookie**.

| Mode | `retention` | Access token | Refresh token | Cookie |
|---|---|---|---|---|
| `MemoryOnly` | `memory` | memory | memory, in the response body as under `/v1` | none |
| `SessionScoped` | `session` | tab session storage | the cookie | session cookie (no `Max-Age`; ends with the browser session) |
| `Persistent consent` | `persistent` | local storage | the cookie | `Max-Age` equal to the refresh token's remaining lifetime |

The cost of the first row is stated plainly: a memory-only session's refresh token
is script-readable for the life of the page, as it is today. An application that
wants the refresh token out of script's reach in every mode uses
`SessionScoped`. A stored session holds no refresh token under `/v2`; the client
keeps a non-secret marker in its place so tabs can tell that a sibling refreshed.

### 7.6 Tabs, refresh and sign-out

- The browser's cookie jar is shared by every tab, so a refresh in one tab
  rotates the cookie for all of them. Two tabs refreshing at once would both
  present the same single-use token; the second is refused. The client therefore
  keeps its cross-tab refresh lock (section 6; FID-SES-006), and after taking it
  re-reads the stored access token (a sibling may already have refreshed) before
  calling the exchange. A refresh the exchange answers `cookie_missing` or
  `cookie_invalid` ends the session as `expired` unless a sibling tab has stored a
  newer session.
- `SignOut` clears local state, tells the other tabs, and calls `/v2/revoke`,
  which deletes the cookie. If the exchange is unreachable the cookie cannot be
  deleted from the client (it is `HttpOnly`); the client reports the revocation as
  not confirmed, exactly as today, and the cookie lapses with its own expiry.
  An application that needs a guaranteed local end can only rely on the exchange
  answering.

### 7.7 Compatibility and migration

`/v1` is served unchanged alongside `/v2` and stays until every Echelon client
is on `/v2`, with at least 90 days' notice (OWNER-2026-11-30-05, question 3);
nothing here removes it. A 3.0.0 client against an exchange without `/v2` gets
`not_found` and reports the exchange as unavailable; a 2.x client keeps using
`/v1`. An existing `Persistent` or `SessionScoped` session (refresh token in
storage) is not migrated: on first run of a `/v2` client the stored session is
discarded and the person signs in again (question 4: a forced re-sign-in is
accepted), because moving a refresh token into the cookie from script would
require script to hold it once more. Applications must also serve the exchange
from a host on their own site (for example `auth.<domain>`); the AWS template
and deployment script take the custom domain already (FID-HOST-003) and, with
`sealingKey`, enable `/v2` for the applications on that site.

### 7.8 Verification

| Level | What it shows | Where |
|---|---|---|
| unit | Seal and unseal round trip; tampering, a wrong application, a wrong cookie name, an expired value and a removed key do not open; nonces never repeat; the plaintext never appears in the value; `Set-Cookie` attributes; same-site rule | `CookieSealTests` |
| simulated-provider | `/v2/token`, `/v2/refresh`, revoke and rotation against the GitHub simulator: no response body contains a refresh token; every refresh sets a new cookie; a cookie from application B is refused for application A; key rotation overlap; CSRF and origin guards; `/v1` unchanged; `MemoryOnly` sets no cookie; the client keeps no refresh token and discards a `/v1` session | `SealedCookieExchangeTests`, `CookieClientTests` |
| emulated-host | The `Set-Cookie` attributes survive the Lambda/HTTP adapter exactly (as the response's `cookies` list, byte for byte); cookies API Gateway lists apart reach the exchange; CORS credentials headers only for registered origins; a non-same-site application is refused `/v2`; the template, IAM statement and deployment script | `FunctionTests`, `TranslationTests`, `TemplateTests`, `RuntimeEmulationTests` |
| browser-wasm | The client runs under the .NET WebAssembly runtime against the `/v2` wire shape, holding no refresh token (the exchange's sealing uses AES-GCM, which the wasm runtime does not provide, so it runs natively). In a real Chromium (Playwright) the exchange's own `Set-Cookie` value: is absent from `document.cookie` (HttpOnly), is stored `Secure`, `HttpOnly`, `SameSite=Strict`, `Path=/v2`, is sent on a same-site credentialed fetch, is not sent on a cross-site one, on a fetch without credentials or to `/v1`, and is gone after the deleting `Set-Cookie` | `tests/Fides.Client.Wasm` (`scripts/verify-wasm.sh`); `tests/browser/cookie-check.mjs` with `CookieBrowserFixtureTests` (`scripts/verify-cookie-browser.sh`, CI job `cookie-browser`) |
| live-provider | GitHub's refresh-token rotation works through the cookie, and a stolen older cookie is refused by GitHub after rotation | open work (WI-0066) |

Until the live-provider level has a test, FID-SES-008 stays `implemented-unverified`.

## 8. Service identities are not exchange endpoints

Installation tokens for services (FID-SVC-002, DF-FIDES-2026-0014) are minted in
the service's own runtime, never by the exchange. There is no installation-token
path: `POST /v1/installation-token` and any similar path are `not_found` with
the same body as any unknown path, and the exchange never holds an App private
key. The contract is in `docs/architecture/SERVICE-IDENTITY.md`. No wire change.
