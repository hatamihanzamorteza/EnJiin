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

## Scripted scenarios (FakeFeed)

The automated coverage below runs in CI on every push (real HTTP, real
downloads, real signature checks). The remaining scenarios are scripted
here for a human with a desktop session; FakeFeed serves the same
shapes a production release does.

Start a feed:
```bash
dotnet run --project tools/GameStudio.FakeFeed -- --root ./feed --port 8756
# feed/ contains releases.linux.json / releases.win.json, *.nupkg,
# Setup files (from scripts/release/pack-*.sh), component-catalog.json
# (+ .sig), and the component archives.
```

Automated today (test names):

- **Signed catalog installs and health-checks a component** and a
  second reconciliation downloads nothing
  (`ComponentFeedEndToEndTests.A_signed_catalog_installs_and_health_checks_the_component`)
  - scenario 1's provisioning mechanics and scenario 3's
    "only what is missing is downloaded".
- **A tampered catalog is rejected as if absent**
  (`A_tampered_catalog_is_rejected_as_if_absent`) - scenario 6's
  corrupt feed.
- **A 404 feed is a quiet recoverable state**
  (`A_404_feed_is_a_quiet_recoverable_state`) - scenario 6's broken
  feed, the exact private-repository state.
- Download resume, hash mismatch, mirror failover, kill-mid-install,
  garbage collection (`DownloadAndInstallTests`, `StoreTests`).
- Two instances at once (`ActivationSignalPollerTests`,
  `SingleInstanceGuardTests`).
- The migration guard (`SafeDatabaseMigratorTests`) - scenario 7's
  newer-database refusal.

Manual / scripted with a desktop session (each maps to a numbered
scenario):

1. Pack two versions (`pack-*.sh`) into one feed dir (vpk builds the
   delta automatically), install v1 from the Setup, hash the component
   store and state root, launch - it updates within 20s + downloads;
   verify with `EnJiin diagnose` that the component store is
   byte-identical (scenario 2) and the database data is intact.
2. Bump the manifest's required component minor and pack v3: after the
   update only the new component version downloads side by side;
   `EnJiin components gc` removes the old one (scenario 3).
3. Install the official PostgreSQL (and confirm the .NET runtime is
   present) before the first run: `EnJiin diagnose` shows `External`
   reuse and the store stays empty (scenario 4).
4. External mode against `docker compose up -d`: zero components
   (scenario 5).
5. Corrupt an archive mid-download (proxy or `FailNextRequests` in a
   local harness), point at a read-only or full target directory, and
   use paths with spaces and non-ASCII characters (scenario 6).
6. Uninstall: workspace and components survive; the opt-in removal
   works (scenario 8).
