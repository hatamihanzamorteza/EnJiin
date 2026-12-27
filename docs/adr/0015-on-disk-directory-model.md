# ADR 0015: the on-disk directory model

## Status

Accepted (2026-12-27). You can override it per root through the machine
policy or the `ENJIIN_STATE_ROOT` / `ENJIIN_COMPONENTS_ROOT` /
`ENJIIN_WORKSPACE_ROOT` environment variables; the shapes below are the
product's promise about what lives where and what the installer may
never touch.

## Context

EnJiin is a stateful desktop application that owns a database cluster,
hundreds of megabytes of downloaded components and the user's game
projects. The installer (Velopack) owns an application folder and
replaces it on every update; a crash or uninstall must never be able to
destroy user data. Users also need to relocate each category of data
independently (the state root onto a small SSD, the workspace onto a
big spinning disk), IT needs to pin locations centrally, and support
needs one fixed place to look for the pointer that says where
everything else went. Before this was written down in one place the
rules lived across the wizard, the storage resolver and the runbook.

## Decision

Four roots, one fixed anchor, one pointer file.

1. **The anchor** - `<per-user local data>/EnJiinData` (Windows:
   `%LOCALAPPDATA%\EnJiinData`, macOS:
   `~/Library/Application Support/EnJiinData`, Linux:
   `$XDG_DATA_HOME/EnJiinData` or `~/.local/share/EnJiinData`). It holds
   only `bootstrap.json` and never moves. The folder name is
   deliberately different from the folder the installer owns
   (`EnJiin`), so no install, update or uninstall step walks into it.
2. **`bootstrap.json`** - the pointer file in the anchor naming the
   three roots below. It is schema-versioned, loaded atomically, and a
   corrupt or too-new pointer falls back to defaults (never bricks the
   app; the failure surfaces in diagnostics). Precedence per root:
   machine policy > environment variable > the pointer file > the
   OS-standard default.
3. **The state root** (default `<anchor>/state`) - mutable state the
   app owns: `settings.json`, logs, the managed PostgreSQL cluster,
   database backups, the cache. Secrets are not here: the external
   connection string goes only to the OS credential store.
4. **The components root** (default `<anchor>/components`) - the
   managed component store, one directory per component and version,
   with a health-checked marker per install. Downloaded binaries never
   run from the workspace or the state root.
5. **The workspace root** (default `<documents>/EnJiin`) - the user's
   game projects. The app treats it as user-authored data: it is never
   relocated automatically, relocated *into* (a component move there is
   refused), or cleaned up without the user asking.

Rules that hold across all of them:

- The installer's application folder is the only tree any installer
  step owns. Everything above survives install, update and uninstall.
- A relocation (Settings > Storage) copies and verifies before
  switching the pointer, and rolls back leaving the source untouched on
  any failure; nothing is ever moved in place or deleted to "fix" a
  location.
- The wizard's storage step validates each chosen root: absolute,
  writable (probed), outside the application folder, and with free
  space for what will land there (2 GB for the components root).
- A stateful component's data directory inside the state root is
  version-bound (ADR 0014); the roots above are location decisions and
  never carry version numbers in their paths.

## Alternatives considered

- *Everything under one user-chosen folder*: simple, but forces the
  database, the downloaded components and the user's projects to share
  one disk and one backup policy, and an uninstalled-app cleanup would
  threaten projects.
- *Registry/`defaults` keys instead of the pointer file*: opaque to
  users and support, and wrong for macOS/Linux.
- *Install-time relocation only*: the OS-standard defaults should not
  require a reinstall to leave a small disk; the pointer file makes
  relocation a first-class runtime operation.

## Consequences

- Support asks one question - "what is in
  `<local data>/EnJiinData/bootstrap.json`?" - and knows where
  everything lives.
- The e2e first-run scenarios install into a scratch anchor via the
  environment variables; CI never depends on a developer's real home
  directory.
- The storage table in Settings shows the three roots and their origin
  (policy, environment, user-chosen, default) so a surprising location
  is always explainable.
