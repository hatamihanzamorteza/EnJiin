# Phase 3 Progress Log

Branch `phase3/first-run-and-proof`. Same rules as Phase 2: "verified"
means GitHub Actions green on windows-latest, ubuntu-latest AND
macos-latest for the named commit, with the run URL recorded here.
Local evidence alone is stated as local evidence.

## P0 - catalog signing key (the owner's prerequisite)

Commit (this one). The owner asked for the signing key to be handled:

- Production Ed25519 pair generated with
  `tools/GameStudio.CatalogSigner keygen`.
- Public key `ba3ba13991c6e543c23a9f41732b22d6169583fa0861bd69e6213497a6a92e8f`
  embedded in `ProductInfo.CatalogPublicKey`; the all-zero placeholder
  is gone.
- Private key stored only as the `CATALOG_SIGNING_KEY` repository
  secret (verified present through the API afterwards); never printed,
  committed or logged.
- The pair was proven before storage: `CatalogSigner sign` on a sample
  catalog (its fail-closed self-check derives the public key from the
  private key and verifies the detached signature, 64 bytes).
- ADR 0010 records custody and the rotation procedure; the supply-chain
  overview, release runbook and go-public checklist now describe the
  real key instead of the placeholder.

## P1a - headless update commands (ADR 0011)

Commit (this one). Local evidence: 543/543 green on Linux (515 + 28 new),
0 warnings, format gate clean; the commands were also smoke-run
headlessly on Linux through `dotnet run` (status exit 0, check exit 4
on a non-installed copy, JSON parseable). CI evidence recorded below
after the push.

- `EnJiin update check|download|apply|status` on the existing CLI, with
  `--channel stable|beta|nightly`, `--json` and `--no-restart` on apply.
  They drive the production `VelopackUpdateService`,
  `UpdateCoordinator` and `UpdateStateStore` - the exact services the
  GUI's watcher and banner use - never touch a display, and say plainly
  when the copy is not installed (exit 4).
- Stable exit codes: 0 done, 1 failed (feed unavailable, download
  failed, offline or disabled-by-policy), 2 usage, 3 update available
  (check), 4 not installed. `--json` prints one document per command
  with the same fields; the relaxed JSON encoder keeps version strings
  readable.
- Feed redirection stays policy-only (ADR 0011): no user-level
  environment variable exists or is added; the machine policy remains
  the only seam the e2e workflow uses.
- Fix included: the CLI now resolves storage roots with the startup
  pipeline's precedence (policy > environment > default). Before, a
  policy-pinned state root was ignored by `CliSettings.StateRoot`, so
  the CLI would have read and written a different update-state file
  than an installed app on the same machine - exactly what the e2e
  scenarios pin through the policy.
- Tests: 23 command tests against a fake update port (exit codes,
  prose, JSON, refusals, pending-restart idempotence, the
  minimum-version refusal, user-mode vs policy-mode) plus usage-error
  dispatch tests that prove invalid invocations build no services.

## P1b - the e2e update proof + P1c - the manual checklist

Commit `049ddd2`. **Verified: the e2e workflow green on windows-latest,
ubuntu-latest and macos-latest (experimental) for the exact tip**:
https://github.com/hatamihanzamorteza/EnJiin/actions/runs/51929971276
CI green on all three OSes for the same commit:
https://github.com/hatamihanzamorteza/EnJiin/actions/runs/51929975471

