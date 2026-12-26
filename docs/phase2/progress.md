# Phase 2 Progress Log

Branch `phase2/installable-app`. Each entry records what is actually
done and what evidence exists. "Verified" means GitHub Actions green on
windows-latest, ubuntu-latest AND macos-latest for the named commit;
anything less is stated plainly. The plan and acceptance criteria live
in the phase-two brief.

## Phase A - baseline, versioning, architecture tests, CI

Commits `15d6b21`, `baad495`, tag `v0.1.0` on the Phase 1 baseline.

- Fresh-clone build and test verified before any change: 252/252 green,
  0 warnings (docs/phase2/baseline.md).
- MinVer versioning from git tags; `v0.1.0` tags the baseline.
- Architecture tests: NetArchTest layer rules plus reflection rules
  (inner-ring framework bans, Platform and Components BCL-only,
  every shipped assembly anchored).
- `.github/workflows/ci.yml`: 3-OS build + test + coverage, format
  gate, vulnerable-package gate (with explicit output parsing because
  `dotnet list package --vulnerable` exits 0 on findings); actions
  pinned to commit SHAs. `codeql.yml` and `dependabot.yml` included.
- ADRs 0001 (versioning) and 0002 (architecture tests).

## Phase B - platform, startup pipeline, guarded migrations

Commit `8548dfc` (verified on the branch tip: builds clean, tests
green).

- `GameStudio.Platform`: storage root resolution (policy > env >
  bootstrap.json > defaults), machine policy, cross-process locks,
  single-instance guard, file credential store, rolling file log,
  process runner, secret redaction. BCL-only.
- Ordered startup pipeline behind a splash window with an actionable
  failure dialog (open logs, copy redacted diagnostics).
- Templates found via the app base directory; workspace root absolute
  and user-chosen; user templates survive updates.
- `SafeDatabaseMigrator`: awaited, cross-process migration lock,
  pre-migration pg_dump backup, refuses newer-than-app schema, never
  downgrades; no user toggle.
- Default credentials removed from shipped config (dev values in
  appsettings.Development.json only); external connection string in
  the OS secret store.

## Phase C - component subsystem and managed database

Commits `1afe799`, `c499381`, `675bd1b`. **Not verified on CI: the tip
`f3c9c5c` was red on windows-latest and macos-latest** (Test step: 8
Windows failures, 5 macOS failures; ubuntu passed; build, format and
vulnerable-package gates passed), and the CodeQL workflow failed on
every completed run ("Resource not accessible by integration" at the
analyze step: code scanning is unavailable for a private repository
without GitHub Advanced Security). Local results (424/424 on Linux)
never counted as verification. Correction of an earlier claim in this
file: **system discovery did not work without a catalog** - the detect
rules lived only inside the downloaded catalog, `GetDetectRule`
returned null without one, and there was no catalog to download.

What Phase C actually built (unit-tested on Linux, cross-OS behaviour
fixed in C-fix):

- `GameStudio.Components` (Platform + BCL only): semver model with
  ranges, requirements manifest, published catalog with schema
  validation, managed store (`<id>/<version>` layout, atomic index,
  GC keeping referenced + newest two), acquirer (resumable range
  downloads, retry with backoff and jitter, mirror failover, stall
  watchdog, SHA-256 hard-fail, traversal-safe zip/tar.gz, staging plus
  atomic rename behind a cross-process lock, offline import), resolver
  with fixed precedence and per-platform artefact selection.
- Tests including downloads against a real local HTTP server (resume,
  hash mismatch, mirror failover, retry, lock contention, crash
  residue, traversal).
- Application ports `IComponentService`, `IAppEnvironment`,
  `IDatabaseProvisioner`; Ed25519 catalog verification via
  BouncyCastle adapter (ADR 0003) with round-trip tests; offline
  signer tool `tools/GameStudio.CatalogSigner`.
- `ManagedPostgresProvisioner` (ADR 0004): private cluster, loopback,
  random port, SCRAM, passwords via secret store.

Also corrected from the earlier entry: the "actionable failure dialog"
of Phase B was a dead end - it told users to open a Settings window
that no longer existed once the process exited.

## Phase C-fix - review findings on tip f3c9c5c

Commit (this one). Closes the review findings of section 1 of the
brief. Local evidence: 446/446 green on Linux, 0 errors, format clean.
**Verified: CI green on windows-latest, ubuntu-latest and macos-latest
for commit `df0b4ca` - 446/446 tests on every OS, 0 failures, format
and vulnerable-package gates green, CodeQL skipped as designed for a
private repository.**
Run: https://github.com/hatamihanzamorteza/EnJiin/actions/runs/50986242231
(jobs: build-test windows 157405793512, ubuntu 157405793537, macos
157405793631, gates 157405792896; per-job logs confirm the totals).

