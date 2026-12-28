# ADR 0010: Catalog signing key custody

Date: 2026-12-26
Status: accepted

## Context

ADR 0003 verifies the component catalog with an Ed25519 signature: the
public key is embedded in the application, the private key signs the
catalog in the release pipeline. Until now the embedded key was an
all-zero placeholder - the documented fail-closed state in which no
catalog is trusted and no component downloads happen. The release
workflow refuses a real release while the placeholder is in place.

The owner asked for the key to be handled as part of the release
preparation, including storage of the private key.

## Decision

- The production key pair is generated with
  `tools/GameStudio.CatalogSigner keygen` (BouncyCastle, Ed25519).
- The **public** key `ba3ba13991c6e543c23a9f41732b22d6169583fa0861bd69e6213497a6a92e8f`
  is embedded in `ProductInfo.CatalogPublicKey` and committed. It is
  public by design; it only verifies.
- The **private** key exists only as the repository secret
  `CATALOG_SIGNING_KEY` (the release workflow writes it to a
  `signing-key.txt` file, signs, and deletes it in the same step). It
  is not written to any repository file, log or document, and not in
  this ADR.
- The pair was verified end to end before storage: `CatalogSigner
  sign` on a sample catalog, whose fail-closed self-check derives the
  public key from the private key and verifies the signature.

## Alternatives

- The owner generating and storing the key offline: still possible and
  honoured - rotation below. Chosen against for now because the
  release pipeline needs the secret either way, and the owner asked
  for this to be handled.
- A hardware token / KMS-bound key: out of scale for this product;
  revisit if the catalog feed becomes high-traffic.

## Consequences

- The fail-closed placeholder state is over: installed apps can now
  trust a catalog signed by the pipeline, and the release workflow's
  placeholder gate passes.
- Rotation procedure (deliberately simple, no tooling): run
  `CatalogSigner keygen`, replace the constant in `ProductInfo`,
  update the `CATALOG_SIGNING_KEY` secret, publish the next release.
  During the transition old installs verify the previous catalog and
  new ones the new catalog; because each release publishes its own
  catalog, no dual-signing window is needed.
- Compromise of the GitHub repository (secret read or overwrite)
  equals compromise of catalog authenticity; the blast radius is a
  malicious component catalog, which is the exact risk ADR 0003
  enumerates. The secret is the asset to protect; rotating the pair
  and shipping a release recovers.
- The e2e update tests (Phase 3) deliberately use **throwaway** key
  pairs pinned through the machine policy, never this production key.

## Amendment (2026-12-27): the owner-held key

The first pair was machine-generated and its private half existed only
as the repository secret - no backup anywhere, so one lost repository
secret would mean the catalog can never be signed again. The decision
is amended:

- **Recommended before the first public release**: the owner rotates to
  an owner-held, backed-up key with
  `scripts/release/rotate-catalog-key.sh` (or the `.ps1` twin). The
  ceremony generates a fresh pair, proves it with a sign-and-verify
  self test, writes the private half to an owner-only file in a
  folder the owner chooses (never printed, never committed), sets the
  repository secret through the authenticated `gh` CLI (or prints the
  exact manual steps), and updates
  `ProductInfo.CatalogPublicKey` in the working tree for the owner to
  commit through a pull request.
- **The owner stores an encrypted backup of the private key file** (a
  password manager is ideal). Without a backup, a lost machine means
  the feed can never be rotated again.
- The rotation procedure above (the simple no-tooling path) remains
  valid as a fallback; the ceremony script is the supported path
  because it cannot print the key and self-tests before changing
  anything.
