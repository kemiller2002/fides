---
id: FIDES-RUNBOOK-RELEASE-EVIDENCE
title: "Runbook: recording a release as supply-chain evidence"
status: draft
version: 0.1.0
created: 2026-12-03
updated: 2026-12-03
owners:
  - fides
related_documents:
  - docs/runbooks/README.md
  - docs/runbooks/compromised-release.md
  - docs/requirements/FIDES-REQUIREMENTS.md
  - docs/security/THREAT-MODEL.md
tags: [runbook, release, supply-chain, evidence]
provenance:
  contributions:
    EXE-20261203T092554474Z-c3a5c3cc:
      operations: [created, modified]
      at: 2026-12-03T09:32:29.000Z
      last: 2026-12-03T09:48:35Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Release evidence procedure (WI-0060, FID-OPS-009, FID-OPS-010)"
---

# Runbook: recording a release as supply-chain evidence

FID-OPS-009 and FID-OPS-010 need integration evidence that unit tests cannot
give: a real release run that passed the vulnerability gate and published the
SBOM, and Conditor refusing a tampered Fides asset while installing the
genuine one. This is the procedure for collecting that evidence (WI-0060). It
was written before 0.3.0, the first release to run the gate and the SBOM step
on a publishing run. Part 1 was first run against v0.3.0 on 2026-12-03
([record](rehearsals/2026-12-03-release-evidence.md)); part 2 has not been run yet.

## When to use it

After a version change merged to `main` has published `v<version>` through
`.github/workflows/release.yml`. Releases are published only by that workflow;
never push a tag or dispatch it to make evidence.

## 1. The release run (FID-OPS-009)

1. Find the push run of `release.yml` for the merge commit:
   `gh api "repos/kemiller2002/fides/actions/workflows/release.yml/runs?branch=main&event=push"`
   and take the run whose `head_sha` is the merge commit. It must have
   `conclusion: success`.
2. List its jobs and steps:
   `gh api repos/kemiller2002/fides/actions/runs/<run id>/jobs`. Record that
   in the job `Build, test, pack and describe the release` the steps
   `Dependency vulnerability gate`, `Test` and
   `Generate the software bill of materials` succeeded (the gate runs before
   `Pack`), and that in the publish job
   `Attest build provenance`, `Create the GitHub release` and
   `Verify the published assets and their attestations` succeeded (none
   skipped).
3. Record the generator version: `CYCLONEDX_VERSION` in `release.yml` at the
   merge commit, which the SBOM's `metadata.tools` must repeat (CycloneDX
   6.3.2 writes `CycloneDX module for .NET` version `6.3.2.0`).
4. Download the release (`gh release download v<version> --repo
   kemiller2002/fides --dir <empty directory>`) and check that
   `fides-sbom.cdx.json` is present, is CycloneDX, lists components, and is
   listed in `checksums.txt` and `echelon-release.json`.
5. Verify every asset that `checksums.txt` lists with
   `scripts/verify-release-asset.sh ASSET checksums.txt`. Every one must print
   `verified`. `checksums.txt` and `echelon-release.json` are not listed in it
   (it cannot list itself, and the manifest is written after it), so the
   script refuses them as unlisted; verify those two with
   `gh attestation verify FILE --repo kemiller2002/fides --signer-workflow
   kemiller2002/fides/.github/workflows/release.yml`, and check that
   `checksums.txt`'s digest is the one `echelon-release.json` records.

## 2. Conditor refusing a tampered asset (FID-OPS-010)

Conditor installs Fides packages into a consumer's `vendor/nuget` feed and
proves each against the Registry's SHA-256 before writing anything. The
Registry records a release only after its attestations verify. So this step
needs the Registry to carry the new Fides release and an `echelon-current`
set that selects it.

1. **Positive.** In a clean worktree of a consumer that already installs
   Fides through the feed (Chrona does), declare Fides at the new version and
   run Conditor's `upgrade --current` against the set that selects it, then
   `conditor verify`. Record that the packages under `vendor/nuget` are the
   new version and the verification passes. Do not merge this worktree unless
   that consumer's upgrade is itself wanted.
2. **Negative.** In a second clean worktree at the same starting commit, put
   the genuine release assets in a mirror directory, append one byte to
   `EchelonFoundry.Fides.<version>.nupkg` there, and run the same upgrade with
   `--artifact-mirror <directory>`. Record that Conditor refuses the package
   against the Registry digest and that nothing under `vendor/nuget`,
   `NuGet.config` or `.conditor` changed (`git status` is clean).
3. Also record `scripts/verify-release-asset.sh` refusing the same modified
   file (`REFUSED ... checksum mismatch`).

## 3. Recording it

1. Write the commands, run URL, step conclusions, asset digests and the
   Conditor output (they hold no secret; never record a token) in
   `docs/runbooks/rehearsals/YYYY-MM-DD-release-evidence.md`, as the index
   describes for rehearsal records.
2. Record it against the work item:
   `./ros work evidence --id WI-0060 --kind test-result --summary "..."
   --reference <run URL> --occurred-at <now>`.
3. Update FID-OPS-009 and FID-OPS-010 in
   `docs/requirements/FIDES-REQUIREMENTS.md`: add `integration` to "Levels
   achieved", the record to "Evidence", and move each to
   `implemented-verified` only when its own acceptance is met (FID-OPS-009 by
   step 1, FID-OPS-010 by step 2). Update the traceability matrix and
   SEC-THR-116's residual risk in `docs/security/THREAT-MODEL.md` to match.
4. Complete WI-0060 with `--evidence` naming the record.

If any step fails, the release is not evidence: follow
[compromised-release.md](compromised-release.md) when an asset does not
verify, and file the failure as a work item otherwise.

## Relies on

FID-OPS-009 (pinned build, vulnerability gate, SBOM), FID-OPS-010 (consumers
and Conditor refuse an unverified asset), FID-CLI-004 (release packaging).