1. **Cross-OS test failures fixed at the root, not skipped:**
   - Resolver tests built catalogs with a `linux`-only detect rule key
     and a `linux-x64`-only artefact; the product looks up the
     current OS key and runtime identifier, so Windows and macOS
     never matched. Test data now covers all OSes and the running
     platform.
   - `ManagedPostgresProvisionerTests` registered process handlers
     for `initdb`/`pg_ctl`/`psql` without the Windows `.exe`
     extension the provisioner appends; handlers now use the
     OS-appropriate name.
   - `SafeDatabaseMigratorTests` leaked open SQLite connections and
     left pooled handles holding the database file, which Windows
     locks; the fixture now disables pooling for these guard tests
     and closes every connection before cleanup.
   - The single-instance wake-up file was a no-op on Windows (the
     signal method returned early), so its test failed; the signal is
     now cross-platform (the mutex still decides ownership on
     Windows).
   - CI now prints failing test names (console logger) and uploads
     TRX files on failure.
2. **CodeQL:** the workflow runs only when the repository is public
   (code scanning needs Advanced Security on a private repo; the
   failure was "Resource not accessible by integration" at upload).
   The action is pinned to the current normal release (v4.39.7,
   commit `536ab0cf...`), not a bundle tag. While the repo is private
   the job reports skipped, never red.
3. **The app can now start in every mode** (ADR 0005):
   - PostgreSQL is required only in managed database mode, expressed
     declaratively as a condition on the manifest requirement;
     external mode reconciles zero components and never even loads
     the catalog.
   - Detect rules, probe arguments and health checks moved into the
     embedded manifest (schema 2), so discovery and reuse work
     offline and before any catalog exists. The catalog only adds
     artefacts (URLs, mirrors, SHA-256, size).
   - User-chosen component paths persist in the settings file, and
     machine policy can force its own; both flow into
     `ComponentService` (policy wins).
   - New tests: fake PostgreSQL on the PATH is discovered and used
     with no catalog; external mode starts with zero components;
     managed mode with nothing found and no catalog produces a
     recoverable state, not a crash.
4. **No more dead end:** the startup failure window has a recovery
   panel - switch the database mode, enter an external connection
   string (saved to the secret store, never the settings file) or
   point at an existing PostgreSQL directory - and rerun the
   pipeline without re-acquiring the single-instance slot, storage
   roots or file log. All step messages now name these options
   instead of "Open Settings".
5. Also fixed: `SelectArtefact`'s same-OS fallback could never match
   (it compared the wrong segments); it now compares OS and
   architecture, so a `linux-x64` artefact also serves a
   `linux-musl-x64` machine. Health checks resolve the Windows
   `.exe` extension for component-relative paths.

## Phase F - review findings on tip 70a71fb

Commit `298acff`. **Verified: CI green on windows-latest, ubuntu-latest
and macos-latest for commit `298acff` - 476/476 tests on every OS, 0
failures, format and vulnerable-package gates green, CodeQL skipped as
designed for a private repository.**
Run: https://github.com/hatamihanzamorteza/EnJiin/actions/runs/50994249148
Local evidence before pushing: 476/476 green on Linux, 0 warnings,
format gate clean (446 before, +30 new). F1-F4 below; the location
contract is ADR 0006.

1. **F1, the double-bin bug and one location contract.** A resolved
   component now carries an explicit `Root` (install root) and
   `BinDirectory` (the directory containing the executables); the entry
   point is a file name inside the bin directory. The provisioner, the
   health checks and the application port
   (`ComponentLocation(Root, BinDirectory)`) never append `bin` again.
   `StartDatabaseStep` no longer reconstructs the component from a
   status with a hard-coded `bin/postgres` entry point. Reconciliation
   now also health-checks resolved external components (a version probe
   of `postgres` alone is not proof `initdb`/`pg_ctl` exist), so the
   failure surfaces at reconciliation, in the recovery window, not one
   step later. Integration matrix with a scripted process runner
   (`ProvisionerLocationContractTests`): discovered on PATH, discovered
   in a candidate directory, user-chosen install root, user-chosen bin
   directory, managed-store install - every one reaches a working
   provisioner.
