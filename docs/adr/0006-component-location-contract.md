# ADR 0006: One component location contract for every origin

## Status

Accepted (Phase F, review findings F1-F3 on tip 70a71fb).

## Context

Review of the finished Phase C-fix code found that a discovered
PostgreSQL broke at the last startup step:

- The resolver returned the directory that contains the `postgres`
  executable (the bin folder) as "the component path", but
  `ManagedPostgresProvisioner` appended `bin` again, producing
  `.../bin/bin/initdb` and the error "does not contain a PostgreSQL bin
  directory". Reconciliation had reported the component as usable, so
  the failure surfaced one step late, after the user already believed
  the app was starting.
- The user-chosen directory contract contradicted the recovery window:
  the detector only looked for the executable directly inside the
  chosen folder, while the window's example hint
  (`C:\Program Files\PostgreSQL\17`) is an install root where the
  executable lives in `bin`.
- Windows discovery was blind: the manifest's Windows detect rule had an
  empty path-candidate list, and candidates supported no environment
  variables, wildcards or registry lookups. A standard PostgreSQL
  install on Windows lives under `Program Files\PostgreSQL\<major>\bin`
  and is not on PATH, so it was never found.

## Decision

1. **One location contract, every origin.** A resolved component carries
   an explicit `Root` (the install root: the directory you would version
   or remove as a unit) and `BinDirectory` (the directory containing the
   executables). The entry point is a file name inside `BinDirectory`.
   The contract is normalised per origin:

   | Origin | Root | BinDirectory |
   | --- | --- | --- |
   | Managed store | `<componentsRoot>/<id>/<version>` | root + the entry point's directory (`bin` for the shipped layout) |
   | Discovered (bin layout, e.g. `...\17\bin`) | parent of the bin directory | the probed executable's directory |
   | Discovered (flat layout, e.g. PATH) | the directory itself | the directory itself |
   | User-chosen (install root or bin dir) | derived from the probed executable, as above | the probed executable's directory |
   | Policy-pinned / offline-imported | as discovered or as stored | as discovered or as stored |

   Consumers (the managed database provisioner, health checks) never
   append `bin` again. At the application boundary the same contract is
   exposed as `ComponentLocation(Root, BinDirectory)`.

2. **The user-chosen directory accepts both shapes.** The detector probes
   `<dir>/<exe>` and `<dir>/bin/<exe>`; the first in-range hit wins,
   because a user-chosen directory is an explicit instruction and must
   not be overruled by a newer system installation. When nothing is
   found, the failure message lists exactly which paths were probed
   (F2).

3. **System discovery is platform-aware and best-wins.** Detect-rule
   path candidates are templates expanded behind an
   `IPathCandidateExpander`: plain paths, `%VAR%`/`${VAR}`/`$VAR`
   environment variables, `*`/`?` version-folder wildcards, and
   `registry:<component>` candidates answered by an `IRegistryLookup`.
   The Windows implementation reads the EDB PostgreSQL installer's
   registry records (`HKLM\SOFTWARE\PostgreSQL\Installations\*` with
   their `Base Directory` values, verified against installer error
   reports); the interface lives in the component library and the
   registry adapter in Infrastructure, so Components and Platform stay
   BCL-only. Linux candidates cover `/usr/lib/postgresql/*/bin`
   (Debian) and `/usr/pgsql-*/bin` (PGDG); macOS covers Postgres.app,
   Homebrew arm (`/opt/homebrew`) and Intel (`/usr/local`) layouts. All
   system candidates are probed and the **highest version inside the
   required range wins**; the note records which candidate was chosen
   and which others were found (F3). Only binaries are reused: EnJiin
   runs its own private cluster and never touches an installed
   PostgreSQL service or its data.

4. **A version probe is not proof of a complete installation.**
   Reconciliation now also runs the manifest health check
   (`bin/pg_ctl --version`) for resolved external components, resolved
   against Root first and BinDirectory second (each with the Windows
   extension fallback). A component that fails is reported unusable at
   reconciliation time, not one step later.

## Alternatives considered

- *Normalise discovery to the install root only*: rejected because the
  PATH layout has no meaningful install root, and Homebrew `opt`
  symlinks make "root" ambiguous.
- *Keep a single `Path` and document which layout each caller must
  expect*: rejected as the direct cause of the double-bin bug.
- *Put the Windows registry adapter in GameStudio.Platform*: the
  registry API compiles against the plain `net10.0` ref pack but
  resolves to a `Microsoft.Win32.Registry` assembly reference, which the
  BCL-only architecture rule for Platform forbids; Infrastructure is the
  correct home for the OS-specific adapter.

## Consequences

- `ResolvedComponent`, `DetectedComponent`, `IDatabaseProvisioner`
  consumers and the health-check resolution all changed shape; tests
  were updated and the F1 matrix (discovered on PATH, discovered in a
  candidate directory, user-chosen root, user-chosen bin, managed store)
  must keep passing on all three operating systems.
- The manifest schema stays at version 2: the path-candidate extension
  (variables, wildcards, `registry:`) is additive, and plain paths
  expand to themselves, so older manifests keep working.
- New components add their registry key mapping in
  `WindowsRegistryLookup.ComponentKeys` and their OS candidates in the
  manifest.
