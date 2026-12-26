# ADR 0005: Conditional requirements and manifest-owned detection

Date: 2026-12-22
Status: accepted

## Context

Phase 2's first component implementation failed on three counts, all
found in review of the branch tip `f3c9c5c`:

1. **Every requirement was unconditional.** The embedded manifest
   declared PostgreSQL as required in every configuration, so even
   external-database mode (the docker compose developer workflow that
   worked on main) died at "Checking required components" before the
   database step ever ran.
2. **Detection rules lived only in the downloaded catalog.** Without a
   catalog - and there was no default catalog URL, and the embedded
   public key was a fail-closed placeholder - an installed PostgreSQL
   could never be discovered, so nothing could be reused and nothing
   could start.
3. **The failure dialog was a dead end.** It told users to "open
   Settings", but the process was exiting; Settings was unreachable.

The requirement itself knows when it applies and how to detect an
existing installation; those facts travel with the build, not with the
downloaded catalog.

## Decision

- `ComponentRequirement` gains a **condition** (`always` or
  `managed-database`). Reconciliation evaluates it against the selected
  database mode from settings; a requirement whose condition does not
  hold is skipped entirely - not resolved, not downloaded, catalog not
  even fetched. The manifest is schema version 2.
- **Detect rules and health checks move into the embedded manifest.**
  Each requirement carries per-OS probe rules (executable, arguments,
  version pattern, path candidates) and a health-check command. The
  catalog keeps its detect/health fields (the release catalog builder
  merges them in for operators to read) but reconciliation reads them
  from the manifest, so discovery, reuse and health verification work
  offline and before any catalog exists. The catalog's job is exactly
  what is downloaded: URLs, mirrors, hashes, sizes.
- The catalog is loaded **lazily**, only when something must actually be
  acquired.
- User-chosen component directories persist in the settings file
  (`ComponentPaths`), machine policy can set its own
  (`ComponentPaths` in policy.json, which outranks settings), and both
  flow into the component service.
- The failure dialog becomes a **recovery window**: switch the database
  mode, enter an external connection string (stored in the secret store)
  or point at an existing PostgreSQL directory, and rerun the startup
  pipeline. The pipeline reruns without re-acquiring the single-instance
  slot, the storage roots or the file log.

## Alternatives considered

- *Filter requirements in the startup step instead of the manifest* -
  rejected: the knowledge "PostgreSQL is only needed in managed mode"
  is a property of the dependency, and encoding it ad hoc in a step
  would drift from the manifest the catalog builder and the CLI also
  read.
- *A bundled baseline catalog instead of manifest detect rules* -
  deferred: it adds a second signed document and a signature check to
  the offline path for no additional information. Revisit when the
  catalog grows per-version detection differences (today the probe does
  not vary per version).

## Consequences

- External mode starts with zero components, zero network access and
  zero downloads: the catalog loader is never invoked.
- Discovery and reuse work on day one, before any release catalog
  exists: a PostgreSQL 16.4+ on the PATH (or a user-chosen directory) is
  found, validated and used.
- Managed mode with nothing found and no catalog is a recoverable
  state: the pipeline fails with a message naming the recovery options,
  and the recovery window lets the user act on all of them.
- The manifest schema changed (1 to 2). Manifests are embedded per
  build, never downloaded or shared, so no compatibility shim is
  needed; old builds simply keep their old manifest.
- Machine policy and settings grew new fields; both are additive and
  optional, so existing files keep working.
