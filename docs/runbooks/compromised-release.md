---
id: FIDES-RUNBOOK-COMPROMISED-RELEASE
title: Runbook: a compromised release
status: draft
version: 0.1.0
created: 2026-11-30
updated: 2026-11-30
owners:
  - fides
related_documents:
  - docs/runbooks/README.md
  - docs/security/THREAT-MODEL.md
  - docs/hosting/AWS.md
tags: [runbook, operations, security]
provenance:
  contributions:
    EXE-20261130T100323917Z-67ffa1e3:
      operations: [created]
      at: 2026-11-30T10:22:04Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Operator runbooks (WI-0030, FID-OPS-012)"
---

# Runbook: a compromised release

A Fides release is a set of NuGet packages, the Lambda package
`fides-exchange-linux-arm64.zip`, `fides-sbom.cdx.json`, `checksums.txt` and
`echelon-release.json`, each with a Sigstore build-provenance attestation
(FID-OPS-009, FID-OPS-010). The Lambda package runs with the client secret,
so a malicious one is also a client-secret compromise (threat SEC-THR-116).

## Detection signal

- `scripts/verify-release-asset.sh` refuses an asset (checksum mismatch or an
  attestation that does not verify), or `gh attestation verify` names a signer
  workflow other than this repository's `release.yml`.
- The dependency vulnerability gate (`scripts/check-vulnerabilities.sh`, run
  on every release build and weekly) reports an advisory against a shipped
  package; the SBOM (`fides-sbom.cdx.json`) tells you whether a deployed
  version contains it.
- A report from a consumer or a security researcher; an unexpected release or
  tag in the repository; an unexpected change to `release.yml`.

## Containment

1. **Stop installs.** Tell consumers not to install the version. Ask the
   Registry owner to yank its entry (Conditor then refuses it).
2. **Check what is deployed.** `scripts/deploy-aws.sh` records the deployed
   version in `~/.fides-deploy/<environment>.env`. If the affected version is
   deployed, move to a known-good version: `scripts/deploy-aws.sh update
   <good version>`. The script verifies checksum and attestation before it
   uploads anything.
3. **Assume the secret was read** if a malicious Lambda package ran: follow
   [client-secret-compromise.md](client-secret-compromise.md) in full.
4. **Do not replace the published version.** Releases are immutable by
   design. Publish a fixed version with a higher number and an advisory
   describing the affected versions and how to verify.
5. If the cause was the build (a workflow change, a poisoned action or
   dependency): all third-party actions are pinned by commit SHA, so identify
   the change in the pin history, revoke any token the workflow held, and
   review the release workflow's recent changes before the next release.

## Recovery and evidence

Verify every asset of the fixed version with
`scripts/verify-release-asset.sh ASSET checksums.txt`. Record versions
affected, detection time, deployment exposure and the advisory.

## Relies on

FID-OPS-009 (pinned build, vulnerability gate, SBOM), FID-OPS-010
(verification refuses an unverified asset), FID-CLI-004 (release packaging),
FID-OPS-014 (rotation).
