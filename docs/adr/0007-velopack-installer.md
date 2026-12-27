# ADR 0007: Velopack for installer and self-update

## Status

Accepted (Phase D1).

## Context

The product must install per-user without admin rights, appear in
Add/Remove Programs, keep shortcuts and an icon, self-update from
GitHub Releases, and produce packages for Windows, Linux and macOS from
CI on matching runners. Squirrel-style installers are abandoned
(Windows-only, unmaintained); MSIX brings store signing constraints;
hand-rolled installers and updaters are the single largest source of
broken desktop releases.

## Decision

Use **Velopack 1.2.161** (the current stable release; `vpk` tool and
`Velopack` package pinned to the same version) for:

- Windows: per-user one-click **Setup** plus an **`--msi`** machine-wide
  package for IT deployment. Shortcuts default to Desktop + Start Menu;
  the package id and executable name are `EnJiin`.
- macOS: the package vpk produces on macOS runners, with signing and
  notarization hooks driven by CI secrets.
- Linux: the AppImage vpk produces on Linux runners.

Facts verified against the pinned version (vpk `--help`, the Velopack
NuGet assembly and its source tree, and the bootstrapping docs):

- `vpk pack` flags per OS: `--packId --packVersion --packDir --mainExe
  --channel --icon --releaseNotes`, Windows adds `--framework
  --msi --noInst --splashImage --shortcuts --signParams
  --signTemplate --instLocation`; Linux packs an AppImage with
  `--categories --compression`.
- `--framework` accepts `net{major.minor}-{arch}-{type}` with type
  `runtime | aspnetcore | desktop | sdk`; Avalonia runs on the plain
  runtime, so EnJiin's prerequisite is **`net10.0-x64-runtime`**, not
  the desktop runtime. Velopack "accepts any installed release and
  installs the latest available only if missing".
- Runtime API: `VelopackApp.Build().Run()` is the first statement of
  `Main`; `UpdateManager` with `GithubSource` / `SimpleWebSource` /
  `SimpleFileSource`, `UpdateOptions.ExplicitChannel` and
  `AllowVersionDowngrade`; assets carry `NotesMarkdown` release notes.

Signing: Authenticode/Azure Trusted Signing and Apple Developer ID come
from repository secrets in the release workflow; unsigned development
builds are allowed and labelled; a stable release fails if signing is
required and missing.

## Alternatives considered

- *MSIX*: rejected for now - signing/store constraints and weaker
  per-user semantics on older Windows.
- *ClickOnce*: no cross-platform story.
- *Custom installer + updater*: precisely the failure mode this phase
  exists to avoid; Velopack already solves delta updates, install
  hooks and atomic application of updates.

## Consequences

- `VelopackApp.Build().SetArgs(args).Run()` is the first statement of
  `Program.Main`; anything before it breaks install/update hooks.
- The `Velopack` package appears only in `GameStudio.Desktop` (the
  `VelopackApp` hook) and `GameStudio.Infrastructure` (the update
  adapter); an architecture test keeps every other assembly free of
  it, so the update framework can be replaced behind `IUpdateService`.
- vpk runs per OS in CI; packaging Windows Setup/MSI is only possible
  on a Windows runner, Linux AppImages on Linux, macOS packages on
  macOS.

## Amendment (2026-12-27): Linux ships the AppImage only - no tar.xz

The recurring question, settled: **no plain `tar.xz` next to the
AppImage.** The update feed serves exactly one package per channel; a
tar.xz install could never update itself from that feed, so it would
silently strand users on old builds - the exact failure this phase
exists to prevent. The AppImage is self-contained, updates through
the same verified flow as every other platform, and a user who needs a
plain tree can run `./EnJiin-*.AppImage --appimage-extract` (the
extracted tree then simply does not self-update, which is the user's
explicit choice). Revisit only when a distribution channel asks for a
format we can serve updates through (a repository/package-manager
story), not as a second artifact on the releases page.
