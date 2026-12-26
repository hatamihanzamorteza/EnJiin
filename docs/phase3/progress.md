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

## Next in this branch

P2 (first-run wizard), P3 (Settings completion), P4 (release
preflight and the draft-publish rehearsal), P5 (the ADR for the
directory model, the macOS/Linux catalog questions, branding docs,
licence notices) - each with CI green on all three OSes and its
evidence recorded here.

