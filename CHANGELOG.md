# Changelog

All notable changes to EnJiin. The format follows
[Keep a Changelog](https://keepachangelog.com/); versions come from git
tags via MinVer.

## [Unreleased] - phase2/installable-app branch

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
