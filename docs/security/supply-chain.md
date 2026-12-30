# Supply-chain security

How EnJiin keeps "download code onto a user's machine" from becoming
"run whatever the network says". Written for auditors; plain terms.

## Threat model

Three channels deliver code to a user's machine: the application
packages (Velopack feed), the component catalog, and the component
archives the catalog points at. Each has a distinct trust chain.

## The three chains

1. **Application updates (Velopack).** The feed is GitHub Releases of
   this repository (ADR 0009): `releases.{channel}.json` plus Velopack
   `.nupkg`s. Velopack verifies every package's embedded checksums
   against the feed index, refuses downgrades, and the client
   additionally refuses anything below
   `ProductUpdatePolicy.MinimumSupportedVersion`. Machine policy can
   pin a different feed URL (internal mirror). Unauthenticated GitHub
   API access is rate-limited, which the design absorbs (4-hour check
   interval, quiet backoff).
2. **The component catalog.** `component-catalog.json` is **Ed25519
   signed** (ADR 0003; BouncyCastle adapter) with a key whose public
   half is embedded in the application - and only machine policy (or a
   Debug build) can substitute a different trust root. An unsigned,
   wrongly signed, tampered or structurally invalid catalog is
   "unavailable": nothing is downloaded from it, ever. The private key
   lives only as the repository secret `CATALOG_SIGNING_KEY` (CI) plus
   the offline backup ADR 0010 requires; it is never committed, logged or
   shipped.
   - *Feed source restriction:* a catalog URL configured through the
     policy or `ENJIIN_COMPONENT_CATALOG_URL` must be **HTTPS**, or
     plain HTTP bound to the machine's loopback interface (the local
     test feed). Plain HTTP to a remote host, `file:` and `ftp:` are
     refused - a URL the administrator did not secure is treated as no
     feed, never silently replaced by the default.
   - *Anti-rollback:* a machine that already holds version N of a
     component never installs anything older from a catalog - even a
     correctly signed one. A stale or hostile feed offering last
     year's version cannot become this machine's working component;
     repairing the exact installed version still passes, and a real
     downgrade goes through removing the newer installation first
     (Settings > Storage) so it is an explicit act.
3. **Component archives.** Every artefact in the catalog carries an
   exact size and SHA-256; downloads that do not match are deleted,
   not retried. Extraction is traversal-safe (dot-dot, absolute paths,
   drive letters and link/device entries rejected). Installs are
   staged and atomically renamed under a cross-process lock.
   - *Baseline embedded (ADR 0020):* every build embeds a signed
     baseline catalog, verified against the embedded public key; the
     online feed can only refresh it (newer sequence, validly signed,
     unexpired), never disable it. A build without a usable catalog
     cannot ship: the nightly and release pipelines require the
     signing key, and the packaged smokes assert the installed app
     reports a signed catalog.
   - *Mirrors:* after hash-verifying each pinned vendor archive, the
     `catalog-publish` workflow mirrors it at a deterministic name on
     this repository's own `component-catalog` release, and the
     catalog lists that URL beside the vendor's. The acquirer tries
     the vendor first and each mirror after it, so a vendor URL that
     disappears never breaks a download. Redistribution is permitted
     by the artifacts' licences (recorded per source in
     `tools/GameStudio.CatalogBuilder/catalog-sources.json`; the
     PostgreSQL Licence is BSD-style and requires retaining the
     copyright notice, which the mirrored archive itself carries).
     The `catalog-health` workflow verifies weekly that every
     catalogued URL answers with the catalogued size.

## Build integrity

- CI (3 OSes) and the release pipeline run the full test matrix, a
  format gate, a vulnerable-package gate (`dotnet list package
  --vulnerable`), secret scanning (gitleaks) and CodeQL once the
  repository is public.
- Release actions are pinned to commit SHAs; least-privilege
  permissions (`contents: read`, elevated only where needed);
  third-party dependencies are pinned centrally
  (`Directory.Packages.props`).
- Releases carry `checksums.txt`, a CycloneDX SBOM and
  `THIRD-PARTY-NOTICES.txt`; build-provenance attestation runs on
  public repositories and is skipped (logged) on private ones.
- A pattern scan of the full git history found no tokens or private
  keys; every commit author email is a GitHub noreply address.

## Known limitations (stated, not hidden)

- The catalog signing key pair is real (ADR 0010): the public key is
  embedded in `ProductInfo.CatalogPublicKey`, the private key lives
  only as the `CATALOG_SIGNING_KEY` repository secret. Compromise of
  the repository secret equals compromise of catalog authenticity;
  rotating the pair and shipping a release recovers.
- Windows/macOS packages are unsigned until code signing is
  configured; unsigned builds are labelled.
- Build provenance is unavailable while the repository is private.
- The catalog currently has no Linux artefact (no verified
  plain-archive source); Linux machines resolve components from the
  system and offline imports.
