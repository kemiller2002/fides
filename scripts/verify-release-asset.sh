#!/usr/bin/env bash
# Verifies a Fides release asset before it is used (FID-OPS-010): its SHA-256
# must equal its line in the release's checksums.txt, and its Sigstore build
# provenance must verify against this repository's release workflow. Either
# failing refuses the asset. It is the same check scripts/deploy-aws.sh makes
# for the Lambda package, usable for any asset.
#
#   scripts/verify-release-asset.sh ASSET CHECKSUMS [REPOSITORY]
#
# REPOSITORY defaults to kemiller2002/fides. Needs sha256sum or shasum, and
# the GitHub CLI (`gh`, logged in) unless FIDES_GH names another command.
# Exit status: 0 verified, 1 refused, 64 usage.
set -euo pipefail

[[ $# -ge 2 && $# -le 3 ]] || { echo "usage: $0 ASSET CHECKSUMS [REPOSITORY]" >&2; exit 64; }
asset="$1"; checksums="$2"; repository="${3:-kemiller2002/fides}"
gh="${FIDES_GH:-gh}"
refuse() { printf 'verify-release-asset: REFUSED %s: %s\n' "$(basename "$asset")" "$*" >&2; exit 1; }

[[ -f "$asset" ]] || refuse "no such file"
[[ -f "$checksums" ]] || refuse "no checksums file"

if command -v sha256sum >/dev/null; then actual="$(sha256sum "$asset" | cut -d' ' -f1)"
elif command -v shasum >/dev/null; then actual="$(shasum -a 256 "$asset" | cut -d' ' -f1)"
else refuse "neither sha256sum nor shasum is installed"; fi

name="$(basename "$asset")"
expected="$(grep -E " \*?${name//./\\.}\$" "$checksums" | head -1 | cut -d' ' -f1 || true)"
[[ -n "$expected" ]] || refuse "the checksums file does not list it"
[[ "$expected" == "$actual" ]] || refuse "checksum mismatch (the file is not the one that was released)"

command -v "$gh" >/dev/null || refuse "the GitHub CLI is not installed, so the attestation cannot be verified"
"$gh" attestation verify "$asset" --repo "$repository" --signer-workflow "$repository/.github/workflows/release.yml" >/dev/null 2>&1 \
  || refuse "the Sigstore attestation did not verify"

printf 'verify-release-asset: verified %s (checksum and attestation)\n' "$name"
