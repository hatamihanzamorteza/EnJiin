# Phase 2 Baseline Audit

Date: 2026-12-21 · Baseline commit: `8862251` (branch `main`)

This document records what was actually verified on the baseline before any
Phase 2 work started, and the corrections to the audit brief that the code
required. It is the entry point of the Phase 2 engineering log; each phase
that follows ends with its own build and test evidence.

## Commands run and results

All commands were run on Linux x64 with .NET SDK 10.0.405
(the version pinned by `global.json`).

| Command | Result |
| --- | --- |
| `dotnet restore EnJiin.slnx` | Restored all 13 projects; no errors. |
| `dotnet build EnJiin.slnx -c Release` | Build succeeded, **0 warnings, 0 errors**. |
| `dotnet test EnJiin.slnx -c Release` | **252/252 tests passed**, 0 failed, 0 skipped. |
| `dotnet format EnJiin.slnx --verify-no-changes` | Two violations found (one whitespace in a test file, one file encoding in the migration file); fixed before CI was introduced. |

Test distribution at the baseline:

| Suite | Tests |
| --- | --- |
| `GameStudio.Domain.Tests` | 170 |
| `GameStudio.Application.Tests` | 39 |
| `GameStudio.Infrastructure.Tests` | 28 |
| `GameStudio.UI.Tests` | 15 |
| **Total** | **252** |

## Corrections to the audit brief

The brief said "about 205 test methods (README says 252)". The verified number
is **252**, so the README is correct and the "about 205" figure is wrong.
No other corrections were required: the layer references, central package
management, warnings-as-errors, the `InitialCreate` migration, the
docker-compose PostgreSQL 17 setup and the template validator tool all exist
as described.

The brief's six blockers (no installer, current-directory-relative paths,
shipped default credentials, fire-and-forget migrations behind a toggle,
console-only logging, ad-hoc startup) were all confirmed in the code:

- `src/GameStudio.Desktop/appsettings.json` ships
  `Username=gamestudio;Password=gamestudio`.
- `AppSettings.Default` sets `ApplyMigrationsOnStartup` to `false`, and
  `App.OnFrameworkInitializationCompleted` starts migrations fire-and-forget
  (`_ = RunStartupMigrationsAsync(...)`).
- `WorkspaceOptions.RootPath` and `TemplateOptions.RootPath` default to
  relative paths (`generated_projects`, `templates`) resolved against the
  process working directory.
- `templates/` is not copied to the build output; the README compensates by
  telling the user to run from the repository root.
- The connection string (which contains the password) round-trips through
  `settings.json` in plain text.

## Non-goals inherited from Phase 1

No AI, RAG, embeddings, vector stores, agents or LLM calls. `GameStudio.Api`
builds but is not part of the desktop installer. The `GameStudio.*` assembly
and namespace names are frozen.

## Phase 2 acceptance gates

Every delivery phase (A through E) must end with:

1. `dotnet build EnJiin.slnx -c Release` — 0 warnings, 0 errors.
2. `dotnet test EnJiin.slnx -c Release` — all tests green.
3. `dotnet format EnJiin.slnx --verify-no-changes` — clean.
4. A conventional commit on `phase2/installable-app`.

The same three commands run in CI on every pull request and push.
