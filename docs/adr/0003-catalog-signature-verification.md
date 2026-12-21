# ADR 0003: Catalog signatures are verified through an adapter

Date: 2026-12-21
Status: accepted

## Context

The component catalog is downloaded from the network, and everything the
application later executes (database engines, tools) is acquired through
it, so a tampered catalog is the highest-value attack target in the
product. The plan calls for an Ed25519 signature over the catalog bytes,
with the public key embedded in the application and the private key kept
offline by the publisher.

The constraint conflict: `GameStudio.Components` must depend only on
`GameStudio.Platform` and the BCL, but the .NET base class library has no
Ed25519 implementation (verified on .NET 10: no
`System.Security.Cryptography.Ed25519`). Something has to give.

## Decision

- `GameStudio.Components` stays dependency-free. It defines
  `ICatalogVerifier` and `SignedCatalog.Load`, which verifies before
  parsing; an unverified catalog is never consulted.
- The Ed25519 adapter lives in `GameStudio.Infrastructure` and uses
  BouncyCastle.Cryptography, pure managed, no native code per platform.
  The embedded public key travels with the adapter.
- The signing side is an offline tool (`tools/GameStudio.CatalogSigner`),
  never shipped to users; the private key never touches a build machine
  with network access.
- If the BCL grows Ed25519 later, the adapter becomes a BCL call and the
  package reference disappears; nothing else changes.

## Consequences

- The library that decides what is trustworthy has a dependency surface a
  reviewer can check in one sitting (Platform + BCL only).
- One managed cryptography dependency enters the product, in the adapter
  layer, where it is visible in the SBOM and pinned centrally.
- Verification code paths are unit-tested with a fake verifier; the
  Ed25519 adapter is tested against signatures produced by the signer
  tool, so both sides of the pair are exercised.
- Catalog JSON is canonical enough (no timestamps, stable field order by
  serialization) that signing the exact downloaded bytes is
  deterministic; the signature covers the bytes, not a re-serialization.
