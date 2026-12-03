---
id: FIDES-REHEARSAL-2026-12-03-RELEASE-EVIDENCE
title: "Release evidence record: Fides v0.3.0"
status: draft
version: 0.1.0
created: 2026-12-03
updated: 2026-12-03
owners:
  - fides
related_documents:
  - docs/runbooks/release-evidence.md
  - docs/runbooks/README.md
  - docs/requirements/FIDES-REQUIREMENTS.md
  - docs/security/THREAT-MODEL.md
tags: [runbook, release, supply-chain, evidence, rehearsal]
provenance:
  contributions:
    EXE-20261203T092554474Z-c3a5c3cc:
      operations: [created]
      at: 2026-12-03T09:48:35Z
      actor:
        kind: agent
        id: anthropic/claude-code
        provider: anthropic
        model: unknown
        runtime: claude-code
      reason: "Release evidence record for v0.3.0 (WI-0060, FID-OPS-009)"
      evidence: [https://github.com/kemiller2002/fides/actions/runs/47077943600]
---

# Release evidence record: Fides v0.3.0

The record of [release-evidence.md](../release-evidence.md) run against the
first publishing release run with the vulnerability gate and the SBOM step
(WI-0060). Part 1 (FID-OPS-009) is complete and passed. Part 2 (FID-OPS-010,
Conditor installing the genuine package and refusing a tampered one) has not
been run: it needs an `echelon-current` set that selects Fides 0.3.0, and
cutting that set needs the owner's approval. WI-0060 stays blocked on exactly
that.

- **Who ran it:** agent `anthropic/claude-code` (Claude Code, hosted
  sandbox), execution `EXE-20261203T092554474Z-c3a5c3cc`, in an
  owner-authorized completion sprint. No token or secret is recorded here.
- **Start:** 2026-12-03T09:43Z. **End of part 1:** 2026-12-03T09:50Z.
- **Release:** <https://github.com/kemiller2002/fides/releases/tag/v0.3.0>,
  tag `v0.3.0`, published 2026-12-03T09:42:21Z, not a draft or prerelease,
  target `c15e9c00c49b2f242eb8d280253c7cbdba9f43d1` (merge of PR #46).
- **Run:** <https://github.com/kemiller2002/fides/actions/runs/47077943600>
  (`release.yml`, event `push`, branch `main`, head
  `c15e9c00c49b2f242eb8d280253c7cbdba9f43d1`, attempt 1, conclusion
  `success`, 09:37:58Z to 09:42:56Z).

## 1. The release run (FID-OPS-009)

### 1.1 Run and steps (09:43Z)

```sh
gh api "repos/kemiller2002/fides/actions/workflows/release.yml/runs?branch=main&event=push"
gh api repos/kemiller2002/fides/actions/runs/47077943600/jobs
gh api repos/kemiller2002/fides/actions/jobs/<job id>/logs
```

Job `Build, test, pack and describe the release`
([144155044153](https://github.com/kemiller2002/fides/actions/runs/47077943600/job/144155044153)),
conclusion `success`:

| Step | Conclusion | Log |
|---|---|---|
| Build | success | |
| Dependency vulnerability gate | success | `scripts/check-vulnerabilities.sh`: all eight projects "no vulnerable packages given the current sources"; `check-vulnerabilities: no vulnerable packages in any project` |
| Test | success | Fides.Hosting.Aws.Tests 134 passed, 0 failed; Fides.Tests 583 passed, 0 failed |
| Pack | success | runs after the gate and the tests |
| Generate the software bill of materials | success | `Tool 'cyclonedx' (version '6.3.2') was successfully installed.`; `Creating CycloneDX BOM` |
| Package the AWS Lambda function | success | |
| Generate the Echelon release manifest | success | |
| Validate the release manifest against the Registry schema | success | |

Job `Publish (GitHub release; nuget.org when NUGET_USER is set)`
([144156037328](https://github.com/kemiller2002/fides/actions/runs/47077943600/job/144156037328)),
conclusion `success`:

| Step | Conclusion | Log |
|---|---|---|
| Verify the artifacts against their checksums | success | |
| Decide what this version still needs | success | notice: `NUGET_USER` is not set, nuget.org publication is dormant (DF-FIDES-2026-0006) |
| Attest build provenance | success | `Attestation created for 8 subjects`, Public Good Sigstore instance, uploaded to Rekor; <https://github.com/kemiller2002/fides/attestations/75697493> |
| Create the GitHub release | success | |
| Verify the published assets and their attestations | success | `attestation verified:` for all eight assets |
| setup-dotnet, NuGet login, Push the packages to nuget.org | skipped | expected: nuget.org publication is dormant |

None of the steps the runbook names was skipped.

### 1.2 Generator version (09:44Z)

`CYCLONEDX_VERSION: "6.3.2"` in `.github/workflows/release.yml` at
`c15e9c0`. The published SBOM repeats it: `metadata.tools.components` holds
`CycloneDX module for .NET` version `6.3.2.0`.

### 1.3 The release and its SBOM (09:44Z)

Downloaded every asset into an empty directory through the REST asset
endpoint (`gh release download` needs GraphQL, which this sandbox refuses;
the bytes are the same):

```sh
gh api -H 'Accept: application/octet-stream' repos/kemiller2002/fides/releases/assets/<asset id> > <name>
```

| Asset | Bytes | SHA-256 (local = GitHub asset digest) | In checksums.txt | In echelon-release.json |
|---|---:|---|---|---|
| EchelonFoundry.Fides.0.3.0.nupkg | 205717 | `7fd9ccc9e322b1037872328921898a4a6951c2ef160954eccdd0d3638f51e945` | yes | yes |
| EchelonFoundry.Fides.Arca.0.3.0.nupkg | 8566 | `72383596a71dd95e11ac5ae24db462c887f94ad14bda9d10e181a93452f86181` | yes | yes |
| EchelonFoundry.Fides.Client.0.3.0.nupkg | 93982 | `a057e209304a8e1af344f01a83f4cbb47140de906eccac7499bf37385a2bb75c` | yes | yes |
| EchelonFoundry.Fides.Hosting.0.3.0.nupkg | 23322 | `395fca1f9ecdd36db3931f3ceed39cb66ef3bae838e4cf8cad23dc9b63238a7f` | yes | yes |
| fides-exchange-linux-arm64.zip | 36254941 | `fad50ebe6ed63227e49103cfdae9795aa3b69330ebe231ef55688336c7ce446d` | yes | yes |
| fides-sbom.cdx.json | 14421 | `272dcd356d74ecf11ff2ae9f2b6931debe9eb4a771e876bdd6e9a3614e8d3620` | yes | yes (also `evidence.sbom`) |
| checksums.txt | 599 | `1463928ef1e9cc79081a1753638d901f32eec3e389539457b4b811f62ec3233a` | no (it cannot list itself) | yes |
| echelon-release.json | 2389 | `9df28fecd436a288cf5baefe85fa9d003fd8116bdfce1d1a034ba1b92df0137d` | no | no (it is the manifest) |

`fides-sbom.cdx.json` is CycloneDX (`bomFormat: CycloneDX`, `specVersion`
1.7) and lists 11 components.

### 1.4 Every asset verified (09:45Z)

`scripts/verify-release-asset.sh` from `c15e9c0`, `gh` 2.89.0:

```text
$ scripts/verify-release-asset.sh EchelonFoundry.Fides.0.3.0.nupkg checksums.txt
verify-release-asset: verified EchelonFoundry.Fides.0.3.0.nupkg (checksum and attestation)
$ scripts/verify-release-asset.sh EchelonFoundry.Fides.Arca.0.3.0.nupkg checksums.txt
verify-release-asset: verified EchelonFoundry.Fides.Arca.0.3.0.nupkg (checksum and attestation)
$ scripts/verify-release-asset.sh EchelonFoundry.Fides.Client.0.3.0.nupkg checksums.txt
verify-release-asset: verified EchelonFoundry.Fides.Client.0.3.0.nupkg (checksum and attestation)
$ scripts/verify-release-asset.sh EchelonFoundry.Fides.Hosting.0.3.0.nupkg checksums.txt
verify-release-asset: verified EchelonFoundry.Fides.Hosting.0.3.0.nupkg (checksum and attestation)
$ scripts/verify-release-asset.sh fides-exchange-linux-arm64.zip checksums.txt
verify-release-asset: verified fides-exchange-linux-arm64.zip (checksum and attestation)
$ scripts/verify-release-asset.sh fides-sbom.cdx.json checksums.txt
verify-release-asset: verified fides-sbom.cdx.json (checksum and attestation)
$ scripts/verify-release-asset.sh checksums.txt checksums.txt
verify-release-asset: REFUSED checksums.txt: the checksums file does not list it
$ scripts/verify-release-asset.sh echelon-release.json checksums.txt
verify-release-asset: REFUSED echelon-release.json: the checksums file does not list it
```

The two refusals are the script working as designed, not a failed asset:
`checksums.txt` cannot list itself and is written before the manifest, so
neither is in it. Both are subjects of the same build-provenance
attestation, and were verified directly:

```text
$ gh attestation verify checksums.txt --repo kemiller2002/fides --signer-workflow kemiller2002/fides/.github/workflows/release.yml
exit 0
$ gh attestation verify echelon-release.json --repo kemiller2002/fides --signer-workflow kemiller2002/fides/.github/workflows/release.yml
exit 0
```

The verified attestation names signer
`https://github.com/kemiller2002/fides/.github/workflows/release.yml@refs/heads/main`,
source digest `c15e9c00c49b2f242eb8d280253c7cbdba9f43d1` and run
`https://github.com/kemiller2002/fides/actions/runs/47077943600/attempts/1`,
and its eight subjects are exactly the eight assets with the digests above.
`checksums.txt`'s digest is also the one `echelon-release.json` records for
it.

**Result of part 1:** the release run passed the vulnerability gate before
packing and published the CycloneDX 6.3.2 SBOM, covered by `checksums.txt`,
the manifest and the attestation. FID-OPS-009's acceptance is met at
integration level.

## 2. Conditor refusing a tampered asset (FID-OPS-010): not run

Pending. The positive and negative Conditor runs need the Registry to carry
Fides 0.3.0 (prepared separately in kemiller2002/echelon-registry, awaiting
merge) and an `echelon-current` set that selects it. Cutting that set changes
what every consumer installs and needs the owner's approval, so it was not
done. Step 2.3 (`verify-release-asset.sh` refusing a modified file) is left
with the Conditor runs so that all three use the same modified file.

FID-OPS-010 therefore stays `implemented-unverified`. The genuine assets
passing `verify-release-asset.sh` above is consumer-side evidence for its
positive path only.

## Failed or surprising results

- `verify-release-asset.sh` refuses `checksums.txt` and
  `echelon-release.json` (above). The runbook said every asset must print
  `verified`; it now says how those two are verified instead.
- `gh release download` is unavailable in this sandbox (GraphQL is refused);
  the REST asset endpoint was used, and every local digest equals GitHub's
  asset digest.
- The nuget.org steps were skipped, as intended while `NUGET_USER` is unset.

## Changed in the runbook as a result

Part 1 step 5 of [release-evidence.md](../release-evidence.md) now verifies
`checksums.txt` and `echelon-release.json` with `gh attestation verify`, since
the checksums file lists neither.
