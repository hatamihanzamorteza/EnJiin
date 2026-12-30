# Verification history

Every claim below is backed by a GitHub Actions run (green on
windows-latest, ubuntu-latest and macos-latest unless stated otherwise)
or by an artifact that is still downloadable from the repository's
releases. Terms: "verified" means the pipeline ran green on the named
commit; anything less is stated as such.

## Phase 1 - the baseline (tag `v0.1.0`)

- Clean Architecture solution with architecture tests, nullable enabled,
  warnings as errors, coverage floors (`docs/phase2/baseline.md` records
  the starting point: 252/252 tests green).
- MinVer versioning from git tags; `v0.1.0` tags the baseline.

## Phase 2 - installable app (branch `phase2/installable-app`, tip `4f5da4d`)

- Platform layer (single instance, crash reporting, storage roots),
  startup pipeline and guarded migrations.
- Component subsystem: requirements manifest, detection, managed store,
  signed catalog, acquisition with retries and mirror failover.
- Installer (Velopack `vpk` 1.2.161, flags verified against the bundled
  tool's own reference) and the update service; release workflows with
  checksummed, SHA-pinned actions; gitleaks secret scanning.
- CLI, documentation, go-public checklist.
- Evidence: CI runs
  [50986242231](https://github.com/hatamihanzamorteza/EnJiin/actions/runs/50986242231),
  [50994249148](https://github.com/hatamihanzamorteza/EnJiin/actions/runs/50994249148),
  [50998192374](https://github.com/hatamihanzamorteza/EnJiin/actions/runs/50998192374),
  [51003819837](https://github.com/hatamihanzamorteza/EnJiin/actions/runs/51003819837);
  the release dry run
  [51008567796](https://github.com/hatamihanzamorteza/EnJiin/actions/runs/51008567796)
  and the nightly dry run
  [51008545290](https://github.com/hatamihanzamorteza/EnJiin/actions/runs/51008545290)
  fully green on the final tip `4f5da4d`; the installer check
  [51004728638](https://github.com/hatamihanzamorteza/EnJiin/actions/runs/51004728638).

## Phase 3 - first run, provable updates, data safety (branch `phase3/first-run-and-proof`, merged as #3)

- Catalog signing: production Ed25519 pair; the public key
  `ba3ba13991c6e543c23a9f41732b22d6169583fa0861bd69e6213497a6a92e8f`
  is embedded in `ProductInfo.CatalogPublicKey`; the private half lives
  only in the `CATALOG_SIGNING_KEY` repository secret. Custody and
  rotation: ADR 0010.
- Headless update commands (`EnJiin update check|download|apply|status`,
  exit codes 0/1/2/3/4, `--channel`, `--json`), driven by the same
  production services the GUI uses (ADR 0011).
- End-to-end update proof (seven scenarios per OS, every assertion on
  file hashes, timestamps and the feed's request log):
  [51929971276](https://github.com/hatamihanzamorteza/EnJiin/actions/runs/51929971276);
  CI for the same commit:
  [51929975471](https://github.com/hatamihanzamorteza/EnJiin/actions/runs/51929975471).
- First-run wizard with explicit download consent, storage validation,
  recovery entry; the unattended `--first-run --accept-defaults` path
  (ADR 0012). CI at `9aa93d0`:
  [51956665070](https://github.com/hatamihanzamorteza/EnJiin/actions/runs/51956665070);
  e2e with the first-run scenario:
  [51956658440](https://github.com/hatamihanzamorteza/EnJiin/actions/runs/51956658440).
- PostgreSQL major-version safety (ADR 0014), standing consent
  (ADR 0013), the on-disk directory model (ADR 0015), Rosetta
  handling for the macOS service component (ADR 0016), English-only UI
  (ADR 0017), the packaged-GUI smoke proof (ADR 0018), the single
  prerequisite list (ADR 0019).
- Release rehearsal and the capacity-recovery CI runs:
  [52118418010](https://github.com/hatamihanzamorteza/EnJiin/actions/runs/52118418010),
  [52106196574](https://github.com/hatamihanzamorteza/EnJiin/actions/runs/52106196574),
  [52118417954](https://github.com/hatamihanzamorteza/EnJiin/actions/runs/52118417954),
  [52118410586](https://github.com/hatamihanzamorteza/EnJiin/actions/runs/52118410586),
  [52106190241](https://github.com/hatamihanzamorteza/EnJiin/actions/runs/52106190241),
  [52118410566](https://github.com/hatamihanzamorteza/EnJiin/actions/runs/52118410566),
  [52108113968](https://github.com/hatamihanzamorteza/EnJiin/actions/runs/52108113968).

## Post-merge fixes on `main`

- #5: shipped startup crash, missing icon and blind test suite
  (the packaged-GUI smoke and the test-the-test runs came out of it).
- #6: single-instance mutex scoped to the state anchor.
- #7: the publish step downloads only the packages it packs.
- #8: the headless UI test classes share one session.

## The nightly channel

The nightly workflow builds on every push to `main`, runs the test gate
on all three operating systems, packs per-RID, runs the packaged-GUI
smoke on Windows and Linux, publishes a verified draft and un-drafts
it only after every asset re-downloads and matches `checksums.txt`.
The newest nightly is what the nightly channel installs.

## The Components step fix (branch fix/components-step-always-works)

The nightly a user installed on Windows 11 showed "the component
catalog could not be loaded or verified" and "no detection rule exists
for this operating system" at wizard step 3. Two root causes, both
mechanical: the only catalog source was `releases/latest` (which
GitHub serves 404 for a repository with only pre-releases, so no
installed build could ever load one), and the resolver reported "no
detection rule exists" whenever its probe log was empty, although the
embedded manifest contains a Windows rule.

The fix (ADR 0020) is on this branch, verified by the runs recorded
below:

- A signed baseline catalog is embedded in every build (one shared
  pipeline script, `scripts/release/build-catalog.sh`; the nightly and
  release channels require `CATALOG_SIGNING_KEY`), the online feed
  becomes a refresh, and the live catalog moved to the stable rolling
  `component-catalog` release with hash-verified mirrors of every
  pinned vendor archive. The `catalog-health` workflow checks weekly
  that every catalogued URL answers with the catalogued size.
- The structured machine scan (registry views, `PGBIN`/`PGHOME`/
  `PGROOT`, Program Files and per-user folders, package-manager
  locations, other drives, the `PATH`, remembered folders) is shown as
  the wizard's "Where I looked" list with every installation found and
  its fit, and `EnJiin components scan [id]` prints the same report.
- The Components step always offers, in order: use what was found,
  point at a folder (validated live), download into a folder the user
  chooses (size, free space, consent), import an offline bundle, and
  the advanced address-with-SHA-256 form. Downloads into a user-chosen
  folder land there and become the component's recorded location.
- Contract tests on all three operating systems run against the real
  embedded manifest and baseline (every supported OS has a detection
  rule; the signature verifies; the default configuration offers a
  download with the feed unreachable), a Windows-only test proves the
  real discovery of the runner image's own PostgreSQL, and the
  real-postgres workflow downloads the real vendor archive through the
  app's own downloader into a chosen folder before provisioning a real
  cluster on those binaries.
- The packaged-GUI smokes drive the wizard to the Components step and
  assert the scan list, the download offer with its size and the
  absence of both old error sentences, with screenshots; the smoke's
  CLI check proves the installed package reports a signed embedded
  catalog.
