---
id: FIDES-HOSTING-AWS-AUTHORITY
title: Deploying the central authority on AWS
status: accepted
version: 1.0.0
created: 2026-12-22
updated: 2026-12-22
owners:
  - fides
provenance:
  contributions:
    EXE-20261222T162529379Z-f06412c2:
      operations: [created]
      at: 2026-12-22T17:05:09.000Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
---

# Deploying the central authority on AWS

Template: `infrastructure/aws/fides-authority.template.json`. One stack per
environment. It creates the Lambda function, an HTTP API on your domain, a
DynamoDB session table (on demand, TTL, encrypted) and the operator alarms.
Nothing in this document has been executed against a real account; the live
checklist at the end is the release gate (FID-CEN-019).

## 1. Operator prerequisites

1. **GitHub App** (one per environment). Callback URL: exactly
   `https://<domain>/oauth2/callback` and nothing else. Enable "Expire user
   authorization tokens". Repository permissions: Contents read and write,
   Metadata read. Do not enable device flow. Install it on every data
   repository a registered application lists. Note the client id; generate a
   client secret.
2. **Domain and certificate**: a host name for the authority (it is the OIDC
   issuer and must never change) and an issued ACM certificate in the stack's
   region.
3. **Secrets** in Secrets Manager, in the stack's region:
   - the App's client secret (plain string);
   - one RSA signing key, PEM, 2048 bits or more:
     `openssl genpkey -algorithm RSA -pkeyopt rsa_keygen_bits:3072`;
   - the sealing key document, the same format as the exchange's sealed
     cookie key in [AWS.md](AWS.md): `printf '{"current":"%s"}' "$(openssl rand -base64 48 | tr -d '\n')"`.
4. **Package**: `fides-exchange-linux-arm64.zip` from a verified release
   (`scripts/verify-release-asset.sh`), uploaded to an S3 bucket.

## 2. Configuration document

```json
{ "issuer": "https://<domain>",
  "upstream": { "clientId": "<App client id>", "clientSecret": "<client secret ARN>" },
  "signingKeys": ["<signing key ARN>"],
  "sealingKey": "<sealing key ARN>",
  "session": { "idleMinutes": 480, "absoluteMinutes": 1440 },
  "clients": [
    { "clientId": "chrona", "name": "Chrona",
      "redirectUris": ["https://<chrona origin>/"],
      "postLogoutRedirectUris": ["https://<chrona origin>/"],
      "resources": [{ "repository": "<owner>/<chrona data repo>", "actions": ["read", "write"] }] },
    { "clientId": "probe", "name": "SSO probe",
      "redirectUris": ["https://<probe origin>/callback"],
      "postLogoutRedirectUris": ["https://<probe origin>/callback"],
      "resources": [{ "repository": "<owner>/<probe data repo>", "actions": ["read"] }] } ] }
```

The document holds secret references only. The function refuses to start on a
document it cannot fully accept.

List the address each application passes to sign-out in its
`postLogoutRedirectUris`; `CentralClient` passes its `RedirectUri`. Sign-out to
an address that is not listed is refused, and the central session stays live.

Logout answers `GET /oauth2/logout`, and the question it may ask is answered at
`POST /oauth2/logout/confirm`. The template's `/oauth2/{proxy+}` routes carry
both. Another host or a proxy in front must pass the `Cookie`, `Origin` and
`Sec-Fetch-Site` headers of that post through.

## 3. Deploy

```sh
aws cloudformation deploy \
  --stack-name fides-authority-<environment> \
  --template-file infrastructure/aws/fides-authority.template.json \
  --capabilities CAPABILITY_IAM \
  --parameter-overrides \
    EnvironmentName=<environment> DomainName=<domain> CertificateArn=<acm arn> \
    ClientSecretArn=<arn> SealingKeySecretArn=<arn> SigningKeySecretArns=<arn> \
    CodeBucket=<bucket> CodeKey=<key> AlarmEmail=<address> \
    AuthorityConfigurationJson="$(jq -c . authority.json)"
```

Point DNS for `<domain>` at the `RegionalDomainName` output. The outputs
`IssuerUrl`, `GitHubCallbackUrl` and `ArcaGatewayUrl` are the values to give
the GitHub App and the applications.

## 4. Smoke test (no sign-in)

```sh
curl -fsS https://<domain>/.well-known/openid-configuration | jq .issuer
curl -fsS https://<domain>/oauth2/jwks | jq '.keys | length'
curl -s -o /dev/null -w '%{http_code}\n' https://<domain>/arca/user          # 401
curl -s -o /dev/null -w '%{http_code}\n' "https://<domain>/oauth2/authorize?client_id=nope"  # 400
```

## 5. Live verification checklist (FID-CEN-019)

Record each result with date, stack and App. Until every line passes and the
owner approves, only the owner may sign in (DF-FIDES-2026-0016).

1. Chrona signs in through the authority; GitHub shows the one callback.
2. Chrona reads and writes its data repository through `<issuer>/arca`.
3. The probe client signs in with no GitHub prompt.
4. The probe's token is refused (403) on Chrona's repository; Chrona's token
   is refused on the probe's; the read-only probe cannot write.
5. Browser storage and network traces of both applications contain no GitHub
   token (`ghu_`, `ghr_`).
6. The session cookie is `__Host-`, HttpOnly, Secure, SameSite=Lax.
7. Logout in one application ends the other's access at once. Logout with the
   ID token of one person in a browser signed in as another asks first: no
   keeps the browser signed in, yes signs it out.
8. After eight hours (or a shortened App token lifetime) a call still works:
   the GitHub token was renewed on the server.
9. Revoking the App at github.com/settings/applications ends access on the
   next call.
10. A person without access to the repository is denied by GitHub.
11. With the DynamoDB table's permissions removed in a test stack, every
    protected call answers 503.

## 6. Operations

- **Add or change an application**: edit the configuration document, redeploy.
- **Signing key rotation**: add the new key first in `signingKeys` and
  `SigningKeySecretArns`, keep the old one listed for the absolute session
  limit (24 hours), then remove it. Its tokens expire within minutes, but an
  idle tab signs out with the ID token it last received, and that sign-out is
  refused once the key is gone.
- **Old ID tokens still sign out**: logout accepts an ID token of any age, as
  long as its signing key is still listed. Whoever holds an old one, for
  example from a log or a browser history, can end the session it names. If a
  browser signed in as the same person opens such a sign-out address, that
  person's current session there ends too, without a question. An ID token gives
  no access and cannot sign anyone else out. To stop old ones working, rotate
  the signing key and remove the old one.
- **Sealing key rotation**: three writes of the secret, at least ten minutes
  apart. A running function keeps the document it read for up to five minutes,
  and a session sealed with a key it has not read yet is ended.
  1. Add the new key as `previous`, keeping the old key as `current`. Then
     wait ten minutes, so that every running function can open what the new key
     seals.
  2. Swap the two: the new key is `current`, the old one `previous`.
  3. Remove `previous` once the absolute session limit (24 hours) has passed.
- **Client secret rotation**: generate a second secret at GitHub, update the
  secret value, restart the function (publish a new version), delete the old.
- **Emergency sign-out of everyone**: replace the sealing key without a
  `previous`; every stored GitHub grant stops opening and every session ends.
- **Rollback**: redeploy the previous package key. The session table format is
  additive; deleting the stack's table signs everyone out and loses nothing
  else.
- **Cost**: Lambda, HTTP API and on-demand DynamoDB are all pay per request;
  at rest the stack costs the Secrets Manager secrets and log storage.
