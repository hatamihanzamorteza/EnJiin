# Performance budgets

The budgets below are promises the release pipeline and the e2e proofs
can actually check. A budget without a measurement is a wish; each
budget names where its number comes from. Current baselines were
measured on the CI runners (the e2e and real-postgres workflow logs)
and the local development machine on 2026-12-27; they are starting
points, ratcheted down as the product matures.

## First run (the wizard's provisioning)

| Budget | Value | Measured |
| --- | --- | --- |
| Wizard to ready (no component download) | under 30 s | e2e scenario "first run" |
| Component download + install + health check | under 3 min on a 25 MB archive at 10 Mbps | real-postgres workflow timings |
| First-run wall clock on the reference machine | recorded per release in the release notes | dry-run workflow |

## Updates

| Budget | Value | Measured |
| --- | --- | --- |
| `update check` (feed reachable) | under 5 s warm | e2e update proof |
| `update check` (feed unreachable, offline) | under 10 s (quiet failure) | e2e "unreachable feed" |
| Apply + restart loop | under 90 s | e2e update proof |

## Startup and steady state

| Budget | Value | Measured |
| --- | --- | --- |
| Cold start to dashboard (set-up machine) | under 5 s | manual checklist (go-public) |
| Managed cluster stop on exit | never blocks the exit path (already guaranteed: the exit path never waits on a refusing cluster) | code contract + tests |

## Build and release

| Budget | Value | Measured |
| --- | --- | --- |
| CI (per OS) | under 15 min | ci workflow history |
| e2e proof (per OS) | under 25 min | e2e workflow history |
| Release pipeline (all OSes + catalog) | under 45 min | release dry run |
| Test suite (local, Release) | under 3 min | coverage ratchet run |

A regression that breaks a budget is a bug in the change that caused
it, not a reason to raise the budget; the ratchet moves one way.
