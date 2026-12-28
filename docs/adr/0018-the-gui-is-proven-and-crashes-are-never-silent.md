# ADR 0018: The GUI is proven, and crashes can no longer be silent

## Status

Accepted (2026-12-28). You can override it: every rule below is a
engineering decision with a named cost, and the section at the end
lists the ones you may want to overrule.

## Context

The nightly `0.1.1-nightly.6` (built from `12cb4a1`) installed
instantly and silently did nothing: the process died in
`StartupSplashWindow`'s constructor with an unhandled
`NullReferenceException` before any window existed - no splash, no
log, no crash file, no exit code. The cause was a hand-written
`private void InitializeComponent()` that only called
`AvaloniaXamlLoader.Load(this)`: it wins overload resolution over the
XAML compiler's generated method, and the generated one is what
assigns the named-control fields, so `VersionText.Text` dereferenced
null. The same pattern sat in `StartupFailureWindow` and
`MainWindow`.

Three failures stacked into one shipped defect:

1. **The code pattern was wrong in three files** and review missed it.
2. **Nothing caught it at runtime**: `App.OnFrameworkInitializationCompleted`
   is `async void`, and the app had no `AppDomain.UnhandledException`,
   no `TaskScheduler.UnobservedTaskException`, no `Dispatcher`
   handler - an exception escaped into process death with no trace.
3. **Nothing caught it in the pipeline**: the whole test suite, the
   release dry runs and the nightly publish were green, because none
   of them constructed a real window or launched the packed product.
   ADR 0017 had even recorded a headless-XAML attempt that was
   abandoned when the integration "did not complete in the
   development environment".

## Decision

Four layers, each with its own guard:

1. **The generated `InitializeComponent` owns the windows.** The
   hand-written methods are deleted. `XamlCodegenGuardTests` fails the
   build on any future `void InitializeComponent(` declaration under
   `src/`.
2. **A crash is always visible.** `CrashReporter` (GameStudio.Platform,
   BCL only) writes a redacted report (the existing `SecretRedactor`;
   no user or machine name) to the first usable directory of a
   fallback chain - `ENJIIN_STATE_ROOT`, the OS-standard state
   anchor, then temp - and shows a native message box
   (`MessageBoxW`, `osascript`, `zenity`/`kdialog`, stderr last).
   `Program.Main` installs the three global handlers before anything
   else runs; a crashed run exits with code 70 (`EX_SOFTWARE`),
   which no healthy path uses. `App`'s startup becomes a thin async
   shell: one try/catch around the whole flow whose catch writes the
   report first and then shows the `StartupFailureWindow` - and if
   even that window cannot be built, the reporter's native box has
   already spoken.
3. **The GUI is proven headlessly on every `dotnet test`.** The
   desktop tests run on xunit.v3 (what Avalonia 12's
   `Avalonia.Headless.XUnit` integrates with; the earlier attempt
   failed here, which superseded the ADR 0017 note) and boot the real
   `App` - Fluent theme, view locator - on the headless platform.
   Every `Window` and `UserControl` of both UI assemblies is
   constructed by reflection (plus the explicit wizard entry, built
   the way `App` builds it), named fields are asserted non-null,
   every window carries the product icon, and the splash, failure
   window and wizard welcome render to non-blank bitmaps.
4. **The packed app is proven before anything ships.** The
   `scripts/smoke/` scripts install the real installer and start the
   installed app on a real desktop session (ubuntu: xvfb + openbox;
   windows: the runner's interactive desktop with a UI Automation
   fallback for a black screen; macOS: scheduled, experimental), then
   assert: a top-level window with the product title within 30 s, the
   first-run wizard on a clean profile, alive after 15 s, no crash
   report, a screenshot artifact, and a graceful close with exit 0.
   Every pull request runs the ubuntu and windows smoke jobs; the
   nightly and release publish jobs wait for them, so a channel can
   no longer publish an app that cannot start.

## Alternatives considered

- *Only fix the constructor*: the crash would come back with the next
  wrong line; the safety net and the proofs are the actual fix.
- *A global exception handler that swallows and continues*: hides
  defects from the user and from support; we write the report, tell
  the user, and exit with a distinct code instead.
- *Keep runtime-XAML-load windows as they were*: compiled XAML is
  faster and is the only path that assigns named fields; the
  hand-written loader was the bug.

## Consequences

- The test-the-test run (reintroduce the old splash constructor on a
  `test/**` branch, watch ci go red) is the recurring proof that the
  proofs still bite.
- `tests/GameStudio.Desktop.Tests` carries xunit.v3 while the rest of
  the suite stays on xunit 2.x: both run under `dotnet test` via the
  unified `xunit.runner.visualstudio` 4.x; a solution-wide migration
  is possible later but touches every test project.
- The smoke jobs add roughly ten minutes per pull request on two
  runners - public-repository Actions minutes are free, and the
  alternative shipped a dead nightly.
- The unobserved-task-exception handler records the report but keeps
  the session alive (overridable below).

## Decisions you can override

- **Exit code 70 for crashes.** Any distinct non-zero code works; 70
  is the BSD `EX_SOFTWARE` convention. Keep it distinct from 0
  (healthy) and 1 (first-run/CLI failure, ADR 0012).
- **Unobserved background-task exceptions do not kill the app.** The
  report is written and the task marked observed; killing a healthy
  GUI session from a finalizer thread would trade a logged defect for
  user-visible data loss. If you prefer fail-fast, remove the
  `SetObserved()` call.
- **Crash reports keep full file paths** (state root, report path) but
  redact secrets. Paths are how support locates the log folder; if
  privacy needs more, trim them in `CrashReport.From`.
- **macOS smoke is scheduled experimental.** Once it has run green
  repeatedly, add it to the per-pull-request matrix like ubuntu and
  windows.
