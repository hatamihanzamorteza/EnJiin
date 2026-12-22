# ADR 0009: Update feed, channels and crash detection

## Status

Accepted (Phase D2).

## Context

The feed is GitHub Releases of this repository (the owner will make it
public; no separate releases repository, no private-repo access
design). Channels: `vX.Y.Z` tags are stable, pre-release tags are beta,
pushes to main are nightly. Unauthenticated GitHub API calls are
rate-limited per IP (60/hour), and a static CDN feed may replace
GitHub later.

## Decision

1. **The feed sits behind two abstractions.** The application layer
   defines `IUpdateService` (check/download/apply) and drives all
   policy through `UpdateCoordinator`; the Velopack adapter in
   Infrastructure selects the actual source. A machine policy feed
   override (`UpdateFeedUrl`) accepts an http(s) URL
   (`SimpleWebSource`) or a local directory (`SimpleFileSource`) for
   FakeFeed, testing and air-gapped mirrors.

2. **Channel naming per release and per client.** Stable releases
   carry `releases.{os}.json` feed files (Velopack's release index,
   verified against vpk 1.2.161 output), beta releases
   `releases.{os}-beta.json`, nightly releases `releases.{os}-nightly.json`
   (`win`/`osx`/`linux`). The client requests its channel with
   `ExplicitChannel` = `{os}` + suffix; Velopack's GitHub source merges
   the feeds of every release that carries the channel's index file, so each
   channel only ever sees its own releases - verified against the
   Velopack source (`GitBase.GetReleaseFeed` skips releases without
   the channel's asset).

3. **Quiet failure.** A 404/403 (private repository), a timeout (20s
   cap on the check) or a dead network means "feed unavailable": a
   debug log line, no dialog, no credentials, backoff doubling from
   the 4-hour check interval up to 24 hours. Developer runs
   (`IsInstalled == false`) never check at all.

4. **Policy modes** automatic / prompt / manual / disabled: machine
   policy wins over the user setting; the default is prompt (check and
   download quietly, ask before applying). Automatic downloads and
   applies on exit through Velopack's `WaitExitThenApplyUpdates`.

5. **Minimum supported version.** `ProductUpdatePolicy.MinimumSupportedVersion`
   (0.1.0) refuses feeds offering anything older, defending against a
   broken or hostile feed; Velopack additionally refuses downgrades.

6. **Crash detection, not automatic rollback.** Each launch records a
   "launching" version in `update-state.json`; a version is "healthy"
   after the main window stays up for a minute. A new launch that finds
   an unhealthy predecessor logs a warning pointing at the releases
   page. Velopack replaces the previous version when an update is
   applied, so automatic rollback is **not possible** once a bad
   version is live; previous installers stay downloadable as the
   recovery path. This limitation is stated plainly rather than
   papered over.

## Alternatives considered

- *Velopack's channel-per-release without suffixes*: beta and nightly
  releases would collide (both are GitHub prereleases; the newest
  prerelease wins and the other channel's users see failures).
- *A dedicated releases repository*: explicitly out of scope per the
  brief.
- *Custom rollback by keeping the old app directory*: Velopack's layout
  does not support it without fighting the framework.

## Consequences

- One unauthenticated GitHub API call per check (well within the
  60/hour limit at a 4-hour interval); a future CDN feed only needs a
  new `IUpdateService` adapter and a policy URL.
- Release tooling must name channels consistently (release.yml packs
  `{os}` for stable, `{os}-beta`, `{os}-nightly`).
- The banner and settings talk to `IUpdateService` only; the
  architecture test keeps Velopack out of every assembly except the
  adapter and the Desktop entry point.
