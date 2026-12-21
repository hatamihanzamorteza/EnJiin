# Phase 2 Progress Log

Branch `phase2/installable-app`. Each entry is a pushed commit with its
build and test evidence. The plan and acceptance criteria live in the
phase-two brief; this file records what is actually done, so the next
session can resume without archaeology.

## Phase A - baseline, versioning, architecture tests, CI - DONE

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

## Phase B - platform, startup pipeline, guarded migrations - DONE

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

## Phase C - component subsystem and managed database - DONE

Commits `1afe799`, `c499381`, `675bd1b`.

- `GameStudio.Components` (Platform + BCL only): semver model with
  ranges (zero-padded bounds, upper bounds exclude the bound's own
  pre-releases), requirements manifest, published catalog with schema
  validation, managed store (`<id>/<version>` layout, atomic index,
  GC keeping referenced + newest two), acquirer (resumable range
  downloads, retry with backoff and jitter, mirror failover, stall
  watchdog, SHA-256 hard-fail, traversal-safe zip/tar.gz, staging plus
  atomic rename behind a cross-process lock, offline import; failed
  installs keep the partial download so restarts resume), resolver
  with fixed precedence (policy pin > user path > managed store >
  system discovery; probe execution doubles as the architecture
  check), per-platform artefact selection by RID.
- Tests: 93 component tests including downloads against a real local
  HTTP server (resume, hash mismatch, mirror failover, retry, lock
  contention, crash residue, traversal).
- Application ports `IComponentService`, `IAppEnvironment`,
  `IDatabaseProvisioner`; `ComponentService` adapter reconciling with
  health checks and GC; Ed25519 catalog verification via BouncyCastle
  adapter (ADR 0003) with round-trip tests; offline signer tool
  `tools/GameStudio.CatalogSigner` (keygen, sign with fail-closed
  self-verification).
- `ManagedPostgresProvisioner` (ADR 0004): private cluster, loopback,
  random port, SCRAM, passwords via secret store and child
  environment. Desktop startup runs real reconciliation from the
  embedded manifest; managed mode provisions, validates and stops the
  cluster on exit.

Branch tip: **424/424 tests green, 0 warnings, format clean.**

## Phase D - installer, updater, release pipelines - NOT STARTED

Outstanding work, in order:

1. Velopack integration: `VelopackApp.Build().Run()` as the first
   statement of `Main`, `IUpdateService` port (check after UI is
   visible, periodic + manual, policy modes automatic/prompt/manual/
   disabled, update-on-exit or restart banner), no update logic in
   dev runs. Pin the vpk tool and the Velopack package to matching
   versions and verify flags against current docs before writing the
   workflow.
2. `release.yml`: tag-triggered, per-RID publish, vpk pack (Windows
   Setup + msi, macOS pkg, Linux package), signing when secrets
   exist, checksums, CycloneDX SBOM, provenance attestation; fail on
   the placeholder catalog public key and on unverified catalog
   entries.
3. `nightly.yml` with retention cleanup.
4. `tools/FakeFeed` and the end-to-end scenarios against it
   (install, first run, update check, update apply, rollback, offline,
   broken feed).

## Phase E - first-run wizard, settings, documentation - PARTIALLY DONE

- Settings already carry storage/updates/database settings fields from
  Phase B; the first-run wizard (Welcome, Storage, Components,
  Provisioning, Done), the Settings pages for
  Storage/Updates/Database/Diagnostics, and the CLI subcommands
  (`components list|verify|install|import|gc`, `diagnose`,
  `--first-run --accept-defaults`) are outstanding.
- Documentation outstanding: README Install/Develop split,
  `docs/deployment.md`, `docs/release-runbook.md`,
  `docs/it-admin-guide.md`, `docs/security/supply-chain.md`,
  `docs/qa/phase2-e2e.md`, `CHANGELOG.md`. ADRs 0001-0004 exist; the
  brief also asks for ADRs on installer technology, runtime strategy
  (framework-dependent vs self-contained per OS), dependency
  resolution, update feed/channels and the directory model - write
  them when those decisions are implemented, not before.

## Known placeholders (fail-closed, by design)

- `ProductInfo.CatalogPublicKey` is an all-zero placeholder: catalog
  downloads are rejected until the owner generates a key pair with
  `tools/GameStudio.CatalogSigner` and embeds the real public key.
- The component catalog source (`ENJIIN_COMPONENT_CATALOG_URL`) has no
  default URL; machines without it resolve components from the store,
  user paths and system discovery only. The release runbook must
  define the real feed before any release.
- No release artifacts exist yet (Phase D); `v0.1.0` is a source tag,
  not a downloadable build.
