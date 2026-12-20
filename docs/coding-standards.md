# Coding standards

These rules keep the codebase consistent as the team and the product grow.
Reviews enforce them; the build enforces most of them
(`TreatWarningsAsErrors`, nullable reference types, .editorconfig).

## C# conventions

- One public type per file; file name matches the type name.
- File-scoped namespaces; 4-space indentation; LF line endings.
- `sealed` by default; inherit only when the design calls for it.
- `internal` by default for helpers; public only on the layer's contract.
- Fields are `_camelCase`; constants are `PascalCase`; locals and parameters
  are `camelCase`.
- Expression-bodied members only for trivial one-liners.
- XML documentation on public domain, application and infrastructure APIs.
- Target framework and package versions come from `Directory.Build.props`
  and `Directory.Packages.props` — never hard-code versions in projects.

## Async

- Async methods end in `Async` and return `Task`/`Task<T>`.
- Every public async API accepts a `CancellationToken` and passes it down.
- No `.Result`, `.Wait()` or `async void` (event handlers being the only
  sanctioned exception in the UI layer).
- Do not fire-and-forget tasks; compose them.

## Errors

- Domain invariants throw `DomainException`.
- Application use cases return `Result` / `Result<T>` with stable error
  codes. Never throw for expected validation failures.
- The API maps `DomainException` → 400, not-found → 404, everything
  unexpected → 500 with ProblemDetails.
- The UI never crashes on a failed use case; it surfaces the message.

## Domain rules

- Entities are created through `Create` factory methods and mutated through
  intention-revealing methods. No public setters.
- State changes raise domain events via `RaiseDomainEvent`.
- Repositories return aggregates; they never expose `IQueryable`.
- Persistence concerns (foreign keys, table mapping) never leak into Domain.

## View models

- `CommunityToolkit.Mvvm` source generators (`[ObservableProperty]`,
  `[RelayCommand]`); no hand-written `INotifyPropertyChanged`.
- View models depend on application services only — never on
  Infrastructure, Persistence or EF types.
- View models are testable with fakes; views contain no logic beyond
  presentation converters.
- Async commands set an `IsBusy` flag and disable the triggering control.

## Testing

- xUnit; test method names follow `Method_Scenario_ExpectedResult`.
- Domain tests cover invariants and events; Application tests use in-memory
  fakes for repositories and the documentation generator; Infrastructure
  tests exercise the real file system in a temp directory; UI tests drive
  view models directly.
- Tests never depend on a database or on network access.

## Git

- Branches: `feature/<topic>`, `fix/<topic>`.
- Commits: imperative subject line, wrapped body when the change needs
  explanation. No commits straight to `main` for features (the initial
  scaffold and docs are the exception).
