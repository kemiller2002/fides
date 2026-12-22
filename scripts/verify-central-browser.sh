#!/bin/sh
# Drives a real Chromium through the central authority's sign-in, cross-site
# single sign-on, application isolation and logout (WI-0076; evidence towards
# FID-CEN-020). The authority and GitHub simulator run in-process in the test;
# the browser sees real HTTPS origins through Playwright routing. Needs the
# .NET SDK, Node 18+ and Playwright with Chromium on NODE_PATH.
set -eu
root="$(CDPATH= cd -- "$(dirname -- "$0")/.." && pwd)"
FIDES_CENTRAL_BROWSER=1 dotnet test "$root/tests/Fides.Tests/Fides.Tests.fsproj" -c Release \
  --filter "FullyQualifiedName~CentralBrowserTests" --logger "console;verbosity=normal"
