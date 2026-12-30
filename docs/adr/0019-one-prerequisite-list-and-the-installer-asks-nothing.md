# ADR 0019: One prerequisite list, and the installer asks nothing

## Status

Accepted (2026-12-28). You can override it: the single-questioner
decision and the splash branding are product decisions with the
options spelled out below.

## Context

Two defects shipped in `nightly-0.1.1-nightly.6` besides the crash:

1. **Prerequisite drift.** `release.yml` packed the framework-dependent
   Windows package with
   `--framework net10.0-x64-runtime,vcredist143-x64`, `nightly.yml`
   with `net10.0-x64-runtime` alone. The Visual C++ 2022 Redistributable
   is what the native SkiaSharp/ANGLE libraries (and the provisioned
   EDB PostgreSQL binaries) load against, so the same product started
   on one channel and failed on a clean machine on the other. The
   framework list lived in two workflows; every new channel was free to
   forget half of it again.
2. **Installer behavior nobody had written down.** The Velopack
   `Setup.exe` is a one-click installer by design: no questions,
   per-user install to `%LocalAppData%\EnJiin`, Desktop and Start
   Menu shortcuts, then the app launches. The owner expected the
   questions (download consent, locations) at install time; they are
   the first-run wizard's questions, and they never appeared because
   the app crashed first.

## Decision

**The prerequisite list lives once.** `scripts/release/pack-windows.ps1`
owns it: the framework-dependent pack passes the `-Prerequisites`
switch, the self-contained pack passes nothing (ADR 0008 keeps the
variants uncombined), and no workflow names a framework ever again.
`PackPrerequisiteParityTests` fails the build if a workflow
reintroduces a `-Framework` list or mixes the switch and the variant.
The installer also shows the branded splash (`--splashImage`, the
placeholder logo) instead of a bare progress bar.

**The one-click installer stays; the first-run wizard stays the only
thing that asks.** Install-time questions would add a second consent
surface (installer UI + wizard), double the e2e matrix, and cannot be
exercised by the headless proofs that cover the wizard today. The
wizard already collects explicit consent for every location and every
component download (ADR 0012/0013), and a clean install opening the
wizard is now proven by the packaged-GUI smoke tests on every pull
request and before every nightly/release publish.

## Alternatives considered

- *The installer asks the questions* (Velopack does not support custom
  installer dialogs without forking the toolchain): a second consent
  surface, unverifiable by the existing proofs, for no user gain -
  the questions still have to be asked again on a fresh state root.
- *Bundling the prerequisites into the self-contained package too*:
  ADR 0008 keeps the self-contained variant prerequisite-free on
  principle; changing that is a separate decision with its own
  clean-machine proof. Flagged below for the owner.
- *A shared YAML anchor between the workflows*: still two files
  holding the same string; the script switch removes the string
  entirely.

## Consequences

- The nightly, release and per-pull-request smoke channels pack with
  the same `-Prerequisites` list, so the proof cannot drift from the
  product; the parity test is the guard.
- The Setup.exe shows the splash image while it installs; the option
  is verified as `--splashImage` on vpk 1.2.161 (jpeg/png/gif).
- The README and `docs/deployment.md` now state the real flags
  (`--silent`, `--installto`, `--verbose`, `--log`; the MSI with
  `--instLocation PerMachine` and `VELOPACK_INSTALLDIR`) and the
  real prerequisite story, instead of the drifted half.

## Decisions you can override

- **Self-contained packages bundle no VC++ Redistributable.** ADR 0008
  rules the variants uncombined, so `win-sc` relies on the machine's
  runtime (the runners always have it, so no proof exists either way).
  If you want it bundled anyway, pass `-Prerequisites` is wrong - the
  switch implies the .NET runtime - so add a dedicated
  `-Redistributable` parameter to the pack script and extend the
  parity test.
- **The splash image is the placeholder logo.** Swap
  `src/GameStudio.UI/assets/enjiin-icon-256.png` for real branding
  before any public release (docs/branding.md).
- **Per-user install stays the default.** IT-managed machines have the
  MSI (`--msi --instLocation PerMachine`); making the Setup.exe
  per-machine would require elevation for every user install.
