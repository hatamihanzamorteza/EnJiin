# Changelog

All notable changes to EnJiin. The format follows
[Keep a Changelog](https://keepachangelog.com/); versions come from git
tags via MinVer.

## [0.2.0] - unreleased

### Fixed - the startup crash, the missing icon and the blind suite

- The installed app no longer dies before any window appears: a
  hand-written `InitializeComponent()` in the startup windows shadowed
  the XAML compiler's generated one, so the named-control fields were
  never assigned and the first splash threw a `NullReferenceException`
  with no window, no log and no exit code. The generated method owns
  the windows again (ADR 0018).
- A crash can no longer be silent: every unhandled exception becomes
  a redacted crash report (`<state root>/crash-reports/`, with
  fallbacks) and a native message box, and the process exits with the
  distinct code 70 (ADR 0018).
- Every window - splash, failure, main, wizard and dialogs - shows the
  product icon, and `EnJiin.exe` carries an embedded icon resource so
  the taskbar and the shortcuts stop showing the generic one
  (ADR 0018).
- The nightly and release channels pack the same Windows prerequisites
  (the .NET 10 x64 runtime and the Visual C++ 2022 Redistributable);
  the list lives once, in the pack script, and the Setup.exe shows the
  product splash while it installs (ADR 0019).
- The suite is no longer blind to the product: every pull request
  constructs every window and view headlessly, renders the splash, the
  failure window and the wizard to non-blank images, and launches the
  real packed installer on a desktop session to prove a window, the
  first-run wizard, no crash report and a clean exit - before the
  nightly or release publish step may run (ADR 0018).

### Added - Phase 3 (the first run, provable updates, data safety)

- The first-run wizard: welcome, storage locations (validated:
  writable, outside the app folder, free space), one row per component
  with the exact download size and a ticked consent box, database
  mode (managed local, or an external server with a tested connection
  string), and provisioning with progress, cancel and retry. The same
  screens run unattended through `--first-run --accept-defaults`, and
  a failed start reopens the wizard at the step that failed.
- Headless updates on the CLI: `EnJiin update check|download|apply|status`
  with `--channel`, `--json`, `--no-restart` and stable exit codes,
  sharing the GUI's update services. The end-to-end proof installs and
  updates real packages on all three operating systems and asserts by
  file hash that downloaded components are kept across updates.
- Standing consent: a component re-downloads without asking only when
  it is the same component, the same major and no more bytes - always
  with visible progress; anything else reopens the wizard.
- The Settings pages: the storage table (verify, repair, relocate with
  rollback, remove), updates, the database status and backups folder,
  about (the licence, the SBOM and the third-party notices now ship
  inside every installer) and diagnostics (log folder, redacted
  diagnostics text).
- `EnJiin database upgrade-plan` and `database upgrade --confirm`:
  the explicit, reversible move to a newer PostgreSQL major - full
  backup, verified restore, the old data directory kept.
- The release safety net: the plain-language preflight checklist, the
  owner key ceremony for rotating the catalog signing key, and
  draft-verify-publish - a release stays a draft, invisible to every
  client, until every asset is re-downloaded and verified from its
  final URLs.

### Changed - Phase 3

- The managed database cluster's own `PG_VERSION` binds every later
  resolution: nothing re-initializes or deletes a data directory, and
  a machine never installs a component version older than the newest
  one it already holds.
- Every workflow job carries an explicit timeout, and workflow
  artifacts expire on a schedule (packages after three days, test
  results and coverage after seven) so the free account's storage
  quota is never silently consumed.

### Added - Phase F (review fixes)

- One component location contract (install root + bin directory) for
  every origin; the managed database provisioner and health checks no
  longer append `bin` themselves (fixes discovered installs failing
  with `bin/bin/initdb`) (ADR 0006).
- User-chosen PostgreSQL directories accept both the install root and
  its bin directory; not-found messages list exactly what was probed.
- Platform-aware discovery: environment variables, version-folder
  wildcards and the EDB installer's Windows registry records behind a
  testable abstraction; the highest in-range installation wins and the
  choice is recorded.
- A second launch brings the running window to the front.

### Added - Phase D (installer, updater, release pipelines)

- Velopack 1.2.161 integration: per-user Windows Setup + MSI with a
  .NET 10 runtime prerequisite, self-contained variant, Linux
  AppImage, macOS packages; `VelopackApp.Build().Run()` is the first
  statement of Main (ADRs 0007, 0008).
- Self-update: `IUpdateService` port, policy coordinator (mode
  precedence, 4-hour interval, quiet backoff, minimum supported
  version), Velopack adapter, "Restart to update" banner with release
  notes, crash detection via a launch-health marker (ADR 0009).
- `tools/GameStudio.CatalogBuilder` (downloads, hashes and verifies
  plain-archive artefacts, merges the manifest, writes the catalog)
  and the signed-catalog release asset pipeline.
- `release.yml` and `nightly.yml` with dry-run paths; checksums,
  CycloneDX SBOM, third-party notices, provenance on public repos.
- `tools/GameStudio.FakeFeed` local feed server.

### Added - Phase E (CLI, docs)

- Command line: `components list|verify|install|import|gc`, `diagnose`,
  `--first-run --accept-defaults`, `--offline`.
- Documentation set: deployment, release runbook, IT admin guide,
  supply-chain security, go-public checklist, e2e test plan.

### Fixed

- An all-zero catalog public key now fails closed as "no catalog"
  instead of throwing at startup.
- Cross-OS CI failures from Phase C (resolver test data, provisioner
  extension names, SQLite handle leaks, the Windows wake-up signal).

## [0.1.0] - 2026-12-21

Initial Phase 1 baseline: projects, characters, world, assets,
documentation domains; PostgreSQL persistence; templates; the Web API.
