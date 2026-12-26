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

