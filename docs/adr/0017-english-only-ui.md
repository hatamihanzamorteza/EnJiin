# ADR 0017: English-only user interface, and where the strings live

## Status

Accepted (2026-12-27). You can override it: a localization pass is a
product decision away, and this record names exactly what it costs.

## Context

Every user-visible string in EnJiin - the first-run wizard, the
Settings pages, the CLI, the update and provisioning messages - is
English, written in plain words directly in the view models and views.
The question keeps coming back: localize now, or write the decision
down? A half-done localization is worse than none: mixed languages on
one screen, translated strings that no longer match the log lines
support reads back to the user, and a false promise to speakers of the
target language.

## Decision

**Ship English only.** The product's own audience for this phase is
the developer community of the repository's owner; a language promise
is a support promise (the wizard's recovery guidance, the upgrade
flow's safety messages, the diagnostics text), and one language done
honestly beats five done partially.

Rules that keep the door open:

- All user-visible text stays in the view models and views - never in
  services or infrastructure - so a future localization pass is a
  string extraction problem, not a re-architecture. The existing
  tests, which assert on message wording, are the inventory.
- Every message is written in plain English a non-developer can act
  on ("This Mac is missing Rosetta 2, which the PostgreSQL component
  needs; run `softwareupdate --install-rosetta --agree-to-license`,
  then click Check again."), because plain English is also the
  cheapest thing to translate and the only thing worth translating.
- The CLI messages and the log lines stay in English permanently:
  support transcripts must be readable by the maintainers regardless
  of the UI language.
- When localization becomes a product decision, it arrives as its own
  phase: extract strings to resources, translate the Settings and
  wizard surfaces first, and add the locale to the e2e proof's clean
  machine.

## Alternatives considered

- *resx infrastructure now, translated later*: the extractor would
  touch every view model for zero user value, and untranslated keys
  ship "missing" text - worse than English.
- *Machine translation at runtime*: unacceptable for consent and
  data-safety wording; wrong translations of "delete" and "keep" are
  a real hazard.

## Consequences

- A localization phase later costs one string-extraction pass plus
  translation; nothing architectural blocks it.
- The headless view harness question (runtime XAML tests) was tried
  in this phase: Avalonia 12's headless xunit integration forces a
  second unit-test framework version into the solution and its build
  did not complete in the development environment. The shipped net
  for the views stays what it is: compiled bindings verified at
  build time, view-model coverage in the UI tests, and the e2e proofs
  driving the real views through install, update and first run on all
  three operating systems.
