#!/bin/sh
# Runs the Fides sign-in screens (WI-0031, FID-UX-002..015) in a real Chromium
# under the strict policy in docs/client/UI.md: keyboard, axe WCAG 2.2 AA,
# 320px and 200% text, every failure class, the lifetime warning, framing and
# injected-script refusal. The exchange's answers are its own, written by
# UiEngineTests against the simulated GitHub. Needs the .NET 10 SDK with the
# wasm-tools workload, Node 18+, and Playwright with Chromium plus
# @axe-core/playwright: set PLAYWRIGHT_BROWSERS_PATH and NODE_PATH to an
# existing install, or let this install Playwright 1.63.0 and
# @axe-core/playwright 4.13.0 under a temporary directory.
set -eu
root="$(CDPATH= cd -- "$(dirname -- "$0")/.." && pwd)"
dotnet test "$root/tests/Fides.Tests/Fides.Tests.fsproj" --filter "FullyQualifiedName~UiEngineTests" >/dev/null
"$root/scripts/build-ui.sh" "$root/dist/ui" >/dev/null
if ! NODE_PATH="${NODE_PATH:-}" node -e 'require("playwright"); require("@axe-core/playwright")' 2>/dev/null; then
  tools="$(mktemp -d)"
  (cd "$tools" && npm install --no-save --no-audit --no-fund --legacy-peer-deps playwright@1.63.0 @axe-core/playwright@4.13.0 >/dev/null && npx playwright install --with-deps chromium >/dev/null)
  NODE_PATH="$tools/node_modules${NODE_PATH:+:$NODE_PATH}"
  export NODE_PATH
fi
# Print every check even when the run fails part-way.
result="$(node "$root/tests/browser/ui-check.mjs" "$root/dist/ui" "$root/dist/ui-fixture.json" 2>&1)" || true
printf '%s\n' "$result"
case "$result" in
  *FIDES-UI-BROWSER-OK*) exit 0 ;;
  *) exit 1 ;;
esac
