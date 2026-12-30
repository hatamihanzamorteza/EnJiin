# ADR 0014: PostgreSQL major-version safety for the managed cluster

## Status

Accepted (2026-12-27). You can override it: a future build may move the
range to the next major after the upgrade flow proves itself on real
data.

## Context

A PostgreSQL data directory only opens with the major version that
created it. The managed cluster's `PG_VERSION` file is the on-disk truth
of that major. Before this decision, nothing compared the cluster's
major with the binaries resolution picked: discovery prefers the highest
version in range, a user-chosen directory or a machine-policy pin could
name any version, and a future catalog entry could introduce a newer
major. Any of those could hand a PostgreSQL 18 to a 17 cluster, whose
start then fails with a confusing "database files are incompatible
with server" error - or, worse, a fresh machine could initialize a
cluster with whatever appeared that day.

## Decision

Four rules, all enforced in code with tests:

1. **The cluster pins its major.** Every resolution and every download
   of the database component is bound to the cluster's `PG_VERSION`
   major, across all four origins (policy pin, user path, managed
   store, discovery). The pin is narrowed into the accepted version
   range before any origin is consulted, so no origin can disagree.
   When nothing of that major exists, the failure message explains the
   conflict and names the three ways out; a machine policy pinning
   another major is refused with an explanation, because data safety
   outranks the pin.
2. **The shipped manifest pins the major.** The requirements manifest
   declares `>=17.0 <18` for PostgreSQL (17 is what the catalog ships),
   and an open-ended range for a `service`-kind (stateful) requirement
   is a manifest error at build time - caught by parsing validation and
   by a test that loads the very embedded manifest the build ships.
3. **The provisioner is the hard gate.** Before anything touches the
   data directory, the provisioner runs `postgres --version` - the
   authoritative version of the binaries on disk, not a recorded label -
   and refuses, with a plain message naming the three options, when the
   binary major differs from the cluster's, when a brand-new cluster
   would leave the accepted range, or when the server binary cannot run
   at all (on Windows, the missing Visual C++ Redistributable behaves
   exactly like this). An existing data directory is never
   re-initialized and never deleted.
4. **Moving to a newer major is an explicit, reversible flow.**
   `EnJiin database upgrade-plan` prints the verified steps (stop, back
   up the whole data directory, initialize the new cluster, dump and
   restore, verify the table counts, swap by rename, keep the backup and
   the old data); `EnJiin database upgrade --confirm --target-dir <bin>`
   executes them. A failure at any step leaves the original cluster
   untouched. Data never moves to an older major - that is refused
   outright, and restoring from a backup is the answer.

The same decisions cover the prerequisite on Windows: the EDB binaries
are built with the MSVC v143 toolset and need the Visual C++ 2022 x64
Redistributable, so the framework-dependent installer declares
`vcredist143-x64` as a Velopack framework prerequisite (installed by
Setup when missing), and the wizard's Components page detects it
(registry key, then a load probe of `vcruntime140.dll` /
`vcruntime140_1.dll`) and names the official Microsoft download before
any download is offered.

## Alternatives considered

- *Trust the manifest range alone*: a user-chosen directory, a policy
  pin and an import can all bypass a range; the provisioner gate exists
  precisely because ranges cannot be the last line of defense.
- *pg_upgrade instead of dump/restore*: pg_upgrade is faster on large
  databases but needs both binaries' exact layouts to match and is far
  less predictable across packaging variants; dump/restore is
  universally correct and the backup is kept either way.
- *Automatic major upgrades on first launch*: rejected - the riskiest
  write the product can do must never happen silently.

## Consequences

- A newer PostgreSQL appearing on a machine (for example PostgreSQL 18
  via apt) can no longer break an existing 17 cluster: resolution
  ignores it while the cluster exists.
- A user whose cluster is 17 and who wants 18 runs one command and gets
  a reversible migration with a full backup, instead of a broken start.
- The real-postgres workflow proves the rules against real servers: the
  apt PostgreSQL 16 and 17 binaries on Linux run the upgrade flow end
  to end, and the EDB archive runs the full provisioner lifecycle on
  Windows (and under Rosetta on macOS).
- Until the signing key is rotated and the catalog moves to a newer
  major, every shipped build accepts 17 only; a build that wanted 18
  would need to change the range and its users would be walked through
  the upgrade flow.
