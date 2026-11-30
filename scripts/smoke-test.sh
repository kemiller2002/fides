#!/usr/bin/env bash
# The deployment smoke test (FID-OPS-013): what must be true of a deployed
# Fides exchange before anyone relies on it. The operator runs it; nothing in
# this repository runs it against a real deployment.
#
#   scripts/smoke-test.sh --url https://auth.example.com \
#       --origin https://app.example [--origin ...] \
#       [--unregistered-origin https://not-registered.example] \
#       [--signed-in] [--repeat N --interval SECONDS]
#
# Automatic checks, each against the live exchange:
#   1. a preflight from every registered origin is answered 204 with that exact
#      origin allowed, and never with credentials allowed;
#   2. a preflight from an unregistered origin is refused 403 and no origin is allowed;
#   3. a malformed request is a typed 400 refusal, so the function started with a
#      valid configuration (a 5xx here means the deployment is broken);
#   4. every answer carries X-Fides-Request-Id (FID-OPS-004).
# The fourth requirement, one live sign-in, needs a person and a browser: sign
# in once from a registered application, then pass --signed-in (or answer the
# prompt). Without that confirmation the result is INCOMPLETE, exit status 2,
# never PASS. --repeat re-runs the automatic checks, for watching a change such
# as a secret rotation (docs/runbooks/client-secret-rotation.md).
#
# Exit status: 0 passed, 1 a check failed, 2 incomplete (no live sign-in), 64 usage.
# Needs curl. Runs on bash 3.2. Nothing here handles a secret or a token.
set -euo pipefail

CURL="${FIDES_CURL:-curl}"
URL=""; ORIGINS=(); UNREGISTERED="https://not-registered.invalid"
SIGNED_IN=0; REPEAT=1; INTERVAL=10; ALLOW_LOOPBACK=0

usage() { sed -n '2,26p' "$0" | sed 's/^# \{0,1\}//' >&2; exit 64; }
die() { printf 'smoke-test: %s\n' "$*" >&2; exit 64; }

while [[ $# -gt 0 ]]; do
  case "$1" in
    --url) URL="${2:-}"; shift 2 ;;
    --origin) ORIGINS+=("${2:-}"); shift 2 ;;
    --unregistered-origin) UNREGISTERED="${2:-}"; shift 2 ;;
    --signed-in) SIGNED_IN=1; shift ;;
    --repeat) REPEAT="${2:-}"; shift 2 ;;
    --interval) INTERVAL="${2:-}"; shift 2 ;;
    --allow-loopback-http) ALLOW_LOOPBACK=1; shift ;;
    -h|--help) usage ;;
    *) die "unknown argument: $1" ;;
  esac
done

