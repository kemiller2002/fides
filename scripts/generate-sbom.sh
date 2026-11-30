#!/usr/bin/env bash
# Writes the release's software bill of materials (FID-OPS-009): a CycloneDX
# document of every package the shipped projects depend on, directly or
# transitively, test projects excluded. The generator is pinned; the release
# workflow installs exactly that version.
#
#   scripts/generate-sbom.sh VERSION OUTPUT-DIRECTORY
#
# Writes OUTPUT-DIRECTORY/fides-sbom.cdx.json. Needs `dotnet-CycloneDX` on PATH.
set -euo pipefail
[[ $# -eq 2 ]] || { echo "usage: $0 VERSION OUTPUT-DIRECTORY" >&2; exit 64; }
[[ "$1" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] || { echo "generate-sbom: VERSION must be X.Y.Z" >&2; exit 64; }
command -v dotnet-CycloneDX >/dev/null || { echo "generate-sbom: dotnet-CycloneDX is not installed" >&2; exit 1; }
mkdir -p "$2"
dotnet-CycloneDX "$(dirname "$0")/../Fides.slnx" --exclude-test-projects --set-name Fides --set-version "$1" \
  --output "$2" --output-format Json --filename fides-sbom.cdx.json
test -s "$2/fides-sbom.cdx.json"
grep -q '"bomFormat": *"CycloneDX"' "$2/fides-sbom.cdx.json"
grep -q '"components"' "$2/fides-sbom.cdx.json" || { echo "generate-sbom: the SBOM lists no component" >&2; exit 1; }
echo "generate-sbom: wrote $2/fides-sbom.cdx.json"
