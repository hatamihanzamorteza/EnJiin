# ADR 0011: Headless update commands with a policy-only feed seam

Date: 2026-12-26
Status: accepted

## Context

The update promise (install -> update -> heavy components stay) could
not be proven in automation: checks, downloads and applies went
through the GUI's watcher and banner, which need a window. The e2e
workflow (Phase 3, P1) needs to drive an installed copy through real
updates and assert on files, versions and component state.

Two constraints shape the design:

- The commands must exercise the same code an installed desktop app
  runs, or the proof is about a different program.
- The feed address must not become user-overridable. Velopack applies
  whatever the feed serves; a user-level feed variable would let any
  local process point an installed application at an attacker's
  update server.

## Decision

- `EnJiin update check|download|apply|status` join the existing CLI
  (CliProgram), built on the production `IUpdateService`
  (VelopackUpdateService), `UpdateCoordinator` and `UpdateStateStore`
  the GUI uses - never a parallel implementation. No display is
  touched; the GUI's watcher/banner marshalling stays in the watcher.
- `update apply` defaults to apply-and-restart; `--no-restart` stages
  the update for the next process exit, so a scripted run applies the
  update by letting the CLI process exit and relaunching.
- Stable exit codes: 0 done, 1 failed (feed unavailable, download
  failed, offline or disabled-by-policy), 2 usage, 3 update available
  (check), 4 not an installed copy. `--json` prints one document per
  command with the same fields.
- An explicit command bypasses the check interval and the user's own
  manual/disabled preference (the user is asking), but never the
  machine policy: offline or disabled-by-policy refuses with exit 1.
- Feed redirection stays exactly where ADR 0009 put it: the machine
  policy's `updateFeedUrl` (an administrator's file) or the default
  GitHub Releases. No user-level environment variable is added, and
  none is wanted later.
- The e2e workflow redirects through that policy on ephemeral
  runners: a policy file pointing at a FakeFeed instance and pinning
  a throwaway catalog public key. Nothing about the shipped binary is
  test-aware.
- The CLI resolves storage roots with the startup pipeline's
  precedence (policy > environment > default), so the update state an
  installed app writes is the state the CLI reads; this fixed a real
  gap where a policy-pinned state root was ignored by the CLI.

## Alternatives

- A user-level `ENJIIN_UPDATE_FEED` variable: rejected, the security
  argument above; machine policy covers enterprise mirrors.
- A separate updater executable: rejected - a second trusted binary
  and a second code path to keep behaviour-identical, and it cannot
  prove the GUI's own path.
- Driving the GUI in CI (automated input): rejected - needs a desktop
  session on runners, slow and flaky, and still proves nothing about
  the headless surfaces.

## Consequences

- The install -> update -> keep-components loop is now drivable and
  assertable end to end (e2e.yml); the update policy behaviours
  (interval, backoff, minimum version, mode precedence) keep their
  unit tests against the same coordinator.
- Scripts and IT admins get the same controls as the UI
  (`update check --channel beta --json`).
- `apply` relies on Velopack's exit-hook model: the updater never
  swaps files under a running app, GUI or CLI - the process exits
  first, which is what the flag naming makes explicit
  (`--no-restart`).
