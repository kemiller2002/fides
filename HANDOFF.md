# Fides handoff

Fides is the common Echelon authentication and single sign-on (SSO) identity boundary.

## Objective

Build Fides's minimal slices (WI-0003 to WI-0010) so Chrona can sign in
with GitHub and hand Arca a token, then release the packages (WI-0012).

## Current state

See [`context/CURRENT-STATE.md`](context/CURRENT-STATE.md) and the queue
(`./praxis work ready`, `.ros/work/queue.md`).

## Validation

```bash
dotnet build Fides.slnx -c Release
dotnet test Fides.slnx -c Release
./praxis registry check
./praxis validate
```

## Continuity

An executor session is disposable. Before handing off, commit and push the
work, record `./praxis work checkpoint --id ID --occurred-at NOW --summary ...
--next-action ...`, and push the `.ros/` state. A successor reads
`./praxis work context ID --text` and takes over with `./praxis work continue`.

## Unresolved questions

1. The operator's GitHub App registration, AWS account, region and domain
   (needed to deploy, not to build).
2. Whether the client should also report to Aegis once a browser sink
   exists (DF-FIDES-2026-0009 keeps Aegis at the exchange host for now).

## Next action

Read `docs/requirements/READINESS-AND-GAP-REPORT.md`. The owner accepted
DF-FIDES-2026-0010..0015 on 2026-11-09 (WI-0023). WI-0024 (client
correctness) is implemented and verified in simulation (2026-11-29). Take
WI-0028 (identity model: principal, authentication time, recovery guidance) is implemented and awaits review (2026-11-30); FID-IDN-006 and FID-IDN-007 remain deferred. WI-0029 (session lifecycle: maximum lifetime, idle timeout, cross-tab refresh lock) is implemented and awaits review (2026-11-30); the real-browser test of the lock is WI-0054. WI-0053 (sign out everywhere: `POST /v1/revoke-grant`, protocol 2.3.0, `FidesClient.SignOutEverywhere`) is implemented and awaits review (2026-11-30); its live-provider test is WI-0057 and the AWS template needs a redeploy for the new routes. WI-0037 (tenant model: organization key, derived membership, switching, trusted tenant context; protocol 2.2.0) is implemented and awaits review (2026-11-30); its live cross-tenant test and the UI switcher are WI-0055. WI-0030 (operational security: correlation ids, principal in audit, alarms, access-log pin, supply-chain gate and SBOM, smoke test, runbooks) is implemented and awaits review (2026-11-30); the live parts are WI-0059 (deploy, smoke test, rotation rehearsal), WI-0060 (release run, Conditor refusal) and WI-0061 (threat-model review), and per-source rate limiting is WI-0058. Take WI-0040 (token retention) next, in the order of `docs/requirements/backlog-plan.md`. Do not mark a requirement
verified without a `Verifies` test at every required level;
`RequirementsCatalogueTests` will refuse it.
