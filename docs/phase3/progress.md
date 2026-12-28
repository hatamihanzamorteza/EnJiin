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

## P2b - data safety and consent follow-ups (the review of P2)

- **PostgreSQL major-version safety.** The cluster's own `PG_VERSION` is
  the recorded truth of its major, and every later resolution is bound
  to it: the pin is intersected into the accepted range before any
  origin (policy pin, user path, managed store, discovery) is
  consulted, so a PostgreSQL 18 appearing on a machine can never take
  over an existing 17 cluster, and a machine-policy pin onto another
  major is refused with an explanation instead of breaking the data.
  The shipped manifest pins `>=17.0 <18` (the catalog ships 17.12),
  and an open-ended range for a stateful (`service`-kind) requirement
  is now a manifest error at build time - caught by parse-time
  validation and by a test that loads the very embedded manifest the
  build ships. The provisioner is the hard gate: it runs
  `postgres --version` (the authoritative version of the binaries on
  disk, not a recorded label) and refuses - with a plain message
  naming the three ways out - when the binary major differs from the
  cluster's, when a brand-new cluster would leave the accepted range,
  or when the server binary cannot run at all. An existing data
  directory is never re-initialized and never deleted.
- **The explicit database upgrade flow.** `EnJiin database
  upgrade-plan` prints the verified, reversible steps (stop, back up
  the whole data directory, initialize the new cluster, dump/restore,
  verify the table counts, swap by rename, keep the backup and the old
  data); `EnJiin database upgrade --confirm --target-dir <bin>`
  executes them. A failure at any step leaves the original cluster
  untouched, and PostgreSQL data never moves to an older major. The
  real 16 -> 17 upgrade runs in the real-postgres workflow (below).