2. **F2, the user-chosen directory contract.** The detector probes both
   `<dir>/<exe>` and `<dir>/bin/<exe>`, so the recovery window's
   install-root example works. A user-chosen directory is an explicit
   instruction: the first in-range hit there wins even when a newer
   system installation exists. When nothing is found, the message lists
   exactly which paths were probed.
3. **F3, discovery is no longer blind.** Detect-rule path candidates
   expand through `IPathCandidateExpander`: environment variables
   (`%VAR%`, `${VAR}`, `$VAR`), version-folder wildcards, and
   `registry:` candidates through `IRegistryLookup`. The Windows
   adapter reads the EDB installer's records
   (`HKLM\SOFTWARE\PostgreSQL\Installations\*` / `Base Directory`, key
   names verified against installer error reports), lives in
   Infrastructure, and Components/Platform stay BCL-only. Manifest
   candidates now cover: Windows registry + `%ProgramFiles%\PostgreSQL\*\bin`
   (both bitness), Linux `/usr/lib/postgresql/*/bin` + `/usr/pgsql-*/bin`,
   macOS Postgres.app + Homebrew arm/Intel layouts. All system
   candidates are probed and the highest in-range version wins, with
   the note recording the choice; only binaries are reused (the private
   cluster never touches an installed service).
4. **F4, the wake-up signal is consumed.** The primary instance polls
   the wake-up file (`ActivationSignalPoller`, 750 ms, deliberate -
   watchers have edge cases) and posts to the Avalonia dispatcher: a
   second launch restores a minimised window and brings it to the
   front. Signalling covered by `ActivationSignalPollerTests` with the
   real guard; the final window hop is manual check M1 in
   docs/qa/phase2-e2e.md.
5. The manifest stays at schema 2: the candidate expansion is additive
   and plain paths still expand to themselves.

## Phase D - installer, updater, release pipelines

### D1 + D2 - Velopack integration and the update service

Commit `c71aac0`. **Verified: CI green on all three OSes** -
https://github.com/hatamihanzamorteza/EnJiin/actions/runs/50998192374
ADRs 0007 (Velopack), 0008 (runtime strategy), 0009 (feed and
channels). Local evidence before pushing: 503/503 green on Linux,
format gate clean.

- `VelopackApp.Build().SetArgs(args).Run()` is the first statement of
  `Program.Main`; vpk and the Velopack package are pinned to the same
  version, 1.2.161. Every vpk flag and API used was verified against
  the pinned version (vpk `--help` on Linux, reflection over the
  Velopack assembly, and the Velopack source tree): `--framework`
  takes `net{major.minor}-{arch}-{runtime|desktop|...}` - EnJiin uses
  `net10.0-x64-runtime` because Avalonia needs the plain runtime.
- The Application layer gained the `IUpdateService` port,
  `UpdateAvailability`, `UpdateMode` and the `UpdateCoordinator`
  (policy precedence, 4-hour interval, quiet backoff doubling to 24h,
  minimum-supported-version floor, per-mode actions). All tested with
  fakes (27 new tests); no Velopack types anywhere above
  Infrastructure, enforced by a new architecture test.
- The Infrastructure adapter `VelopackUpdateService` selects the feed:
  the machine policy override (URL or local directory) or GitHub
  Releases of this repository, unauthenticated, channels
  `{os}`/`{os}-beta`/`{os}-nightly` (ADR 0009). A 404/403 while the
  repository is private is a quiet failure with no credential prompt.
- `UpdateStateStore` persists last-check and launch health atomically;
  `UpdateHealthTracker` detects a version that exited before becoming
  healthy (ADR 0008/0009: detected and logged, not auto-rolled-back -
  previous installers stay downloadable).
- The shell shows a "Restart to update" banner (version, notes,
  download progress, Later) driven by `UpdateBannerViewModel`; the
  Desktop `UpdateWatcher` starts checks 20 seconds after the UI is
  visible and every 15 minutes after, marshalling to the UI thread.
  AppSettings gained `UpdateMode` (machine policy still outranks it).
- Placeholder icon set (png/ico/icns, clearly flagged; regenerate with
  `scripts/make_icons.py`) ships in the publish output and is passed
  to vpk; the window loads it when present.

Outstanding (D5): FakeFeed and the end-to-end scenarios.

### D3 + D4 - catalog pipeline and release workflows

Commit `760e9c6`, plus trigger fixes on `211cdec` and `e09ff75`.
**Verified: CI green on all three OSes for `e09ff75`** -
https://github.com/hatamihanzamorteza/EnJiin/actions/runs/51003819837
(760e9c6: 51002292518; 211cdec: 51002463114; both green). Local
evidence before pushing: 503/503 green, format gate clean, and the
whole Linux path executed locally end to end (see below).

