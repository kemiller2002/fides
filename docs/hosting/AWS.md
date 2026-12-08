---
id: FIDES-HOSTING-AWS
title: Deploying the Fides exchange to AWS
status: accepted
version: 1.1.0
created: 2026-10-08
updated: 2026-10-08
owners:
  - fides
related_documents:
  - infrastructure/aws/fides-exchange.template.json
  - research/decisions/DF-FIDES-2026-0001--cloud-agnostic-exchange-aws-first.md
  - research/decisions/DF-FIDES-2026-0003--github-app-user-to-server-tokens.md
  - research/decisions/DF-FIDES-2026-0005--deployment-is-operator-configuration.md
tags: [hosting, aws, deployment, github-app]
provenance:
  contributions:
    EXE-20261008T091048263Z-e6a3dfca:
      operations: [created]
      at: 2026-10-08T09:31:58.521Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Operator deployment requirements for the AWS adapter (WI-0008, DF-FIDES-2026-0005)"
    EXE-20261008T100753159Z-f178e0ab:
      operations: [modified]
      at: 2026-10-08T10:13:34.526Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Released assets: download, verify and install (WI-0012)"
    EXE-20261110T194345450Z-8d542457:
      operations: [modified]
      at: 2026-11-10T19:47:41.298Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Operator deployment script and production-only smoke-test requirement (WI-0041)"
    EXE-20261111T150817979Z-d906ff87:
      operations: [modified]
      at: 2026-11-11T15:13:12.059Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Shared Echelon GitHub App and command-line App creation (WI-0042, owner decision of 2026-11-11)"
    EXE-20261112T164656277Z-d8ca2861:
      operations: [modified]
      at: 2026-11-12T16:49:53.503Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "macOS bash 3.2 support and App recovery in the deployment script (WI-0044)"
    EXE-20261112T222036997Z-52825629:
      operations: [modified]
      at: 2026-11-12T22:21:58.913Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "edit-app and DNS-aware check (WI-0045)"
    EXE-20261130T100323917Z-67ffa1e3:
      operations: [modified]
      at: 2026-11-30T10:22:01Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Operational security: correlation ids, alarms, runbooks, supply chain (WI-0030)"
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
    EXE-20261208T103131606Z-5894711f:
      operations: [modified]
      at: 2026-12-08T10:42:07.000Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Exchange time budget below the Lambda timeout (FIDES-LAMBDA-TIMEOUT); GitHub App permission for /user/memberships/orgs cited"
---

# Deploying the Fides exchange to AWS

Nothing in this repository deploys anything (DF-FIDES-2026-0005). This page
lists what the operator must provide and the commands that would deploy one
environment. Deploy each environment (`test`, `staging`, `production`) as its
own stack with its own GitHub App (FID-HOST-003).

## Quick path: `scripts/deploy-aws.sh`

The script does every step below for one environment in the operator's own
account, prompting for each value (defaults are set for
`echelonfoundry.com`, with the exchange at `auth.echelonfoundry.com`):

```bash
git clone https://github.com/kemiller2002/fides && cd fides
scripts/deploy-aws.sh init            # once (safe to re-run): applications, GitHub App, certificate, package, stack, DNS, check
scripts/deploy-aws.sh add-app         # register another Echelon application
scripts/deploy-aws.sh apps            # list the registered applications
scripts/deploy-aws.sh edit-app        # change an application's origin, callback or data repository
scripts/deploy-aws.sh update 0.3.0    # verify, upload, preview the change set, apply
scripts/deploy-aws.sh check           # any time
```

- **One shared GitHub App per environment** (`Echelon (production)`) serves
  every registered application, for single sign-on across them
  (DF-FIDES-2026-0016). It holds at most ten applications (GitHub's limit on
  callback URLs). Before anyone other than the owner signs in, each
  application must get its own App (FID-DATA-009).
- **The App is created from the command line** through GitHub's App
  manifest flow. The script opens GitHub with the App already filled in;
  you click **Create GitHub App** and paste back the address GitHub
  redirects to. The script receives the Client ID and client secret
  straight from GitHub and stores the secret in Secrets Manager without
  showing it, then opens the install page so you can pick the data
  repositories. GitHub also generates a private key, which Fides does not
  use: delete it from the App's settings page when the script asks. Check
  there too that user authorization tokens expire.
