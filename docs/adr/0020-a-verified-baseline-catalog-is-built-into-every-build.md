# ADR 0020: A verified baseline catalog is built into every build

## Status

Accepted (2026-12-30). You can override it: the stable URL, the
mirroring and the signing rules are operational decisions with the
options spelled out below.

## Context

A nightly installed on Windows 11 showed, at the wizard's Components
step: *"PostgreSQL not available. The component catalog could not be
loaded or verified, so nothing can be downloaded"* and *"no detection
rule exists for this operating system, so the system was not
searched."*

The first sentence had a mechanical cause. The only catalog source was
an online URL pointing at `releases/latest/download/component-catalog.json`.
GitHub's `releases/latest` ignores pre-releases, and this repository
has only nightly pre-releases, so the feed answered **404 for every
installed build ever made**. No catalog was embedded in the app, no
workflow built or published one, and the wizard disables its download
action when no catalog is usable. So the download option did not exist
- on any machine, online or not - while the step's text blamed the
machine. The second sentence was a lie of a different kind: the
resolver reported "no detection rule exists" whenever its probe log
was empty, although the embedded manifest does contain a Windows rule;
nothing had been probed, and the user was told the operating system
was the problem.

Two more facts shaped the decision:

1. The catalog is signed (ADR 0003) and the signing key is a
   repository secret. Builds that cannot sign exist and must not be
   impossible: a local checkout, a fork pull request.
2. The catalog's vendor URLs are outside our control. EDB could remove
   an archive, and a download offer that dies when the vendor moves a
   file is a dead end wearing a checkbox.

## Decision

**Every build embeds a baseline catalog.** One shared script
(`scripts/release/build-catalog.sh`, one flag set) runs in ci, nightly,
release, e2e and real-postgres: the CatalogBuilder downloads each pinned
vendor archive named in `tools/GameStudio.CatalogBuilder/catalog-sources.json`,
computes the exact size and SHA-256, verifies the declared entry point
inside the archive, and the pipeline signs the document with the
production key (`CATALOG_SIGNING_KEY`) before any build runs. Every
build job restores the signed document into `catalog/generated/`, and
the Desktop project embeds it as
`GameStudio.Desktop.component-catalog.baseline.json` plus its detached
signature. A build that cannot sign embeds the committed unsigned
development baseline (`catalog/dev/`), which only Debug builds and an
explicit machine policy (`AllowUnsignedBaseline`) accept; the nightly
and release channels *require* the key - a channel build without a
signed, embedded catalog is exactly the build that showed "the catalog
could not be loaded" and can never ship again.

**The online catalog becomes a refresh, never the only source.** At
runtime the embedded baseline is always present and always verified
(signature against the embedded public key; SHA-256 of every artifact
at download). If the online feed is reachable, validly signed,
unexpired and newer (sequence number, plus the persisted anti-rollback
state in the component store), it replaces the baseline; if it is
unreachable, invalid, expired or older, the baseline is used silently
with a log line. "The catalog could not be loaded" disappears as a
user-facing error unless both the baseline and the online document
fail verification - which the embedded-catalog contract tests show
cannot happen in a channel build.

**The live catalog lives at a stable URL that never depends on
`releases/latest`.** `CatalogFeed.DefaultCatalogUrl` points at
`releases/download/component-catalog/component-catalog.json` - the
rolling `component-catalog` release, updated by the `catalog-publish`
workflow whenever `catalog-sources.json` (or the manifest) changes and
weekly, so the document's expiry horizon stays current. The machine
policy can still pin any feed URL or a mirror list.

**Every pinned artifact is mirrored on this repository's releases.**
The builder lists a mirror URL for each artifact at a deterministic
name under the rolling release; `catalog-publish` uploads the
hash-verified archives there. The acquirer tries the vendor URL first
and each mirror after it, so a vendor URL that disappears never breaks
a download. The PostgreSQL Licence (BSD-style) permits this
redistribution; the sources file records each artifact's licence, and
`docs/security/supply-chain.md` documents the reasoning.

**Vendor health is watched, visibly.** The `catalog-health` workflow
runs weekly and beside the release dry run: every URL the catalog
lists - vendor and mirror - must answer with exactly the catalogued
size, or the check fails loudly.

## Options you can override

- **The rolling release tag (`component-catalog`)** could instead be a
  branch, a Pages site or an object store; the release was chosen
  because it needs no new infrastructure, keeps public download URLs
  without authentication, and the workflow already manages releases.
- **Weekly publishing** of an unchanged catalog exists only to keep
  the expiry horizon fresh; sequences are monotonic and an unchanged
  document could be skipped entirely if you prefer fewer releases.
- **The unsigned development baseline** could be refused everywhere
  (even in Debug), which would force every contributor to run the
  builder locally; the accepted trade keeps local development working
  offline while channel builds are impossible without the key.
- **Mirror-before-vendor** is currently vendor-first; if the repository's
  bandwidth costs matter, the policy can pin a mirror that is tried
  first.

## Consequences

- The Components step can always offer a download on a machine with
  internet access, independent of GitHub release states, channels or
  the feed's reachability.
- The catalogue pipeline adds one job per run that downloads the vendor
  archives (hundreds of megabytes); it fails the run when a pinned URL
  dies, which is exactly when a decision (re-pin or mirror) is needed.
- Catalog documents carry schema version 2 with `sequence`,
  `generatedUtc`, `expiresUtc` and `development` fields; schema-1
  documents still parse with sequence 0.
- The embedded document ships inside the executable, so a catalog fix
  means an app update - the online refresh is what keeps a running
  install current between releases.
