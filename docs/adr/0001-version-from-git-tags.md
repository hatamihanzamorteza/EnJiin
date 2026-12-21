# ADR 0001: Derive version numbers from git tags

Date: 2026-12-21
Status: accepted

## Context

Phase 2 turns the repository into an installable product: installer,
update feed and assemblies must agree on one version. The Phase 1 code
hardcoded `<Version>0.1.0</Version>` in `Directory.Build.props`, and a
hand-edited version is how installers and feeds drift apart from the
binaries they ship.

## Decision

Use MinVer to stamp assembly and package versions from git tags,
repository-wide:

- Tags use the `v` prefix. `v0.1.0` marks the Phase 1 baseline commit
  (`8862251`), so every version that follows counts its height above a
  real released state.
- The static `<Version>` property is gone from `Directory.Build.props`;
  MinVer is the only source.
- Commits after a tag build as pre-releases of that tag
  (`0.2.0-alpha.N`, height-ordered). Release builds are made by tagging.
- CI checks out full history with tags, because MinVer walks the tag
  graph and a shallow clone would silently produce a wrong version.

## Consequences

- One number everywhere: the About box, the installer, the update feed
  and the DLL file version all read the same source.
- Version bumps are tag operations - `git tag v0.2.0` on the release
  commit - and land in the release workflow, not in a props file.
- Untagged development builds look like pre-releases by design, which
  makes nightly artifacts impossible to confuse with releases.
- Source zips (no git metadata) cannot produce a real version; MinVer
  falls back there, and releases only ever come from CI anyway.