- `add-app` registers another application: it asks for the origin, callback
  and data repository, tells you which callback URL to add to the App and
  which repository to add to its installation (GitHub has no API for
  either), then redeploys and checks every application.
- `check` waits up to ten minutes for the exchange's DNS name to resolve,
  then explains an unreachable exchange (`000`): usually a missing or
  misnamed CNAME (at most providers the record's name is only `auth`).
- The client secret is never placed on a command line or in the settings
  file (`~/.fides-deploy/<environment>.env`).
- When the domain is a public Route 53 hosted zone in the same account, the
  script creates the certificate-validation and exchange DNS records
  itself. Otherwise it prints each record and waits for you.
- `FIDES_ENVIRONMENT` selects the environment; the default is `production`.
- It runs on the bash 3.2 that macOS ships, as well as on Linux and WSL.
- If a run stops after GitHub created the App (for example on an expired
  code), run `init` again and answer **y** to "Did an earlier run already
  create the App": it asks for the App's Client ID and a newly generated
  client secret instead of creating a second App.

## What the operator must provide

### 1. A GitHub App per environment

Register at **GitHub → Settings → Developer settings → GitHub Apps → New
GitHub App** (under the organization that owns the data repositories, if
there is one).

| Field | Value |
|---|---|
| GitHub App name | For example `Echelon Sign-in (production)`; unique on GitHub |
| Homepage URL | The applications' public site |
| Callback URL | Every redirect URI of every application in this environment, for example `https://chrona.example/auth/callback` (GitHub allows up to 10) |
| Expire user authorization tokens | **Checked** (required: Fides refuses non-expiring tokens) |
| Request user authorization (OAuth) during installation | Unchecked |
| Enable Device Flow | Unchecked |
| Setup URL, Post installation redirect | Empty |
| Webhook → Active | **Unchecked** (Fides uses no webhooks) |
| Repository permissions | **Contents: Read and write** (what Arca needs); **Metadata: Read-only** (mandatory) |
| Organization and account permissions | None |
| Where can this GitHub App be installed? | **Only on this account** |

Applications with `tenants` read the person's organizations through
`GET /user/memberships/orgs` with the person's own token. That needs no
organization permission: GitHub documents the endpoint as working with
GitHub App user access tokens and states "The fine-grained token does not
require any permissions"
([List organization memberships for the authenticated user](https://docs.github.com/en/rest/orgs/members#list-organization-memberships-for-the-authenticated-user),
checked 2026-12-08).

Then:

1. Note the **Client ID** (starts with `Iv`). It is public. The App ID and
   private key are not used by Fides; do not generate a private key.
2. **Generate a new client secret.** Copy it once, straight into AWS Secrets
   Manager (step 3 below). Never paste it into a file, chat or repository.
3. **Install the App** on the data repositories each application uses (for
   example `owner/chrona-data`). The installation bounds what any user's
   token can reach (FID-TB-004).

### 2. AWS account, region and domain

| Item | Notes |
|---|---|
| AWS account | Any account; the template hard-codes none. |
| Region | Any region with Lambda arm64 and API Gateway HTTP APIs. The secret, certificate and stack must all be in it. |
| Domain name | The exchange's host name, for example `auth.example.com`. |
| ACM certificate | An **issued** certificate for that host name **in the same region** (regional endpoint, not `us-east-1`-only), DNS-validated. |
| DNS | Ability to add a CNAME (or Route 53 alias) from the host name to the stack's `RegionalDomainName` output. |
| S3 bucket | Holds the function package; the deploying identity needs `s3:PutObject` there. |
| Deploying identity | Permission to create the template's resources with `CAPABILITY_IAM` (IAM role, Lambda, API Gateway, Logs, Lambda permission). |

### 3. The secret

Create one Secrets Manager secret per environment whose **SecretString is
exactly the GitHub App client secret** (plain text, no JSON):

```bash
aws secretsmanager create-secret \
  --region "$REGION" \
  --name "fides/$ENVIRONMENT/github-client-secret" \
  --secret-string "$(read -rs s; printf %s "$s")"   # paste, then Enter
```

Use the default `aws/secretsmanager` key. If you use a customer-managed KMS
key instead, add `kms:Decrypt` on that key to the function role. The
template only ever sees the secret's **ARN** (`ClientSecretArn`). Rotate by
generating a new client secret on GitHub and updating the secret's value;
warm functions pick it up within five minutes.

### 3a. The grant-binding key (protocol 2.4)

The exchange signs the refresh tokens it hands out with its own key, separate
from the GitHub client secret, so rotating the client secret signs nobody out
(DF-FIDES-2026-0017). Create the secret once per environment; the value is a
JSON document with `current` and, only during a rotation, `previous`, each key at
least 32 characters:

```bash
umask 077; f="$(mktemp)"
printf '{"current":"%s"}' "$(openssl rand -base64 48 | tr -d '\n')" > "$f"
aws secretsmanager create-secret --region "$REGION" \
  --name "fides/$ENVIRONMENT/grant-binding-key" --secret-string "file://$f"
rm -f "$f"
```

Pass its ARN as `BindingKeySecretArn`; the function role may read exactly this
secret and the client secret. `scripts/deploy-aws.sh` creates it on the first
deployment and never replaces it. Deploy the secret **before** the exchange: a
missing or unusable key makes every operation `configuration_unavailable`.
Rotation is in `docs/runbooks/client-secret-rotation.md`.

### 3b. The refresh-cookie sealing key (protocol 3.0, wire `/v2`)

Wire `/v2` keeps the refresh token in an `HttpOnly` cookie the exchange seals
(AES-256-GCM) under its own key, separate from the binding key and from the
GitHub client secret (DF-FIDES-2026-0019). Create the secret once per
environment; the value has the same shape as the binding key's, each key at
least 32 characters:

```bash
umask 077; f="$(mktemp)"
printf '{"current":"%s"}' "$(openssl rand -base64 48 | tr -d '\n')" > "$f"
aws secretsmanager create-secret --region "$REGION" \
  --name "fides/$ENVIRONMENT/refresh-cookie-sealing-key" --secret-string "file://$f"
rm -f "$f"
```

Pass its ARN as `SealingKeySecretArn`; the function role may read exactly this
secret, the binding key and the client secret. `scripts/deploy-aws.sh` creates it on
the first deployment and never replaces or prints it. Rotate it exactly as the
binding key (`docs/runbooks/client-secret-rotation.md`); removing `previous`
ends every cookie sealed under it (people sign in again).

The browser sends the cookie only to a host on the same site as the
application, so serve the exchange from a host on the applications' own
registrable domain (`auth.echelonfoundry.com` for `app.echelonfoundry.com`).
The template sets `exchangeOrigin` to `https://<DomainName>`; an application
whose origins are on another site is served on `/v1` only and `/v2` answers it
`not_found`. Hosts on a public suffix (`*.cloudfront.net`, `*.github.io`,
`*.execute-api.amazonaws.com`) are separate sites from one another and cannot
use `/v2`.

### 4. The application registrations

`ApplicationsJson` is a JSON array, one entry per application in this
environment:

```json
[
  {
    "id": "chrona-production",
    "provider": "github",
    "origins": ["https://chrona.example"],
    "redirectUris": ["https://chrona.example/auth/callback"],
    "requiredRepository": "owner/chrona-data"
  }
]
```

- `origins` are exact `https://host[:port]` origins; `redirectUris` are exact
  absolute `https` URIs; both are compared character for character.
- Every redirect URI must also be a Callback URL of the GitHub App.
- `requiredRepository` is optional. When set, a person whose token cannot
  read that repository is refused at sign-in, and from protocol 2.0 at every
  refresh (`repository_access_denied`, FID-AUZ-008).
- `id` is 1-64 characters of `a-z`, `0-9` and `-`.
- From protocol 2.0 (WI-0025) the exchange binds every grant to the
  application that issued it. This template configures the one shared App as
  the `github` provider client, so all applications here are one isolation
  domain (DF-FIDES-2026-0016). Sessions from before 2.0 hold unbound refresh
  tokens: the first refresh after the upgrade is refused and the person signs
  in once more. The core configuration's `"unboundGrants": "accept"` keeps
  them for a migration window, but this template does not set it. A client
  per application (`clients` and `client`, FID-DATA-006) is supported by the
  exchange; the template gains it with the App split (WI-0043). See
  `docs/architecture/EXCHANGE-PROTOCOL.md` section 2.1.

## Template parameters

| Parameter | Example | Secret? |
|---|---|---|
| `EnvironmentName` | `production` | no |
| `DomainName` | `auth.example.com` | no |
| `CertificateArn` | `arn:aws:acm:REGION:ACCOUNT:certificate/…` | no |
| `GitHubClientId` | `Iv23li…` | no |
| `ClientSecretArn` | `arn:aws:secretsmanager:REGION:ACCOUNT:secret:fides/production/github-client-secret-…` | no (a reference) |
| `BindingKeySecretArn` | `arn:aws:secretsmanager:REGION:ACCOUNT:secret:fides/production/grant-binding-key-…` | no (a reference) |
| `SealingKeySecretArn` | `arn:aws:secretsmanager:REGION:ACCOUNT:secret:fides/production/refresh-cookie-sealing-key-…` | no (a reference) |
| `ApplicationsJson` | see above | no |
| `CodeBucket`, `CodeKey` | `my-artifacts`, `fides/0.1.0/fides-exchange-linux-arm64.zip` | no |
| `ThrottleRatePerSecond`, `ThrottleBurst` | `20`, `40` (defaults) | no |
| `LogRetentionDays` | `30` (default) | no |
| `AlarmEmail` | `operator@example.com`, or empty (default) | no (an address) |

## Build and deploy (for the operator; not run here)

Each Fides release carries the function package as
`fides-exchange-linux-arm64.zip`, with a Sigstore build-provenance
attestation. Prefer it to a local build:

```bash
gh release download "v$VERSION" --repo kemiller2002/fides --pattern 'fides-exchange-linux-arm64.zip' --pattern checksums.txt
sha256sum -c --ignore-missing checksums.txt
gh attestation verify fides-exchange-linux-arm64.zip --repo kemiller2002/fides
```

Or build it from source:

```bash
# Package the function: a self-contained linux-arm64 executable named bootstrap.
dotnet publish src/Fides.Hosting.Aws/Fides.Hosting.Aws.fsproj -c Release \
  -r linux-arm64 --self-contained -o dist/lambda
(cd dist/lambda && zip -qr ../fides-exchange-linux-arm64.zip .)
aws s3 cp dist/fides-exchange-linux-arm64.zip "s3://$BUCKET/fides/$VERSION/fides-exchange-linux-arm64.zip"

# Deploy one environment.
aws cloudformation deploy \
  --region "$REGION" \
  --stack-name "fides-exchange-$ENVIRONMENT" \
  --template-file infrastructure/aws/fides-exchange.template.json \
  --capabilities CAPABILITY_IAM \
  --parameter-overrides \
    EnvironmentName="$ENVIRONMENT" DomainName="$DOMAIN" CertificateArn="$CERTIFICATE_ARN" \
    GitHubClientId="$CLIENT_ID" ClientSecretArn="$SECRET_ARN" BindingKeySecretArn="$BINDING_KEY_ARN" SealingKeySecretArn="$SEALING_KEY_ARN" \
    ApplicationsJson="$(cat applications.$ENVIRONMENT.json)" \
    CodeBucket="$BUCKET" CodeKey="fides/$VERSION/fides-exchange-linux-arm64.zip"

# Point DNS at the API.
aws cloudformation describe-stacks --region "$REGION" --stack-name "fides-exchange-$ENVIRONMENT" \
  --query "Stacks[0].Outputs[?OutputKey=='RegionalDomainName'].OutputValue" --output text
```

Applications then use `https://$DOMAIN` as their Fides exchange URL.

## Upgrading to protocol 2.3 (sign out everywhere)

Protocol 2.3.0 adds `POST` and `OPTIONS` routes for `/v1/revoke-grant` to the
template (`RevokeGrantPostRoute`, `RevokeGrantOptionsRoute`). Redeploy the
stack before an application calls `FidesClient.SignOutEverywhere`; until then
API Gateway answers those requests itself and the client reports the
revocation as not confirmed (local state is cleared regardless). The function
needs nothing new: the route uses the same secret and the same GitHub App, and
GitHub's grant endpoint needs no extra App permission. The action signs the
person out of **every** application that shares the GitHub App, so under
DF-FIDES-2026-0016 every Echelon application; applications must disclose that.

## What the stack contains

- A Lambda function on `provided.al2023`, arm64, 256 MB, 15 s timeout, with
  its configuration in `FIDES_CONFIGURATION` (no secret, only the secret's
  ARN). An invalid configuration stops the function at start-up.
  `FIDES_FUNCTION_TIMEOUT_SECONDS` declares the same 15 s to the function:
  the exchange's time budget (default 12 s in all, the last 3 s kept for
  revoking a token that will not be returned, at most 10 s per GitHub call;
  see `exchangeBudget` in [ADAPTERS.md](ADAPTERS.md)) must end strictly
  before it, or the function refuses to start. If you change `Timeout`,
  change `FIDES_FUNCTION_TIMEOUT_SECONDS` with it.
- An IAM role that can write the function's own log group and read exactly
  the one secret.
- An HTTP API with only the ten protocol routes (`POST` and `OPTIONS` on
  `/v1/token`, `/v1/refresh`, `/v1/revoke`, `/v1/organization`, `/v1/revoke-grant`), throttling, access logs without
  client IP addresses, the default `execute-api` endpoint disabled, and a
  regional custom domain with TLS 1.2. CORS is answered by the function's
  exact allow-list, not by API Gateway.
- Log groups with bounded retention. The function's audit line carries only
  the operation, the registered application, the outcome code, the
  provider-qualified principal once the person was identified (for example
  `github:583231`, FID-OPS-007), the correlation id and the duration. No token,
  code, verifier or secret reaches any log (tests scan every operation).
- API Gateway access logs with exactly five fields: `requestId`, `routeKey`,
  `status`, `latency` and `integrationStatus` (FID-OPS-002). No header, body,
  query string, authorizer claim or address; a template test fails any
  addition.
- Correlation: every response returns `X-Fides-Request-Id`, the id that is
  `requestId` in the access log and `correlationId` in the audit line and in
  every Aegis fault. A person's support reference finds all three
  (FID-OPS-004).
- An SNS topic (output `AlarmTopicArn`; set `AlarmEmail` to subscribe an
  address) and CloudWatch alarms on the function's log group (FID-OPS-003):
  `ConfigurationUnavailable` and `ProviderContractViolation` and
  `UnexpectedFailure` on one occurrence, `ProviderUnavailable` on five in five
  minutes. A quiet period is healthy (`notBreaching`).

## Operating the exchange

- **Smoke test.** `scripts/smoke-test.sh --url https://<host> --origin
  https://<registered origin>` checks the preflight from each registered origin,
  the refusal of an unregistered one, a typed refusal of a malformed request
  and the correlation header, then asks for confirmation of one live sign-in.
  It passes only with that confirmation (FID-OPS-013); the scripts' result is
  `INCOMPLETE` without it. Run it after every deployment and before relying on
  one. The owner decided on 2026-11-10 to run production only, so there is no
  earlier environment to catch a mistake.
- **Runbooks.** `docs/runbooks/` holds the incident procedures (client-secret
  compromise, a leaked token class, a compromised release, a provider-side
  incident) and the secret-rotation procedure and its rehearsal record. None has
  been rehearsed yet.
- **Rotation without downtime.** Add a second client secret at GitHub, store it
  in Secrets Manager, wait ten minutes for the five-minute cache, then delete
  the first. See `docs/runbooks/client-secret-rotation.md`; existing sessions
  stay signed in, because grant bindings use their own key (WI-0051).
- **Verifying a release asset.** `scripts/verify-release-asset.sh ASSET
  checksums.txt` refuses an asset whose checksum or Sigstore attestation does
  not verify (FID-OPS-010).
- **Per-source and per-application rate limits are not in the template.** The
  stage throttle is global (FID-OPS-005). An API Gateway HTTP API cannot have
  an AWS WAF web ACL attached, so a per-source limit needs an edge (for
  example CloudFront with a rate-based rule) in front of the API, which is an
  architecture and cost decision for the owner (WI-0058, FID-OPS-006). Until
  then, `Origin` is never treated as authentication: it only selects CORS
  headers, and what authenticates a request is its single-use code and PKCE
  verifier, or the bound refresh token.

## Verification without deploying

- `dotnet test` runs the adapter in process against simulated GitHub over
  real HTTP, and runs the built `bootstrap` as a process against an
  emulated Lambda Runtime API.
- `cfn-lint infrastructure/aws/fides-exchange.template.json` validates the
  template (CI runs it).