- `.github/workflows/e2e.yml` (on demand, called from the release dry
  run, and push-triggered on this branch until it merges) drives six
  scenarios per OS, every one asserted with file hashes, timestamps
  and FakeFeed's request log (`scripts/e2e/README.md` documents the
  exact assertions):
  1. silent install (`Setup.exe --silent`, the flags verified against
     the bundled Velopack's own reference and `--help` output) plus
     headless provisioning from a signed catalog: exactly one
     component download, healthy verification, hashes recorded.
  2. 0.1.0 -> 0.1.1: check exits 3, download, apply --no-restart, the
     installed version becomes 0.1.1, component files byte-identical
     with unchanged timestamps, the workspace marker and the settings
     intact, zero component downloads.
  3. 0.2.0 whose manifest needs a newer component minor: only that
     version downloads (exactly one stub request), side by side with
     the old one; gc keeps the newest two unreferenced versions and
     removes older ones (proven with two imported versions).
  4. a pre-installed stub PostgreSQL (on PATH, and under the EDB
     registry key on Windows) is discovered, health-checked through
     reconciliation and reused: via External, zero downloads, the
     pre-existing installation byte-identical afterwards.
  5. refused, 404 and timeout feeds: update check exits 1 with one
     plain line, diagnose exits 0, nothing crashes.
  6. removing the app (the Add/Remove Programs uninstall on Windows,
     the AppImage / .app elsewhere) leaves the components
     byte-identical and the workspace in place.
- The e2e builds rename the manifest's detect executable to
  `enjiin-stub-postgres` because the GitHub runners ship a real
  PostgreSQL (17.12 on windows-latest, 18.7 on ubuntu-latest) whose
  discovery would legitimately shadow the catalog; only the stub
  answers to the renamed probe. The shipped manifest is restored
  after every publish.
- Facts learned on the way, fixed in the scripts: the root
  `EnJiin.exe` on Windows is a shim that relaunches through
  `Update.exe` (real exit codes come from `current\EnJiin.exe`); an
  apply spawns an updater that must not inherit a stdio pipe; the
  macOS .app must be user-writable after a pkg install; zero-match
  greps under pipefail need a guard; FakeFeed must not write a body
  on HEAD responses (http.sys treats that as undefined).
- Seven e2e runs total on this branch; the first five failed and each
  fix is a commit above (FakeFeed HEAD handling, absolute work
  directories, the runners' real PostgreSQL, the pipe-holding
  updater, the current\ binary, the four-part macOS bundle version,
  the pipefail feed counter, the import entry point, the scenario-6
  baseline).
- `docs/qa/phase2-e2e.md` is shrunk to the three checks that
  genuinely need a human: second-launch window focus, discovery
  against real installer layouts, and the service-state guard.

## P2 - the first-run wizard with consent (R3)

Status: DONE. CI green on windows-latest, ubuntu-latest and
macos-latest at 9aa93d0 (ci: https://github.com/hatamihanzamorteza/EnJiin/actions/runs/51956665070),
and the e2e proof green on all three with all seven scenarios,
including the new first-run one
(https://github.com/hatamihanzamorteza/EnJiin/actions/runs/51956658440).

Getting there took three e2e runs, each with one honest fix:

- cd0dbc5 failed on Linux and macOS: scenario 4 rebuilt the 17.13.0
  stub, rewriting the feed's zip with a hash the published catalog no
  longer recorded, and the first run's download failed the SHA-256
  check. Scenario 4 now reuses the stub built for scenario 3.
- 7073c94 hung on Windows for the whole job timeout: the stub pg_ctl
  spawned the stub server, and on Windows a grandchild inherits every
  inheritable handle even when the child's own stdio is redirected -
  the server kept pg_ctl's redirected pipes to the app open, so the
  app's read-to-EOF after pg_ctl exited never completed. Unix execs
  close the inherited descriptors, which is why only Windows hung.
  The stub pg_ctl now launches the server shell-launched on Windows
  (no handle inheritance at all), and SystemProcessRunner - the
  product's own runner - now bounds the output drain so no leftover
  grandchild can ever hang a run again (three regression tests cover
  the grandchild case, the normal run and the timeout kill). The e2e
  driver also bounds every app invocation, kills hung runs by tree
  and prints the app's own log tail on a breach.
- 9aa93d0 also fixed the Windows bootstrap assertion: JSON escapes
  the path separators, so a text comparison could never match a
  Windows path; the scenario parses the pointer instead.

The full first-run evidence on all three OSes: the unattended first
run exits 0 with "EnJiin is set up with the default locations", the
settings file records the completed first run, the bootstrap pointer
pins the three roots, the component downloads exactly once into the
fresh store, the managed stub database starts and the real migrations
apply, and a second run is a no-op that downloads nothing.

What a user sees now, in order: Welcome (what the wizard collects, that
nothing downloads without consent) -> Storage locations (defaults
pre-filled; each location is validated - writable, not inside the
application folder, free space - and "Change..." opens the system
picker; network and very-long-path choices warn but do not block) ->
Components (one row per required component: found existing / will
download with the exact size from the signed catalog / not needed in
this configuration / not available; explicit consent checkbox per
download; "Use an existing installation..."; inline offline-bundle
import) -> Database (managed local PostgreSQL, or an external server
whose connection string is tested before the step can finish and is
stored only in the OS credential store) -> Provisioning (one progress
line per startup step, cancel, retry, go back and change the choices,
redacted failure diagnostics). The confirmed choices are persisted
through the bootstrap pointer (`EnJiinData/bootstrap.json`), the
settings file and the secret store, so the app and the CLI honour them
on every later launch.

The same screens open from the failure flow: the startup failure
window's recovery panel (StartupRecoveryViewModel) is gone, folded
into the wizard's recovery entry, which opens on the Components step
with the stopped-at step, the message and the redacted diagnostics
(with copy and open-logs) above every screen. The old
StartupFailureWindow remains only for failures before anything could
be reconfigured (another instance owns the machine, no usable storage);
its behaviours and tests are carried by the wizard view-model tests
and the DatabaseChoicePersister tests.

- `--first-run --accept-defaults` is now a true unattended first run:
  the wizard's own view models are driven headlessly (no window, no
  display needed), the command line is the explicit consent to every
  offered download, provisioning runs (components, managed database,
  migrations) and the process exits 0 (1 on failure; "nothing to do"
  exit 0 on an already-configured machine).
- The stub PostgreSQL grew a minimal wire-protocol server (the stub
  pg_ctl launches it, waits for readiness and stops it again): the
  managed database and the real EF Core migrations now run end to end
  in the e2e environment. Verified locally on Linux: the real
  ManagedPostgresProvisioner, the real EF liveness probe and the real
  guarded migrator all pass against the stub (the full transcript is
  in the P1b e2e evidence pattern).
- e2e scenario 6 (new): fresh roots, the unattended first run, the
  settings record the completed first run, the bootstrap pointer pins
  the roots, the component downloads exactly once, the managed
  cluster is initialized, and a second run is a no-op with zero
  downloads. Windows, Linux and macOS scripts all gained it; the
  uninstall scenario is now 7.
- Tests added: 12 first-run wizard view-model tests (the full journey,
  consent, tested external connection string, validation rules,
  bootstrap pointer, retry after going back, cancel, recovery entry),
  6 DatabaseChoicePersister tests (the ported recovery behaviours),
  4 PlanAsync tests in the Infrastructure suite, 5 headless-first-run
  tests, 3 SystemProcessRunner regression tests, and the local stub
  server proof (the real provisioner, the real EF liveness probe and
  the real guarded migrator against the stub, transcript above in the
  P1b pattern). All suites green locally (572 tests) and in CI.

## Decisions this far (owner can override)

- ADR 0012: `--first-run --accept-defaults` runs the wizard's own view
  models headlessly with the command line as the explicit consent and
  exits (0 set up or already set up, 1 failed); the GUI never silently
  applies defaults. The alternative was a separate provisioner command
  or a stdin prompt protocol.

## Next in this branch

P3 (Settings completion), P4 (release preflight and the draft-publish
rehearsal), P5 (the ADR for the directory model, the macOS/Linux
catalog questions, branding docs, licence notices) - each with CI green
on all three OSes and its evidence recorded here.

