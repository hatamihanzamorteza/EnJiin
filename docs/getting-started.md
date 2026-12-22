# Getting started

## Prerequisites

- .NET 10 SDK
- Docker (for the PostgreSQL database) or a reachable PostgreSQL 16+ instance
- Git

## 1. Clone and restore

```bash
git clone https://github.com/hatamihanzamorteza/EnJiin.git
cd EnJiin
dotnet restore
```

## 2. Start the database

```bash
docker compose up -d
```

This starts PostgreSQL on `localhost:5432` with database `gamestudio`,
user `gamestudio`, password `gamestudio` (development defaults - see
`docker-compose.yml`).

## 3. Create the database schema

```bash
dotnet tool install --global dotnet-ef    # once
dotnet ef database update \
  --project src/GameStudio.Persistence \
  --startup-project src/GameStudio.Api
```

Alternatively, run the desktop client once with *Apply migrations on
startup* enabled in Settings.

## 4. Run the desktop client

Run from the repository root so the `templates/` and
`generated_projects/` folders resolve:

```bash
dotnet run --project src/GameStudio.Desktop
```

Create a project through the wizard; the generated workspace appears
under `generated_projects/<project-slug>/`.

## 5. Run the API (optional)

```bash
dotnet run --project src/GameStudio.Api
```

- Health: `GET /health`
- OpenAPI document: `GET /openapi/v1.json`
- Endpoints live under `/api/v1`

## 6. Run the tests

```bash
dotnet test
```

The suite (domain, application, infrastructure, UI) runs without a
database: persistence tests use in-memory SQLite and file tests use
temp directories.

## Configuration

| Setting | Where | Default |
| --- | --- | --- |
| `ConnectionStrings:GameStudio` | appsettings / env `GAMESTUDIO_CONNECTION_STRING` / Settings page | `Host=localhost;Port=5432;Database=gamestudio;Username=gamestudio;Password=gamestudio` |
| `Workspace:RootPath` | appsettings / Settings page | `generated_projects` |
| `Templates:RootPath` | appsettings | `templates` |

The desktop client persists user settings at
`~/.config/EnJiin/settings.json` (per platform application data) and
applies them on top of `appsettings.json`.

## Troubleshooting

- **"Connection string 'GameStudio' is not configured"** - the host
  could not find the connection string; pass
  `GAMESTUDIO_CONNECTION_STRING` or fix `appsettings.json`.
- **Generated files are missing** - the working directory must be the
  repository root (relative `templates`/`generated_projects` paths).
- **Template errors on project creation** - run the validator:
  `dotnet run --project tools/GameStudio.TemplateValidator -- templates`.

## Phase 2 additions (developer view)

The docker compose path above still works unchanged - external
database mode needs zero components. The desktop client gained the
managed database mode (a private PostgreSQL cluster under the state
root - nothing is installed system-wide), self-update (off in
development runs by design: an uninstalled app never checks the feed)
and the component CLI:

```bash
dotnet run --project src/GameStudio.Desktop -- diagnose
dotnet run --project src/GameStudio.Desktop -- components list
```

Release engineering (packing, catalog, dry runs) is documented in
`docs/release-runbook.md`; pinned tooling restores with
`dotnet tool restore`.
