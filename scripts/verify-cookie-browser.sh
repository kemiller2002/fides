#!/bin/sh
# Shows, in a real Chromium, what the browser does with the sealed refresh
# cookie's attributes (WI-0064, FID-SES-008): HttpOnly hides it from
# document.cookie, a same-site credentialed fetch sends it, a cross-site one and
# a /v1 one do not, and a deleting Set-Cookie removes it. The Set-Cookie values
# are the exchange's own, written by CookieBrowserFixtureTests. Needs the .NET
# SDK, Node 18+ and Playwright with Chromium: set PLAYWRIGHT_BROWSERS_PATH and
# NODE_PATH to an existing install, or let this install Playwright 1.63.0 under
# a temporary directory.
set -eu
root="$(CDPATH= cd -- "$(dirname -- "$0")/.." && pwd)"
dotnet test "$root/tests/Fides.Tests/Fides.Tests.fsproj" --filter "FullyQualifiedName~CookieBrowserFixtureTests" >/dev/null
if ! NODE_PATH="${NODE_PATH:-}" node -e 'require("playwright")' 2>/dev/null; then
  tools="$(mktemp -d)"
  (cd "$tools" && npm install --no-save --no-audit --no-fund playwright@1.63.0 >/dev/null && npx playwright install --with-deps chromium >/dev/null)
  NODE_PATH="$tools/node_modules"
  export NODE_PATH
fi
result="$(node "$root/tests/browser/cookie-check.mjs" "$root/dist/cookie-fixture.json")"
printf '%s\n' "$result"
case "$result" in
  *FIDES-COOKIE-BROWSER-OK*) exit 0 ;;
  *) exit 1 ;;
esac
