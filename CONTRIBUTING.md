# Contributing to EnJiin

Thank you for considering a contribution.

## Getting set up

1. Clone the repository.
2. Follow `docs/getting-started.md` - the short version:

```bash
docker compose up -d
dotnet ef database update --project src/GameStudio.Persistence --startup-project src/GameStudio.Api
dotnet test
```

Everything must pass locally before opening a pull request: builds are
warning-as-error, tests must be green, and the template validator
(`scripts/test.sh`) must report the template library as consistent.

## Ground rules

- Read `docs/architecture.md` and `docs/coding-standards.md` first.
  Dependency direction is enforced in review, not by tooling.
- Domain and SharedKernel stay free of framework references.
- Every behavior change ships with tests.
- Database changes go through EF migrations, never manual SQL against
  the development schema.
- Public APIs carry XML documentation.

## Workflow

1. Branch from `main`: `feature/<topic>` or `fix/<topic>`.
2. Keep commits focused and describe *why* in the body when the change
   is not self-evident.
3. Open a pull request with:
   - what changed and why,
   - how it was tested,
   - any follow-up work you deliberately left out.
4. Address review comments by adding commits - do not rewrite reviewed
   history unless asked.

## Reporting bugs

Open an issue with reproduction steps, expected and actual behavior,
and the log output. Security issues are **not** reported publicly - see
SECURITY.md.
