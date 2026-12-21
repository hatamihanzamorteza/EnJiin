# ADR 0004: Two database modes, managed by default

Date: 2026-12-21
Status: accepted

## Context

Phase 1 required a Docker container with a PostgreSQL server before the
application did anything. For an installed product that is
unacceptable: most users have no PostgreSQL and should not need one.
The brief leaves two options - always manage a local instance, or also
offer an embedded database such as SQLite - and asks for a decision.

## Decision

Two modes, with the managed local instance as the default:

- **Managed (mode A, default).** A private PostgreSQL cluster under the
  state root (`database/cluster`), created by `initdb` on first use,
  listening on `127.0.0.1` only, on a random free port, with
  SCRAM-SHA-256 authentication and random passwords stored in the
  secret store. Started and stopped by the application with `pg_ctl`;
  the system service, if any, is never touched. The binaries come from
  the component subsystem (managed store or system discovery), so an
  existing PostgreSQL 16.4+ install is reused instead of downloaded.
- **External (mode B).** The user supplies a connection string; it is
  validated at startup and stored in the secret store, never in
  plain-text settings.

SQLite is rejected for now: the data model relies on PostgreSQL
features (arrays, JSON operations, concurrent writers under
`SerializableSnapshot` isolation) and the project is single-product;
carrying a second provider doubles the persistence test surface for
zero user value today. If a genuinely portable "no server at all"
edition is ever needed, this decision gets revisited.

## Consequences

- First-run users get a working database with zero setup: the component
  reconciliation installs PostgreSQL when no compatible one exists, and
  the provisioner creates and starts the cluster.
- Passwords never appear in settings files or process argument lists:
  `initdb` reads them from a deleted temp file, `psql` reads `PGPASSWORD`
  from the child environment, and role creation runs from a temp script
  file that is deleted after use.
- The cluster directory is version-pinned under the state root, so
  moving the state root moves the database with it.
- Stale clusters survive crashes: `pg_ctl` recovery runs on the next
  start; a cluster directory without `PG_VERSION` is reinitialized.
- External mode stays first-class for teams with their own server; mode
  A never claims a fixed port, so the two never collide.