[[ -n "$URL" ]] || die "--url is required"
[[ ${#ORIGINS[@]} -gt 0 ]] || die "at least one --origin (a registered origin) is required"
[[ "$REPEAT" =~ ^[0-9]+$ && "$REPEAT" -ge 1 ]] || die "--repeat must be a positive number"
[[ "$INTERVAL" =~ ^[0-9]+$ ]] || die "--interval must be a number of seconds"
URL="${URL%/}"
case "$URL" in
  https://*) ;;
  http://127.0.0.1*|http://localhost*) [[ "$ALLOW_LOOPBACK" -eq 1 ]] || die "plain http is refused; --allow-loopback-http is for a local emulation only" ;;
  *) die "--url must be https://..." ;;
esac

FAILURES=0
WORK="$(mktemp -d)"; trap 'rm -rf "$WORK"' EXIT

fail() { printf '    FAIL  %s\n' "$*"; FAILURES=$((FAILURES + 1)); }
pass() { printf '    ok    %s\n' "$*"; }

# request METHOD PATH ORIGIN [BODY] -> sets STATUS, HEADERS (file), BODY_FILE
request() {
  local method="$1" path="$2" origin="$3" body="${4-}"
  local args=(-s -m 20 -X "$method" -D "$WORK/headers" -o "$WORK/body" -w '%{http_code}')
  [[ -n "$origin" ]] && args+=(-H "Origin: $origin")
  if [[ -n "$body" ]]; then args+=(-H 'Content-Type: application/json' --data "$body"); fi
  STATUS="$("$CURL" "${args[@]}" "$URL$path" 2>/dev/null || true)"
  [[ -n "$STATUS" ]] || STATUS="000"
}

header() { grep -i "^$1:" "$WORK/headers" 2>/dev/null | head -1 | cut -d: -f2- | tr -d '\r' | sed 's/^ *//' || true; }

has_request_id() {
  local id; id="$(header X-Fides-Request-Id)"
  [[ "$id" =~ ^[A-Za-z0-9._:=-]{1,128}$ ]]
}

run_checks() {
  local origin
  for origin in "${ORIGINS[@]}"; do
    request OPTIONS /v1/token "$origin"
    if [[ "$STATUS" == "204" && "$(header Access-Control-Allow-Origin)" == "$origin" && -z "$(header Access-Control-Allow-Credentials)" ]]; then
      pass "preflight from registered origin $origin -> 204, that origin allowed"
    else
      fail "preflight from registered origin $origin -> $STATUS (expected 204 allowing exactly that origin)"
    fi
    has_request_id && pass "  the answer carries X-Fides-Request-Id" || fail "  the answer carries no usable X-Fides-Request-Id"
  done

  request OPTIONS /v1/token "$UNREGISTERED"
  if [[ "$STATUS" == "403" && -z "$(header Access-Control-Allow-Origin)" ]]; then
    pass "preflight from unregistered origin $UNREGISTERED -> 403, no origin allowed"
  else
    fail "preflight from unregistered origin $UNREGISTERED -> $STATUS (expected 403 and no Access-Control-Allow-Origin)"
  fi
  has_request_id && pass "  the refusal carries X-Fides-Request-Id" || fail "  the refusal carries no usable X-Fides-Request-Id"

  request POST /v1/token "${ORIGINS[0]}" '{}'
  if [[ "$STATUS" == "400" ]] && grep -q '"malformed_request"' "$WORK/body"; then
    pass "a malformed request -> 400 malformed_request (the function runs with a valid configuration)"
  else
    fail "a malformed request -> $STATUS (expected 400 malformed_request; a 5xx means the deployment is broken: read the function's log group)"
  fi
  has_request_id && pass "  the answer carries X-Fides-Request-Id" || fail "  the answer carries no usable X-Fides-Request-Id"
}

printf 'smoke-test: %s\n' "$URL"
RUN=1
while [[ "$RUN" -le "$REPEAT" ]]; do
  [[ "$REPEAT" -gt 1 ]] && printf '  run %s of %s at %s\n' "$RUN" "$REPEAT" "$(date -u +%Y-%m-%dT%H:%M:%SZ)"
  run_checks
  RUN=$((RUN + 1))
  [[ "$RUN" -le "$REPEAT" ]] && sleep "$INTERVAL"
done

if [[ "$FAILURES" -gt 0 ]]; then
  printf 'smoke-test: FAILED (%s failed check(s)); do not rely on this deployment\n' "$FAILURES"
  exit 1
fi

if [[ "$SIGNED_IN" -ne 1 && -t 0 ]]; then
  read -rp "    Did you complete one live sign-in from a registered application just now? [y/N]: " answer
  [[ "$answer" =~ ^[Yy] ]] && SIGNED_IN=1
fi

if [[ "$SIGNED_IN" -ne 1 ]]; then
  printf 'smoke-test: INCOMPLETE: the automatic checks passed, but no live sign-in is confirmed.\n'
  printf '            Sign in once from a registered application, then re-run with --signed-in.\n'
  exit 2
fi
printf 'smoke-test: PASS at %s (automatic checks and a confirmed live sign-in)\n' "$(date -u +%Y-%m-%dT%H:%M:%SZ)"
