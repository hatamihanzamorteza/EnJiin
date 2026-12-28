# ADR 0016: Apple Silicon runs the managed service component under Rosetta 2

## Status

Accepted (2026-12-27). You can override it: an arm64 Mac can be kept on
discovery and offline import by removing the fallback, or pointed at a
native installation through the wizard's database step.

## Context

EnJiin ships native builds for both macOS architectures (`osx-arm64`
on the default channel, `osx-x64` on a separate channel for Intel
Macs). The managed PostgreSQL component, however, only exists as an
x64 archive: EDB - the one publisher whose plain archives the catalog
carries - builds macOS binaries for x64 only. Until this decision, an
arm64 Mac resolved no artefact at all (the resolver refused to cross
architectures), so the flagship machine shape could not run the
managed database without finding or importing PostgreSQL on its own -
a broken first run on the most common new Mac.

The real-PostgreSQL workflow already proves the missing piece: the
EDB x64 binaries run the full managed lifecycle (provision, migrate,
round-trip, upgrade) on an arm64 `macos-latest` runner after
`softwareupdate --install-rosetta --agree-to-license`.

## Decision

**macOS is the one platform where selection may fall across
architectures**: an `osx-x64` service artefact serves an `osx-arm64`
machine (exact runtime identifier first, same architecture second,
then this fallback - a native arm64 artefact always wins when the
catalog grows one).

Visibility and consent:

- The wizard's Components step and the plan text say so: the row
  notes "The download is an x64 build that runs under Rosetta on this
  Mac."
- Rosetta is a wizard prerequisite on arm64 Macs, checked exactly like
  the Visual C++ runtime on Windows: when the Rosetta marker file is
  missing, the row explains that the component needs it and names
  Apple's one documented command
  (`softwareupdate --install-rosetta --agree-to-license`); nothing
  downloads until the check passes, and pointing at an existing
  PostgreSQL installation remains available.

**Windows and Linux never fall across architectures.** x64 emulation
on Windows-arm64 is unverified for a long-running service component
with shared-memory semantics, and x64 Linux binaries simply do not run
on arm64 Linux; those machines keep falling back to discovery and
offline import, which the wizard's rows already explain. The
experimental `win-arm64` build stays on that path until real-hardware
verification says otherwise.

## Alternatives considered

- *Keep refusing arm64 managed downloads*: the status quo; a first run
  that cannot finish on a new Mac is a broken promise, not caution -
  Rosetta is Apple's supported compatibility layer, and the workflow
  proves the binaries.
- *Build and ship an arm64 PostgreSQL ourselves*: a native build of a
  database engine is a support and security liability the product
  must not own; revisit only if EDB publishes arm64 binaries (the
  catalog builder takes an `osx-arm64` artefact the day one exists -
  the native artefact then wins automatically).
- *Fall back across architectures everywhere*: rejected - a service
  component under unproven emulation is a data-safety risk, and silent
  emulation is the kind of surprise this project does not ship.

## Consequences

- `SelectArtefact` grew an injectable runtime identifier (the
  selection is unit-tested with `osx-arm64`, `win-arm64` and
  `linux-arm64` machines); the Rosetta note and the refusal cases are
  covered by tests, and the real-binary proof runs in the
  `real-postgres` workflow's `macos-rosetta` job.
- The macOS e2e channel (`osx-x64`) is unaffected; the arm64 channel
  now finishes its first run the same way.
- Performance under Rosetta is acceptable for a development database;
  heavy production workloads get pointed at an external server, which
  the database step offers.
