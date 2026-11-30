#!/usr/bin/env bash
# The dependency vulnerability gate (FID-OPS-009). Fails when any project in
# the solution, including transitive dependencies, uses a package with a
# published advisory, and fails closed when the check could not be made:
# `dotnet list package --vulnerable` exits 0 either way, so the report itself
# is read.
#
#   scripts/check-vulnerabilities.sh              run the check against Fides.slnx
#   scripts/check-vulnerabilities.sh --report F   judge a saved report (for tests)
#
# Exit status: 0 clean, 1 vulnerable or the check was incomplete, 64 usage.
set -euo pipefail

report=""
case "${1-}" in
  "") ;;
  --report) report="${2:-}"; [[ -f "$report" ]] || { echo "check-vulnerabilities: no such report: $report" >&2; exit 64; } ;;
  *) echo "usage: $0 [--report FILE]" >&2; exit 64 ;;
esac

if [[ -z "$report" ]]; then
  report="$(mktemp)"; trap 'rm -f "$report"' EXIT
  # A vulnerable package is a finding, not an error, so the status is not the verdict.
  dotnet list "$(dirname "$0")/../Fides.slnx" package --vulnerable --include-transitive >"$report" 2>&1 || true
fi
cat "$report"

if grep -qi 'has the following vulnerable packages' "$report"; then
  echo "check-vulnerabilities: FAILED: a dependency has a published advisory (listed above)" >&2
  exit 1
fi
# NU1900 and its relatives mean the advisory source could not be read: not a clean result.
if grep -Eq 'NU1900|NU1901|error' "$report"; then
  echo "check-vulnerabilities: FAILED: the advisory data could not be read, so a clean result is unproven" >&2
  exit 1
fi
if ! grep -q 'has no vulnerable packages' "$report"; then
  echo "check-vulnerabilities: FAILED: the report names no checked project" >&2
  exit 1
fi
echo "check-vulnerabilities: no vulnerable packages in any project"
