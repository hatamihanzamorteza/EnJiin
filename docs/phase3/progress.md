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
