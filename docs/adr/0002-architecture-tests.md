# ADR 0002: Two kinds of architecture tests

Date: 2026-12-21
Status: accepted

## Context

`docs/architecture.md` states the layering rules, but nothing failed
when someone added a project reference that broke them. Phase 2 adds two
new libraries (`GameStudio.Platform`, and later the component subsystem)
whose whole value depends on those rules holding, so they have to be
executable.

Two different kinds of rule are needed: "assembly A must not depend on
project B" (layer direction) and "assembly A must not depend on any
package matching these prefixes" (framework bans, BCL-only constraint).

## Decision

Use both available tools, each for the job it fits:

- **NetArchTest.Rules** for layer direction: the type-graph rules in
  `LayerDependencyTests` (a project's types must not have dependencies
  on the projects below it).
- **Plain reflection over compiled assembly references** for the rest,
  in `AssemblyReferenceRules`: framework-family bans in the inner rings,
  the base-class-library-only constraint on `GameStudio.Platform`, and a
  completeness check that every shipped assembly is anchored by a rule
  (so a new project cannot ship untested).

## Consequences

- The rule engine handles the direction checks, where its API is a good
  fit; nothing is written twice.
- Package-level bans had to be reflection anyway: NetArchTest checks
  type usage, and an unused package reference is exactly the silent
  regression to catch.
- One third-party test dependency (NetArchTest.Rules) enters the test
  stack only; production code gains nothing. The supply-chain surface
  that ships to users stays unchanged.
- New projects must be added to `AnchoredAssemblies` and to a rule;
  forgetting fails the build instead of shipping a layerless assembly.
