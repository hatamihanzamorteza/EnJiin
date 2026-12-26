# ADR 0012: The unattended first run drives the wizard's view models

Date: 2026-12-26
Status: accepted

## Context

The first-run wizard (P2, requirement R3) collects explicit consent for
every storage location and every component download before anything is
written or fetched. A first run therefore needs a user - but two real
situations cannot show windows:

- **Automation.** The end-to-end proof must exercise the first-run flow
  on machines without a display (the Linux and macOS runners, and any
  scripted Windows setup). The GUI path cannot run there.
- **Unattended deployment.** An administrator installing EnJiin on
  many machines wants the default locations, the managed component and
  the managed database provisioned without answering the same five
  questions each time.

Before this decision, `--first-run --accept-defaults` meant "open the
GUI but write the default settings without asking" - which quietly
contradicted the consent promise the wizard exists to keep, and still
needed a display.

## Decision

`--first-run --accept-defaults` is the documented explicit consent of
an unattended run: the process never starts the GUI, the wizard's own
view models are driven programmatically with the defaults (locations
validated and applied, the command line's consent given to every
download the catalog offers, the choices persisted through the same
bootstrap pointer, settings file and secret store the interactive
wizard uses), the tail of the startup pipeline runs (components,
database, migrations), and the process exits with a stable code:

- `0` - the machine is set up, or was already set up (a no-op that
  downloads nothing),
- `1` - the setup failed (invalid storage, a component that cannot be
  downloaded, a failed database or migration); the message says so in
  one line and points at the interactive wizard.

A first run with any other invocation (no flags, or `--offline`) always
shows the wizard; the GUI never silently applies defaults.

The flag is a run modifier of the same executable (ADR 0011's surface),
not a separate tool: it must exercise exactly the code an interactive
first run runs, or the automation proves a different program.

## Alternatives considered

- **Keep the old semantics (GUI with silent defaults) and add a CI-only
  entry point.** Rejected: test-aware product code is a standing
  exclusion, and the silent-defaults behavior contradicts the consent
  promise.
- **A dedicated provisioner command (`EnJiin provision`) next to the
  wizard.** Rejected: two first-run flows would drift apart; the view
  models, the persistence and the pipeline are shared precisely so
  they cannot.
- **Answering the wizard over stdin.** Rejected: a prompt protocol is
  a second UI to test and document, for no benefit over the explicit
  flag.

## Consequences

- Scripts and CI provision a machine end to end with one command; the
  e2e first-run scenario asserts what lands on disk on all three
  operating systems.
- The interactive first run and the unattended one share every layer:
  the wizard's view models (`FirstRunWizardViewModel` and its steps),
  `DatabaseChoicePersister`, the bootstrap pointer and the startup
  pipeline steps. A behaviour change for one changes the other.
- A user who ran the flag expecting a window now gets a provisioned
  machine and an exit code instead; `docs/deployment.md` documents the
  behaviour and the exit codes.
- If the defaults cannot be applied (an unavailable component, an
  unwritable location), the run fails instead of asking - by design,
  since nobody is there to answer.
