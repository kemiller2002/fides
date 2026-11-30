#!/usr/bin/env bash
# Requirement verification for the Fides UI (FID-TEST-014, WI-0034).
#
#   scripts/verify-requirements.sh [OUT_DIR]
#
# 1. Checks that requirements/ui-verification-manifest.json is exactly what
#    `praxis requirements manifest compile` produces from
#    requirements/ui-catalog.json (CURRENT), so the obligations cannot drift.
# 2. Runs `dokimos verification requirements` against the manifest, the UI
#    source and any browser observations in requirements/observations (none
#    exist until the Fides UI is built, WI-0031), and writes the report to
#    OUT_DIR/requirement-verification.json (default artifacts/requirements).
#
# Dokimos is the pinned release in conditor.json. It is downloaded from the
# release and refused unless its SHA-256 equals the digest below, which is the
# one Dokimos publishes in dokimos-checksums.txt. DOKIMOS (a path) overrides
# the download for local runs.
#
# Exit status: 0 the manifest is current and Dokimos accepted every mandatory
# obligation; 4 current but not accepted (the expected state until the UI
# exists: the report names every unmet obligation); 1 the manifest is stale or
# the verifier failed to run.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
out="${1:-$root/artifacts/requirements}"
version="0.11.1"
linux_x64_sha256="31578ce40622823c323cd2d9699aebd08c98503c59122d61b4bc98e6f06dc337"
catalog="$root/requirements/ui-catalog.json"
manifest="$root/requirements/ui-verification-manifest.json"
mkdir -p "$out"

"$root/praxis" requirements manifest check --catalog "$catalog" --manifest "$manifest" \
  || { echo "verify-requirements: the manifest is stale; recompile it with praxis requirements manifest compile" >&2; exit 1; }

dokimos="${DOKIMOS:-}"
if [[ -z "$dokimos" ]]; then
  tmp="$(mktemp -d)"
  trap 'rm -rf "$tmp"' EXIT
  curl -fsSL -o "$tmp/dokimos.tar.gz" "https://github.com/kemiller2002/dokimos/releases/download/dokimos-v$version/dokimos-linux-x64.tar.gz"
  actual="$(sha256sum "$tmp/dokimos.tar.gz" | cut -d' ' -f1)"
  [[ "$actual" == "$linux_x64_sha256" ]] || { echo "verify-requirements: REFUSED the Dokimos download (checksum $actual)" >&2; exit 1; }
  tar -xzf "$tmp/dokimos.tar.gz" -C "$tmp"
  chmod +x "$tmp/dokimos"
  dokimos="$tmp/dokimos"
fi

args=(verification requirements --manifest "$manifest" --root "$root" --candidate "$(git -C "$root" rev-parse HEAD)" --out "$out/requirement-verification.json")
if [[ -d "$root/requirements/observations" ]]; then
  args+=(--observations "$root/requirements/observations")
  [[ -f "$root/requirements/observations/playwright.json" ]] && args+=(--results "$root/requirements/observations/playwright.json")
fi

status=0
"$dokimos" "${args[@]}" || status=$?
case "$status" in
  0) echo "verify-requirements: accepted" ;;
  4) echo "verify-requirements: manifest current; not accepted (no Fides UI to observe yet, WI-0031)" ;;
  *) echo "verify-requirements: Dokimos failed to run (exit $status)" >&2; exit 1 ;;
esac
exit "$status"
