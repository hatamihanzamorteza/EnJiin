# Phase 2 end-to-end test plan

Every scenario that cannot run unattended in CI is scripted here so a
human can execute it in a few minutes with the same steps every time.
Scenarios that ARE automated are listed with their test names. The plan
grows with Phase D (installer, updater, FakeFeed) and Phase E (wizard,
CLI); what is here today is what exists today.

## Automated (in CI, all three OSes)

- Component resolution precedence and the location contract matrix:
  `GameStudio.Components.Tests` (`ComponentResolverTests`,
  `SystemComponentDetectorTests`, `PathCandidateExpanderTests`) and
  `GameStudio.Infrastructure.Tests`
  (`ProvisionerLocationContractTests` - discovered on PATH, discovered in
  a candidate directory, user-chosen install root, user-chosen bin
  directory, managed-store install, each reaching a working provisioner).
- Download resume, hash mismatch, mirror failover, proxy, atomic
  install, kill-mid-install, garbage collection:
  `GameStudio.Components.Tests` (`DownloadAndInstallTests`,
  `StoreTests`) against a real local HTTP server.
- Catalog schema and signature verification:
  `GameStudio.Components.Tests` (`ManifestAndCatalogTests`),
  `GameStudio.Infrastructure.Tests` (`Ed25519CatalogVerifierTests`).
- Single-instance signalling and the wake-up poller:
  `GameStudio.Platform.Tests` (`SingleInstanceGuardTests`),
  `GameStudio.Desktop.Tests` (`ActivationSignalPollerTests`).
- Startup pipeline ordering, migration guard, recovery flow:
  `GameStudio.Desktop.Tests` (`StartupPipelineTests`,
  `StartupStepsTests`, `StartupRecoveryTests`).

## Manual checks

### M1 - Second launch brings the window to the front (F4)

Automated coverage ends at the callback that the poller raises on the
UI thread; the final hop - a real window coming to the front - needs a
desktop session.

1. Start EnJiin (`dotnet run --project src/GameStudio.Desktop`) and wait
   for the main window.
2. Minimise the window.
3. Launch a second instance of the same build from a terminal.
4. Expected: the second process exits immediately, the first window is
   restored from minimised and brought to the front. No second window
   appears, no error dialog.
5. Repeat without minimising: the window must come to the front.

Expected result: PASS when the window is restored and focused both
times, FAIL when nothing happens or a second window opens.

### M2 - Discovery on a real machine (F3)

Run `dotnet run --project src/GameStudio.Desktop` on a machine with a
real PostgreSQL installed by the official installer, in managed database
mode. Expected: the startup log shows
`Component 'postgresql': <version> via External` with a note naming the
source (registry on Windows, globbed version folder on Linux, Postgres.app
or Homebrew on macOS), and the app reaches the dashboard without
downloading anything.

### M3 - Reuse does not touch the installed server (R5, guard)

After M2, while EnJiin runs, verify the machine's own PostgreSQL service
(if any) is still stopped / unchanged, and that no new data directory
exists under the PostgreSQL install root. The managed cluster lives
under EnJiin's state root only.

## Scenario backlog (Phase D/E will automate or script these)

1. Install v0.1.0 on a clean machine; first run provisions into the
   chosen folder; record file hashes and timestamps.
2. Publish v0.1.1 (code change only); launch v0.1.0; it updates;
   component files byte-identical, zero component downloads, database
   data intact.
3. Publish v0.2.0 requiring a newer component minor; update; only that
   component downloads side by side; the old one survives until garbage
   collection.
4. Pre-installed PostgreSQL and .NET are found and reused to a running
   database: nothing downloaded, nothing modified.
5. External-database mode with zero components (docker compose path).
6. Failure cases: corrupt download, network drop mid-download, mirror
   failover, broken or unreachable feed (404/403), two instances at
   once, read-only target, low disk space, spaces and non-ASCII paths.
7. A newer database schema with an older app refuses to start with a
   clear message.
8. Uninstall keeps the workspace and components unless the user opts to
   remove them.