- `tools/GameStudio.CatalogBuilder`: reads the checked-in
  `catalog-sources.json`, downloads every artefact (cacheable), computes
  SHA-256 and size, verifies the declared entry point exists inside the
  archive (a layout change upstream fails the build), merges the detect
  rules and health check verbatim from the shipped manifest, and writes
  `component-catalog.json`, which is then validated with the
  application's own parser. Fail-closed: an artefact without a URL or
  entry point fails the build. **Executed locally with the real
  downloads**: EDB PostgreSQL 17.12 plain archives (386,263,884 bytes
  win-x64 / 449,231,368 bytes osx-x64, entry points
  `pgsql/bin/postgres.exe` / `pgsql/bin/postgres`, PostgreSQL Licence -
  all verified against the publisher by ranged requests and by parsing
  the zips' central directories). No legitimate plain-archive Linux
  PostgreSQL distribution exists today (EDB discontinued
  linux-x64-binaries; alternatives are nested .tar.xz packages the
  extractor does not support), so Linux relies on discovery and offline
  import - stated plainly, not papered over.
- The catalog source has a default URL now:
  `https://github.com/hatamihanzamorteza/EnJiin/releases/latest/download/component-catalog.json`
  (policy and `ENJIIN_COMPONENT_CATALOG_URL` still outrank it). While
  the repository is private that URL 404s, which is the documented
  "feed unavailable" state.
- The catalog trust key can be pinned by machine policy
  (`CatalogPublicKey` in policy.json - the e2e test seam) or, in Debug
  builds only, by `ENJIIN_CATALOG_PUBLIC_KEY`. Release builds accept
  only the embedded key or the policy's - never a user-level
  environment variable.
- `release.yml`: tag-triggered plus a workflow_dispatch dry run
  (builds, packs, signs-if-possible, publishes nothing). Test gate on
  all three OSes, per-RID publish on matching runners, vpk pack via the
  same scripts a maintainer runs locally
  (`scripts/release/pack-*.ps1/sh`), delta seeding from the previous
  release, checksums.txt, CycloneDX SBOM (cyclonedx 6.3.2),
  THIRD-PARTY-NOTICES, build-provenance attestation (public
  repositories only; private skips with a log line, never fails), and
  the GitHub release with every asset. Fail-closed gates on a real
  release: the all-zero placeholder catalog public key and a missing
  CATALOG_SIGNING_KEY secret (dry runs log notices instead).
  `nightly.yml`: X.Y.Z-nightly.N on push to main, pre-releases on the
  `{os}-nightly` channels, keeps the newest 7.
- Empirical vpk facts discovered while running it locally (recorded so
  nobody re-derives them): versions must be >= 0.0.1 (dry runs use
  0.0.1-dryrun.N); the Linux pack needs squashfs-tools installed; icon
  paths resolve from the repo root; the release index a feed source
  looks for is `releases.{channel}.json` (not assets.xml - ADR 0009
  corrected); the local tool manifest (`.config/dotnet-tools.json`, vpk
  1.2.161 + CycloneDX 6.3.2) is invoked as `dotnet vpk` /
  `dotnet dotnet-CycloneDX`.
- **The full Linux package pipeline ran in this sandbox**:
  `dotnet publish -r linux-x64 --self-contained` with
  MinVerVersionOverride, then `vpk pack` produced `EnJiin.AppImage`
  (55.8 MB), the full nupkg and the `releases.linux.json` feed. The
  Windows/macOS pack jobs run the identical scripts on their runners in
  the dry run.

### Dry runs executed (the workflows have actually run - see the URLs)

- **Release dry run, fully green on the final tip `4f5da4d`** (test
  gate on all three OSes, all five pack jobs - Windows FDD+MSI, Windows
  SC, Windows arm64, Linux, macOS arm64 and macOS x64 - the catalog
  build with the real 800 MB downloads, checksums/SBOM/notices, dry-run
  publish): https://github.com/hatamihanzamorteza/EnJiin/actions/runs/51008563739
  (an earlier fully-green run: 51005597414).
- **Nightly dry run, fully green on the final tip `4f5da4d`** (all
  three pack jobs plus the dry-run publish job):
  https://github.com/hatamihanzamorteza/EnJiin/actions/runs/51008567796
  (an earlier fully-green run: 51005601372).
- **CI green on the final tip `4f5da4d`**, including the checksummed
  gitleaks scan:
  https://github.com/hatamihanzamorteza/EnJiin/actions/runs/51008545290
- The ephemeral dry-run tags (`v0.1.0-dryrun.4`, `dryrun-nightly`) were
  deleted after the runs completed; they mark no released version.
- Two earlier dry runs failed and were fixed - the failures and fixes
  are recorded above and in the commits (`211cdec`, `e09ff75`):
  bash 3.2 empty-array handling on macOS, the catalog output directory,
  the icon path, the pwsh exit-code propagation, the macOS runner
  labels (verified `macos-latest` arm64 and `macos-26-intel` x64).

## Phase E - CLI, documentation, go-public readiness

### E3 + E5 + E4 - CLI, secret scanning, documentation

Commits `f70b9a5` (CLI + verifier), `251492b` (documentation),
`4f5da4d` (gitleaks pinned as a checksum-verified binary and the
PATH-mutating tests serialized after a macOS race). **Verified: CI
green on all three OSes for `f70b9a5`** -
https://github.com/hatamihanzamorteza/EnJiin/actions/runs/51004728638
(`251492b` and `e9d71cc` failed CI for the reasons fixed in
`4f5da4d`: the gitleaks pin first came from the wrong repository, then
the action needed API rights the least-privilege workflow should not
grant - the workflow now downloads the gitleaks binary with a
verified SHA-256 instead). Local evidence before pushing: 513/513
green (503 + 10 new tests), format gate clean.

- **E3 CLI**: the same executable answers `components
  list|verify|install|import|gc` and `diagnose` headlessly, built on
  the production services (embedded manifest, machine policy,
  registry-aware discovery, signed catalog). Run modifiers:
  `--first-run --accept-defaults` writes first-run defaults without
  interaction; `--offline` forces the session offline. A separate fix:
  the Ed25519 verifier now treats an unparseable key (the all-zero
  placeholder) as fail-closed "no catalog" instead of throwing at
  construction - the documented quiet state, not a startup crash.
- **E5 go-public**: gitleaks added to the CI gates (pinned
  gitleaks-action v8.30.1); `docs/go-public-checklist.md` records the
  LICENCE decision (public source is not open source; options laid
  out for the owner), the branch-protection recommendations, and the
  one-time owner setup. SECURITY.md (private reporting) existed.
  A pattern scan of all history found no tokens or private keys;
  commit emails remain GitHub noreply addresses.
- **E4 documentation**: README split into Install/Develop sections;
  `docs/deployment.md` (where data lives, first run, CLI, restricted
  networks); `docs/release-runbook.md` (assets, channels, the
  one-time owner setup, local packing); `docs/it-admin-guide.md`
  (policy file with a worked locked-down example); 
  `docs/security/supply-chain.md` (the three trust chains, build
  integrity, stated limitations); `docs/go-public-checklist.md`;
  `CHANGELOG.md`; `docs/qa/phase2-e2e.md` extended with the FakeFeed
  scripted scenarios and their automated counterparts;
  `docs/architecture.md` (installation/updates/components section),
  `docs/getting-started.md` (developer view; docker compose path
  unchanged), `docs/future_ai_architecture.md` (component kinds
  runtime|service|tool|model|data). ADRs 0001-0009 now cover
  versioning, architecture tests, catalog signatures, PostgreSQL
  modes, conditional requirements, the location contract, Velopack,
  the runtime strategy, and the update feed/channels.
- **E1/E2, stated plainly**: the interactive first-run wizard
  (Welcome -> Storage -> Components -> Database -> Provisioning) and
  the full Settings pages (Storage table, Updates, Database, About,
  Diagnostics) are **not built**. What exists and is tested: the
  first-run default path (`--first-run --accept-defaults`, defaults
  recorded headlessly), the startup recovery window (switch database
  mode, external connection string, existing PostgreSQL directory -
  the no-dead-end flow), the update banner, and settings persistence
  with mode/channel/theme. The wizard and settings pages remain the
  largest outstanding UI work; the ADRs and ports they need are in
  place.

## Known placeholders (fail-closed, by design)

- `ProductInfo.CatalogPublicKey` is an all-zero placeholder: catalog
  downloads are rejected until the owner generates a key pair with
  `tools/GameStudio.CatalogSigner` and embeds the real public key.
- The component catalog source (`ENJIIN_COMPONENT_CATALOG_URL` or the
  machine policy) has no default URL; machines without it resolve
  components from the store, user paths and system discovery only.
  The release runbook must define the real feed before any release.
- No release artifacts exist yet (Phase D); `v0.1.0` is a source tag,
  not a downloadable build.
