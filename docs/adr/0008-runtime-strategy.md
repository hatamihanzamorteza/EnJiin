# ADR 0008: Runtime strategy per platform

## Status

Accepted (Phase D1).

## Context

Two conflicting requirements: R2 (installable, per-user, no admin
rights) and R5 (reuse what the machine already has). A self-contained
build ignores an installed .NET runtime entirely and doubles download
size; a framework-dependent build needs the runtime present.

## Decision

| Platform | Variant | Runtime |
| --- | --- | --- |
| Windows x64 (primary) | Framework-dependent, **`--framework net10.0-x64-runtime`** | The installer accepts any installed .NET 10 x64 runtime and installs one only when missing |
| Windows x64 | Self-contained variant, packaged separately, labelled "zero-prerequisite" | For locked-down or offline machines |
| Windows arm64 (experimental) | Self-contained | Built and packaged in CI, not verified |
| Linux x64 | Self-contained AppImage | Distros vary too much for one shared runtime assumption |
| macOS arm64/x64 | Self-contained | Same reasoning; Homebrew/system runtimes are not a dependency |

The two Windows variants are **never combined**: one channel, one
package, each complete in itself. The prerequisite mechanism is the
Velopack `--framework` flag (verified against vpk 1.2.161: the setup
bootstrapper checks the installed runtime and downloads it from
Microsoft's official location only when needed).

ReadyToRun is off until measurements show it helps; trimming is off
(Avalonia and EF Core are not trim-safe without dedicated testing).

## Alternatives considered

- *Self-contained everywhere*: simplest and most robust, but Windows
  downloads double for the primary audience and the installed runtime
  the enterprise already deploys is ignored.
- *Framework-dependent everywhere*: no offline/locked-down story on
  Windows, and unreliable on Linux/macOS.

## Consequences

- The release workflow publishes `win-x64` twice (framework-dependent
  and self-contained) with distinct artefact names, and each RID's
  package is built on a matching runner.
- A .NET 10 runtime installed by IT lands in the same place the
  official installer puts it, so the framework-dependent setup accepts
  it (R5 reuse, scenario 4 of the e2e plan).
- The self-contained variant's larger download is acceptable: it is
  the fallback, not the default.