- **Standing consent (ADR 0013).** The wizard records one consent per
  ticked download row - the component id, the major version and the
  exact approved size - into the settings file. A later launch may
  download that component without asking only when it is the same id,
  the same major and no more bytes, always with visible progress
  (startup log, diagnose output) - anything else (a new component, a
  different major, a larger download, or a policy of "ask") reports
  the component unusable with a message that names the size, and the
  wizard's Components step reopens through the recovery flow. The
  machine policy can force allow / ask / deny
  (`componentDownloadPolicy` in policy.json). Explicit requests - the
  wizard's ticked boxes, `components install`, `--first-run
  --accept-defaults` - are consent by themselves and are never
  blocked.
- **Windows C++ runtime (ADR 0014).** Verified in the vendor's own
  materials: the EDB PostgreSQL binaries are built with the MSVC v143
  toolset and require the Microsoft Visual C++ 2015-2022 x64
  Redistributable. The framework-dependent Windows installer now
  declares `vcredist143-x64` as a Velopack framework prerequisite
  (Setup installs it when missing), the wizard's Components page
  detects it (the registry key the redistributable writes, then a
  load probe of vcruntime140.dll / vcruntime140_1.dll) and shows an
  actionable message with the official Microsoft download
  (https://aka.ms/vs/17/release/vc_redist.x64.exe) before any
  download is offered, and the provisioner's version probe names the
  missing runtime on a clean machine.
- **Real PostgreSQL in CI.** The new `real-postgres` workflow runs
  weekly, on demand and from every release dry run: the EF migrations
  against a real PostgreSQL 17 service container (from empty, the
  repeat no-op, the guarded migrator's pg_dump backup and
  newer-schema refusal, repository round trips), the managed
  provisioner lifecycle against the real binaries (apt 16/17 on
  Linux, the real EDB 17.12 archive downloaded and hash-verified
  against the built catalog on Windows, the same archive under
  Rosetta 2 on the arm64 macOS runner - which also answers the
  Apple-silicon question with CI evidence), and the real 16 -> 17
  upgrade flow. The per-push CI stays fast: the six real-server tests
  report as skipped when the environment names no server.
- **e2e scenario 8 (new, all three OSes): an update that needs a
  newer component downloads it under the standing consent the first
  run recorded.** A 0.3.0 build whose manifest requires >=17.14 <18
  updates the app of scenario 6; the update itself fetches no
  components, and the next launch (`diagnose` walks exactly the
  startup reconciliation, the automatic path) downloads exactly the
  newer stub - visibly, with progress lines - keeping the previous
  version. The stub archives are padded to one fixed byte size so the
  proof cannot depend on compression luck.
- Tests added: 7 major-binding resolver tests, 3 manifest-validation
  tests, the shipped-manifest test (the embedded manifest parses and
  its service range is closed), 11 consent-policy tests, 6 consent
  integration tests (standing consent downloads with progress, no
  consent refuses, larger/other-major/policy-ask/policy-deny), 6
  provisioner guard tests (major mismatch, new-cluster range, probe
  failure, in-range init), 8 upgrade-flow tests (plan validation,
  refusals, backup/swap/keep, failed-verification rollback), 6 VC++
  runtime detection tests, 2 wizard consent-recording tests, and the
  6 real-server tests. All suites green locally (621 tests, 6
  real-server ones skipped without a server) and in CI.

## P3 - the Settings pages

- **Storage**: the table of components this machine provides (id,
  version, origin, path, on-disk size) - managed installs plus the
  discovered external ones - with the actions on each. Verify runs the
  catalog health check; Repair and Re-download remove the managed copy
  and reconcile it back from the catalog, the button being the explicit
  consent; Relocate copies a managed component to a folder the user
  chooses, verifies the copy file-by-file, and only then switches the
  pointer (the user-chosen component path), discarding the copy and
  leaving everything untouched on any failure; relocating into the
  projects workspace is refused, and an external installation is never
  moved or modified - Remove on an external row only drops the pointer.
- **Updates**: the channel, the behaviour (automatic / prompt / manual
  / disabled), when the last check happened, a Check-now button running
  the same update service the banner and the CLI use, and the offered
  release notes.
- **Database**: the mode, the managed cluster's status (its major
  version from PG_VERSION, its data directory), the backup directory
  and an open-backups button. The external connection string still only
  ever goes to the secret store.
- **About**: the version, the source revision of the build, the
  licence, and the compliance documents - the CycloneDX SBOM and
  THIRD-PARTY-NOTICES.txt are now shipped INSIDE every installer (the
  release pipeline writes them into each publish directory and fails
  the pack when they are missing) and open in place from the page.
- **Diagnostics**: open the log folder, copy the redacted diagnostics
  (the same text the failure window shows, secrets and personal paths
  redacted).
- No logic in views: everything above runs through the component
  service, the settings service, the update service and small ports
  (host integration, database status, about facts, diagnostics, file
  operations) implemented by the desktop host. The file I/O the
  Relocate flow performs goes through a port with fakes in tests.
- Tests added: 18 settings-page tests (general load/save, the storage
  table, verify, repair-with-explicit-consent, relocate copy/verify/
  pointer-switch, relocate refusing the workspace, relocate rolling
  back on a failed copy, remove managed and external rows, the update
  check with notes, update persistence, the database snapshot and
  persistence, about facts, diagnostics copy and open). All suites
  green locally (639 tests, 6 real-server ones skipped without a
  server).

## P4 - the release rehearsal and the safety net

- **The owner key ceremony** (`scripts/release/rotate-catalog-key.sh`
  and the `.ps1` twin): the private half of the production signing key
  existed only as the repository secret - no backup anywhere, so one
  lost secret would mean the catalog can never be signed again. The
  ceremony gives the owner the full rotation in one command: a fresh
  Ed25519 pair, a sign-and-verify self test before anything changes,
  the private half written to an owner-only file in a folder of their
  choosing (never printed, never committed), the repository secret
  updated through the authenticated `gh` CLI (or the exact manual
  steps when `gh` is absent), and `ProductInfo.CatalogPublicKey`
  updated in the working tree for the owner to commit through a pull
  request. ADR 0010 is amended with the owner-held-key decision and
  the encrypted-backup instruction; the runbook points at the ceremony
  as the supported path before the first public release.
- **The preflight** (`scripts/release-preflight.sh` / `.ps1`): the
  plain-language PASS/FAIL list a release deserves - the catalog key
  is not the placeholder, the signing secret exists, code signing is
  configured (or it says plainly that Windows will warn about
  unsigned builds), the repository visibility versus the update feed,
  the licence, the CHANGELOG entry and version format, a clean working
  tree, and CI green on the commit about to be tagged.
- **Draft-verify-publish**: a GitHub release is now created as a
  DRAFT first - invisible to every client, feed and catalog URL -
  then verified from its own asset URLs before it is un-drafted:
  every asset re-downloaded and matched against checksums.txt byte
  for byte; the catalog signature verified against the public key
  embedded in the build (CatalogSigner grew a `verify` command with
  `--public-key <hex|keyfile>`, exercised against good keys, wrong
  keys and tampered catalogs); the Velopack feed files parsed and
  every referenced package confirmed to exist among the assets. A
  failure leaves the DRAFT for inspection - users never see it.
- **The dry-run rehearsal** (an ephemeral `v*-dryrun.N` tag, or
  workflow_dispatch): the same draft, the same verification, then the
  draft and the tag are deleted so nothing user-visible ever exists;
  a dry run without the signing secret skips the signature check with
  a notice instead of failing, exactly like the sign step itself.
- **Nightly**: the same draft-verify-undraft flow, and the retention
  step now counts every pre-release tagged `nightly-*` - the legacy
  `nightly-0.1.1-nightly.5` (built before the production signing key
  existed) is deleted once newer nightlies push it out of the newest
  7 instead of surviving forever.
- **The beta rehearsal** (runbook): tag beta.1, install on a clean
  machine, run the first run, switch the channel to Beta, tag beta.2,
  confirm the update keeps the downloaded components, and only then
  tag the stable release.
- Verified locally: the solution builds with zero warnings, all suites
  green (634 tests; the 6 real-server proofs skip without a server),
  `dotnet format --verify-no-changes` clean, and the workflow YAML
  plus every embedded verification script parse. (The three local
  headless-run failures seen first were the wizard's own free-space
  guard refusing a full sandbox disk - the same guard the wizard
  ships - not a regression; they pass with the disk freed.)

## P5 - the small gaps

- **The directory model (ADR 0015)**: the on-disk layout written down
  in one place - the fixed `EnJiinData` anchor with the
  schema-versioned `bootstrap.json` pointer, the three roots (state,
  components, workspace) with their precedence (policy, environment,
  pointer, default), what each root holds, what the installer never
  owns, and the relocation rules the Settings page enforces.
- **Apple Silicon (ADR 0016)**: until now an arm64 Mac resolved no
  PostgreSQL artefact at all (the only published macOS binaries are
  x64), so the managed database could not be provisioned on the most
  common new Mac. The resolver now falls back to an `osx-x64` artefact
  for an `osx-arm64` machine (a native arm64 artefact still wins when
  one appears); the plan text says "an x64 build that runs under
  Rosetta on this Mac"; Rosetta is a wizard prerequisite on arm64
  Macs, detected through the installer's marker file, with Apple's
  one documented command in the message - nothing downloads until it
  passes. Windows and Linux never fall across architectures (ADR 0016
  explains why), and the existing real-PostgreSQL workflow's
  `macos-rosetta` job proves the binaries under Rosetta.
- **The Linux tar.xz question (ADR 0007 amendment)**: settled as
  AppImage-only - the update feed serves one package per channel, so
  a tar.xz install could never self-update and would strand users;
  `--appimage-extract` remains the escape hatch for a plain tree.
- **docs/branding.md**: the name rules in one page - the product name
  casing, the `GameStudio.*` namespaces that never surface to users,
  the executable, channel and artifact names, what carries the
  `ENJIIN_` prefix, and the rule that a new user-visible name updates
  the page in the same commit.
- **The licence inside the installer**: every publish directory now
  ships `LICENSE.txt` next to `THIRD-PARTY-NOTICES.txt` and
  `sbom.json` (the pack verification fails without it), and the About
  page gained "Open the licence".
- **Dependabot PR #2 (the Microsoft.Extensions 11.0.1 group bump)**:
  triaged and closed with the evidence in a comment - the same six
  bumps were applied to this branch and run locally (clean build,
  every suite passes; the 11.x packages still carry net10.0 assets),
  but the product deliberately stays on the .NET 10 LTS line
  (ADR 0008), so major-version waves move with the platform review,
  not ahead of it. `.github/dependabot.yml` now ignores semver-major
  bumps of the Microsoft groups; patch and minor bumps keep flowing.
- Verified locally: build with zero warnings, all suites green (648
  tests; the 6 real-server proofs skip without a server), the format
  gate clean, and every changed YAML parses. The three-OS evidence
  for the branch tip is in the CI status section below.

## CI status (resolved: capacity restored, evidence collected)

The account's GitHub Actions minutes ran out between 2026-12-26
14:11 and 2026-12-27 05:32 UTC: every workflow run in that window -
including a re-run of c0bb8dc, which was green hours earlier - failed
within seconds with no runner ever picking the job up (runner_id 0,
zero steps), on every operating system. The repository is public
now, so the standard runners are free and unlimited, and the branch
has collected its evidence - complete on the final tip aeae3bc, and
on c6bdfff, the tip with the phase's final code changes:

- **CI green on all three OSes + gates** (final tip): run
  [52118418010](https://github.com/hatamihanzamorteza/EnJiin/actions/runs/52118418010);
  the same on the code tip, run
  [52106196574](https://github.com/hatamihanzamorteza/EnJiin/actions/runs/52106196574).
- **Code scanning** (final tip): run
  [52118417954](https://github.com/hatamihanzamorteza/EnJiin/actions/runs/52118417954).
- **The e2e proof, all three OSes** (final tip): run
  [52118410586](https://github.com/hatamihanzamorteza/EnJiin/actions/runs/52118410586);
  the same on the code tip, run
  [52106190241](https://github.com/hatamihanzamorteza/EnJiin/actions/runs/52106190241).
- **The real-server proofs on all three operating systems** (final tip):
  run
  [52118410566](https://github.com/hatamihanzamorteza/EnJiin/actions/runs/52118410566)
  - the EF migrations, the guarded migrator's backup, the repository
  round trips and a real PostgreSQL 17 container on ubuntu; the real
  EDB 17.12 archive on Windows; the same archive under Rosetta 2 on
  the arm64 macOS runner; and the real 16-to-17 upgrade with the
  data intact, on Linux.
- **The release dry run** on the ephemeral tag `v0.2.0-dryrun.4` at
  c6bdfff: run
  [52108113968](https://github.com/hatamihanzamorteza/EnJiin/actions/runs/52108113968)
  - the test gates on all three OSes, every package, the signed
  catalog, the draft release, the byte-for-byte verification from
  the final URLs, the real-postgres proofs on all three OSes, the
  e2e proof on Windows and Linux, and the draft and the ephemeral
  tag deleted at the end, exactly as designed. One leg stayed
  victim to the macOS pool: the dry run's own macOS e2e job never
  got a runner - every attempt was cancelled by the platform's
  fifteen-minute queue rule with zero steps, and once the publish
  job had deleted the ephemeral tag, further retries cannot even
  check the run out (a self-cleaning run cannot be retried past its
  own cleanup; a fresh dry run rehearses it). The identical e2e
  workflow on the identical code is green on macOS in runs
  [52106190241](https://github.com/hatamihanzamorteza/EnJiin/actions/runs/52106190241)
  and
  [52118410586](https://github.com/hatamihanzamorteza/EnJiin/actions/runs/52118410586),
  which is the evidence that counts. (The earlier dry runs -
  `v0.2.0-dryrun.1` through `.3` - are the runs that caught the
  real-postgres workflow's broken pin and then the socket-directory
  story below; their stale tags were removed.)
- **Artifact storage**: the free account's 500 MB quota was full -
  121 stale development artifacts, 3.4 GB at GitHub's 90-day default
  retention. They were deleted (nothing in the repository pointed at
  them), and every artifact upload now states its lifetime: package
  hand-offs expire after three days, test results and coverage after
  seven (60f7738).
- **macOS runners are intermittently unavailable on the standard
  pool** - a documented GitHub capacity issue (jobs queue for
  exactly fifteen minutes and are then cancelled with zero steps;
  see the actions/runner-images reports). The three-OS evidence
  above was collected by retrying cancelled macOS legs when the
  pool recovered; a cancelled macOS leg in any run means "no
  runner", not a code failure - re-run the failed jobs.
- Worth remembering if the repository ever goes private again: the
  e2e proof runs on three operating systems on every push, and macOS
  jobs bill at a 10x multiplier on a private repository - a single
  push burns roughly a full hour of quota.

## Decisions this far (owner can override)

- ADR 0012: `--first-run --accept-defaults` runs the wizard's own view
  models headlessly with the command line as the explicit consent and
  exits (0 set up or already set up, 1 failed); the GUI never silently
  applies defaults. The alternative was a separate provisioner command
  or a stdin prompt protocol.
- ADR 0013: standing consent for component downloads - the wizard
  records (id, major, exact size) per ticked row; automatic downloads
  only same id, same major, no more bytes, always with visible
  progress; anything else reopens the wizard's Components step; policy
  can force allow / ask / deny.
- ADR 0014: PostgreSQL major-version safety - the cluster's PG_VERSION
  pins every resolution; the manifest range is closed (an open-ended
  service range is a build error); the provisioner probes the binaries
  and refuses mismatches; the upgrade to a newer major is an explicit,
  reversible flow; the Windows VC++ redistributable is an installer
  prerequisite, detected in the wizard and named by the provisioner.
- ADR 0015: the on-disk directory model - one fixed anchor holding
  the schema-versioned pointer file, three relocatable roots with
  policy > environment > pointer > default precedence, and the rules
  (the installer owns only its own folder; relocations copy, verify
  and roll back; the workspace is never relocated into).
- ADR 0016: Apple Silicon runs the managed service component under
  Rosetta 2 - an osx-x64 artefact serves an osx-arm64 machine (a
  native one wins when it exists), Rosetta is a wizard prerequisite
  with Apple's one documented command, and Windows and Linux never
  fall across architectures.
- ADR 0007 amendment: Linux ships the AppImage only - no tar.xz
  beside it, because the update feed serves one package per channel
  and a tar.xz could never self-update.

## P6 - the quality audit and hardening pass

- **The audit** (`docs/qa/phase3-code-audit.md`): automated sweeps
  (no leftover markers, no empty catches, no sleeps, no stray
  `async void`) plus a manual read of every finding, each fixed or
  accepted with its reason.
- **Two HIGH findings, both fixed with tests**: a catalog URL
  configured through the policy or the environment now must be HTTPS
  (loopback HTTP serves the local test feed; everything else is "no
  feed", never silently the default), and **component anti-rollback**
  - a machine never installs a component version older than the
  newest one it already holds, even from a correctly signed catalog;
  a real downgrade goes through removing the newer install first, in
  Settings.
- **The coverage ratchet**: `scripts/coverage-ratchet.sh` records
  line-coverage floors per assembly in `scripts/coverage-floors.json`
  and fails below them; the floors start at today's measured numbers
  (Domain 99.8%, Application 82.5%, Infrastructure 75.4%, Components
  59.1%, Persistence 48.2%, SharedKernel 93.3%) and only move up.
  Stryker.NET mutation testing stays a follow-up: it needs its own
  run window and a decision about which assemblies earn it.
- **The headless view harness was attempted and not shipped** (the
  full story is in the audit and ADR 0017): Avalonia 12's headless
  xunit integration forces a second unit-test framework version into
  the solution and its build did not complete in the development
  environment; the views keep their build-time compiled bindings,
  view-model tests and e2e proof coverage.
- **Localization decided (ADR 0017)**: English only, with the rules
  that keep a future localization a string-extraction pass and the
  CLI and logs permanently in English.
- **Workflow hardening**: every job in every workflow now carries an
  explicit `timeout-minutes` (a hung job burns at most its ceiling,
  not six hours of quota).
- **Performance budgets** (`docs/performance-budgets.md`): first run,
  updates, startup, build and release - each with the number, and
  where the number is measured.
- Verified locally: build with zero warnings, all suites green (654
  tests; the 6 real-server proofs skip without a server), the format
  gate clean, the coverage ratchet green, every changed YAML parses.

## P7 - the rehearsal caught what no fake ever could

Actions capacity returned with the repository public, and the first
full rehearsal immediately earned its keep:

- **The real-postgres workflow had never run once** (the first dry
  run, `v0.2.0-dryrun.1`, caught it): it was born with a
  one-character typo in its actions/setup-dotnet pin - a 41-character
  string that is no commit at all - so every attempt to call it died
  with 'Unable to resolve action' before a single step ran. Every
  sentence that said the real-server proofs "run" in it was a
  description of intent, not evidence. The pin is now the real v6.1.0
  commit (ef4d8cc), and every other action pin in every workflow was
  re-verified against its tag (one batch check had flagged codeql -
  a false alarm, re-checked individually).
- **The managed database could never have provisioned against real
  binaries** (187b218, found by running the six real-server proofs
  for the first time, against real PostgreSQL 16.14 and 17.12
  binaries):
  1. initdb has no `--pw-file` option; it is `--pwfile`. Every
     managed provisioning since the provisioner was written would
     have been rejected by the real initdb - the stub and the fake
     process runners accepted anything.
  2. postgres rejects a bare `listen_addresses=...` on its command
     line; through pg_ctl's `-o` a setting must be `-c name=value`.
     The real server answered 'invalid argument' and never started.
  3. The pre-migration backup handed pg_dump the semicolon-separated
     ADO connection string; libpq answers 'invalid connection
     option' - so the backup never existed. The connection is now
     translated to libpq's quoted keyword=value form, with escaping
     for passwords carrying quotes and backslashes (unit-tested with
     a hostile password).
  4. The upgrade flow read the old cluster with a freshly generated
     password instead of the one the provisioner stored, and the dump
     script restores the roles' password verifiers before its
     `\connect` lines re-authenticate: the new cluster now starts
     with the old password so the script stays consistent, and the
     fresh password is set and stored after the restore is verified.
     A missing stored password refuses the upgrade before anything
     changes.
  5. An up-to-date migration reported the whole history as 'applied'
     instead of nothing.
  All six proofs now pass against the real binaries: migrations from
  empty and as a repeat, the newer-schema refusal, the pg_dump
  backup, the repository round trip, the full managed lifecycle, and
  the real 16-to-17 upgrade with the data intact.
- **The Unix socket took three rounds to place** (9dfc49e, bec1d2a,
  af741ea, c6bdfff - the real-postgres proofs run on every push to
  this branch now, a0d9b47, exactly so a finding costs ten minutes
  and not a full dry run). The Debian-family PostgreSQL the ubuntu
  runner installs compiles its default socket directory as
  /var/run/postgresql - root-only, so the server never starts. The
  first fix pinned the socket into the cluster's own data directory;
  it failed twice more before being right: initdb's fresh
  configuration carries the setting as a commented sample line, so
  the pin's idempotency guard - a plain text search - always found
  the comment and never wrote anything (the earlier "green" macOS
  runs were this accident: unwritten pin, and the EDB build's own
  default did the job); and the upgrade's directory swap left a pin
  pointing at the renamed directory, which is as fatal as no pin.
  The macOS runner then supplied the last fact: it caps a socket
  path at 103 bytes, which a deep data directory overshoots. The
  pin now names /tmp - upstream's own default, writable on every
  Unix, short, and independent of any directory rename - and any
  other active line is re-written on the next start.
- **The Windows runner caught a local blind spot**: the About page's
  opened-folder assertion assumed POSIX path separators and had
  passed on the Linux development machine every time (7ff5b6e).
- **The free account's artifact storage was full** - 121 stale
  artifacts, 3.4 GB at the 90-day default retention - now purged,
  with every upload stating its lifetime (60f7738).
- **macOS runner capacity is flaky** on the standard pool (jobs
  queue for exactly fifteen minutes and are then cancelled with zero
  steps; a documented GitHub platform issue). Cancelled macOS legs
  mean "no runner", and the evidence was collected by re-running
  them when the pool recovered.

The lesson the phase brief already knew: a workflow that has never
run is unverified, and a fake proves nothing about the real world.
Both held within one morning.

## The acceptance tests

The phase brief's acceptance list, checked against reality:

1. Install on a clean machine, first run, wizard provisions and the
   database starts - **proven** by the e2e "first run" scenario on
   all three OSes, green on the branch tip (run 52118410586; the run
   URLs are in the CI status section).
2. Update to a newer build, components kept - **proven** by the
   "keep-components" and "newer-component" e2e scenarios (scenario 8
   covers the standing-consent re-download).
3. Headless `--first-run --accept-defaults` - **proven** by the e2e
   scripts and the headless first-run tests; exit codes 0/1 and the
   one-line-per-outcome output contract.
4. Data safety: no silent major switch, no delete-and-reinit, the
   reversible upgrade flow - **proven by the provisioner guard
   tests, the upgrade-flow tests, and the real 16-to-17 upgrade**:
   real PostgreSQL 16 and 17 binaries, a real cluster with real
   data, a real dump and restore, the row intact afterwards - first
   against the real binaries on the development machine, then in CI
   through the real-postgres workflow on all three operating
   systems (run 52106190258; the Linux leg runs the upgrade itself,
   the Rosetta leg the same EDB archive an arm64 Mac would install).
5. Consent: nothing downloads without the ticked box or standing
   consent - **proven** by the consent-policy and integration tests
   and the wizard tests.
6. The release rehearsal: draft, verify, un-draft; the dry run walks
   the same path and deletes itself; the beta rehearsal is written in
   the runbook - **proven end to end by the dry run on the ephemeral
   tag `v0.2.0-dryrun.4`** (run 52108113968: the test gates, every
   package, the signed catalog, the draft release, the byte-for-byte
   verification from the final URLs, the real-postgres proofs and
   the Windows and Linux e2e proofs, ending with the draft and the
   tag deleted; the dry run's macOS e2e job never got a runner, and
   the identical workflow on the identical commit is green on macOS
   in run 52106190241).

## The final report (section 5, plain words)

Phase 3 set out to make a commercial desktop product out of a
buildable app: the first run had to work on a clean machine without
guesswork, updates had to be provable, data had to be safe, and the
release path had to rehearse itself before users see anything. That
is where the branch stands:

- **The first run** is a consent-driven wizard - storage locations
  validated against the real disk, one row per component with the
  exact download size and a ticked consent box, an external database
  mode whose connection string lives only in the OS credential store,
  provisioning with progress, cancel and retry - and the same wizard
  runs unattended through `--first-run --accept-defaults`. A failing
  first run no longer shows a dead end: the recovery flow reopens
  the wizard at the step that failed.
- **Data safety**: the managed PostgreSQL cluster's version pins
  every later decision; nothing re-initializes or deletes a data
  directory, ever; a major upgrade is an explicit, reversible flow
  with a backup and a verified swap. The stateful component never
  rolls back and never changes major silently.
- **Updates** are proven, not promised: real packages installed and
  updated on real runners on three operating systems, seven scenarios
  plus the newer-component one, exit codes a script can rely on. The
  release pipeline publishes drafts, verifies every asset byte for
  byte from its final URLs - checksums, the catalog signature, the
  update feeds - and only then lets a client see anything; the dry
  run rehearses the whole path and deletes itself.
- **The Settings pages** complete the loop: the storage table with
  verify, repair, relocate-with-rollback and remove; updates; the
  database status; about with the SBOM, the notices and now the
  licence shipped inside every installer; diagnostics with redacted
  output.
- **The owner's homework**, in one place (the runbook): run the key
  ceremony and store the encrypted backup, decide on code signing,
  run the preflight, rehearse on the beta channel, then tag the
  stable release. The Actions capacity problem is behind us - the
  repository is public, the standard runners are free, the branch's
  three-OS CI, e2e and dry-run evidence is collected in the CI status
  section, and the artifact storage that had quietly filled the
  free account's quota is purged and now expires on a schedule.

## A worked example: an update on disk (0.1.0 -> 0.1.1 -> 0.2.0)

Every line below is the real output of the e2e proof's Windows run
(52098101254, the `update proof (windows-latest)` job), with the
work directory `D:\a\_temp\enjiin-e2e`. The feed is FakeFeed on the
loopback, serving a catalog signed with a throwaway key; the
PostgreSQL behind it is the stub archive (458,752 bytes, padded so
sizes never depend on compression luck).

**Install 0.1.0 and provision (scenario 1).** `Setup.exe --silent`
installs per-user into the Velopack root; the first run provisions
headlessly:

```
Reconciling components for the managed database mode...
postgresql   17.12.0 via Managed - Installed from the catalog to
    D:\a\_temp\enjiin-e2e\components-a\postgresql\17.12.0.
