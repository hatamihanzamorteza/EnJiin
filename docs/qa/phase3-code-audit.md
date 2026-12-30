# Phase 3 code audit (P6)

Date: 2026-12-27. Scope: the whole `phase3/first-run-and-proof` branch
(tip at the audit commit). Method: automated sweeps over the source,
then a manual read of every finding; everything actionable was either
fixed in this phase or is listed with its reason for acceptance.

## Automated sweeps

- TODO/HACK/FIXME/XXX markers in `src/` and `tools/`: **none**.
- Empty catch blocks: **none** (every catch names what it absorbs in a
  comment).
- `Thread.Sleep` in production code: **none**.
- `async void` beyond Avalonia event handlers: **none** - the four
  occurrences are the framework-required ones (`OnFrameworkInitializationCompleted`,
  two clipboard click handlers routed through
  `ViewModelTasks.RunAndSurface` which catches everything, and the
  shared runner that surfaces exceptions into the view model's
  status line).
- Build with warnings as errors, format gate, vulnerable-package gate:
  **clean** (verified on every push of this phase).
- Secret scanning (gitleaks) over the branch: **clean** (in CI).

## Findings and what happened to them

1. **The catalog feed accepted any scheme** (HIGH, fixed): a catalog
   URL from the policy or `ENJIIN_COMPONENT_CATALOG_URL` could be
   plain HTTP to a remote host. Now HTTPS is required, with plain HTTP
   allowed only on the loopback interface (the e2e test feed);
   anything else is treated as no feed. Tests cover https, loopback,
   remote http, `file:`, `ftp:` and unparseable URLs.
2. **No anti-rollback for components** (HIGH, fixed): a stale or
   hostile-but-correctly-signed catalog could offer an older component
   version than the machine already holds. Reconciliation now refuses
   any download older than the newest recorded install, with the
   Settings page named as the explicit path for a real downgrade.
   Tests cover both the refusal and the normal forward update.
3. **The arm64 Mac could not provision at all** (HIGH, fixed earlier
   in P5; listed here because the audit re-confirmed it): the only
   macOS PostgreSQL binaries are x64 and the resolver refused to cross
   architectures. Fixed under ADR 0016 with the Rosetta prerequisite.
4. **The wizard's free-space guard has no test seam** (MEDIUM,
   accepted): the guard probes the real disk through the storage
   validator. The validator is a port with fakes in the UI tests, and
   the headless first-run tests exercise the real validator; the
   missing seam only costs coverage on one branch of an
   intentionally-real probe. Accepted.
5. **Coverage was unmeasured** (MEDIUM, fixed): the coverage ratchet
   (`scripts/coverage-ratchet.sh` + `scripts/coverage-floors.json`)
   now records line-coverage floors per assembly and fails below
   them. Baselines: Application 82.5%, Components 59.1%, Domain
   99.8%, Infrastructure 75.4%, Persistence 48.2%, Platform 7.2%,
   SharedKernel 93.3%, Contracts 0% (interfaces and DTOs only - the
   number is an artifact of measuring contracts as executable lines).
   `GameStudio.UI` and `GameStudio.Desktop` do not appear in the
   collector's reports; their logic is covered through the view-model
   tests, the desktop host tests and the e2e proofs.
6. **Headless Avalonia view harness** (LOW, attempted, not shipped):
   a runtime-XAML test harness (Avalonia.Headless.XUnit) was built
   but Avalonia 12's headless integration forces a second unit-test
   framework (xunit v3) into the solution and its compilation did not
   complete in the development environment. The shipped net for the
   views: compiled bindings fail the build, view-model tests, and the
   e2e proofs driving the real views on all three operating systems.
   Recorded in ADR 0017; revisit when the toolchain settles on one
   runner version.
7. **User-visible text is English only, undocumented** (LOW, fixed):
   ADR 0017 records the decision, the rules that keep a future
   localization a string-extraction pass, and why the CLI and logs
   stay English permanently.

## Supply-chain and workflow posture

- Feed source restriction and component anti-rollback joined the
  supply-chain document's three trust chains (see
  `docs/security/supply-chain.md`).
- Workflow actions are pinned to commit SHAs; permissions are
  least-privilege per job; the release publishes drafts first and
  verifies every asset from its final URLs before un-drafting.
- Known limitation, restated: on a private repository, GitHub Actions
  minutes are a real cost - the three-OS e2e proof on every push
  burns roughly an hour of quota (macOS bills 10x). The account ran
  out mid-phase (see the verification history); the repository is public
  now, the standard runners are free, and the final three-OS proof
  has been collected. If the repository ever goes private again,
  trimming the per-push burn (for example the macOS e2e on a
  schedule) is a decision for whoever owns the Actions spending.
