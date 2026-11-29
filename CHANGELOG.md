# Changelog

## Unreleased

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