postgresql 17.12.0: healthy
```

Exactly one archive download hit the feed (the request log is part
of the assertion); every component file's hash and timestamp is
recorded as the baseline.

**Update to 0.1.1 (scenario 2).** `EnJiin update check` exits 3 and
prints `Update available: 0.1.0 -> 0.1.1.  End-to-end test build
0.1.1.`; `update download` shows `Downloading 0.1.1: 4% 70% 100%`,
then `Downloaded EnJiin 0.1.1. Run 'EnJiin update apply' to install
it.`; `update apply --no-restart` exits 0 with `EnJiin 0.1.1 will be
applied when this EnJiin process exits.`, and after the update the
installed version reads `the installed version is now 0.1.1` (the
delta itself: `Delta processed 0127 files. 0014 patched, 0113
unchanged`). The assertions behind the pass line: every component
file under `components-a\postgresql\17.12.0` is byte-identical with
its baseline timestamp, the workspace marker and the settings file
are unchanged, and FakeFeed's log shows zero component downloads -
the app update cost the app only.

**Update to 0.2.0, which needs a newer component (scenario 3).**
0.2.0's manifest requires >=17.13; the catalog now lists both. The
app update runs exactly as before (`Downloading 0.2.0: ... 100%`,
`the installed version is now 0.2.0`) and fetches no component. On
the next launch the reconciliation sees the gap and downloads only
the newer one, side by side with the old:

```
Reconciling components for the managed database mode...
postgresql   17.13.0 via Managed - Installed from the catalog to
    D:\a\_temp\enjiin-e2e\components-a\postgresql\17.13.0.
```

`components-a\postgresql\17.12.0` is untouched (the gc keeps the
newest two unreferenced versions; two imported older stubs, 17.11.0
and 17.10.0, prove the collector: `Removed 1 old version(s).`).

## Next in this branch

Nothing. Phase 3's work is complete on this branch, and the evidence
is collected: the three-OS CI and e2e runs and the release dry run
are recorded in the CI status section. What remains is the owner's:
run the preflight, rehearse on the beta channel, tag the stable
release, then merge.

