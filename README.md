# EnJiin

**Design, organize and prepare large-scale video game projects before
development begins.**

EnJiin is a desktop application for the pre-production phase of game
development: it captures the structured definition of a game project,
generates a professional documentation skeleton, and maintains the
"game bible" - characters, relationships, world entries, assets and
mechanics - as plain markdown that stays readable with or without the
application.

This repository contains the commercial foundation: a clean-architecture
.NET backend, a cross-platform Avalonia client, and a template engine
that produces the workspace future development (including AI-assisted
workflows) will operate on.

```
┌─────────────────────────────────────────────────────────────┐
│  EnJiin                     Dashboard  Projects  Characters │
│                             World      Assets    Docs        │
├──────────┬──────────────────────────────────────────────────┤
│ Projects │  New Project                                     │
│          │  ┌──────────────────────────────────────────┐    │
│          │  │ Step 2 of 5 - Game scale                  │    │
│          │  │                                          │    │
│          │  │  ○ Small indie   1-4 people, months      │    │
│          │  │  ● Medium        small team, 1-2 years   │    │
│          │  │  ○ Large         full team, 2-4 years    │    │
│          │  │  ○ AAA           large studio, 4+ years  │    │
│          │  └──────────────────────────────────────────┘    │
└──────────┴──────────────────────────────────────────────────┘
```

## Install

**Windows x64** (primary, fully verified): download
`EnJiin-win-Setup.exe` from the [releases](https://github.com/hatamihanzamorteza/EnJiin/releases)
page and run it. The installer is one-click by design: it asks no
questions, installs per-user (no administrator rights) to
`%LocalAppData%\EnJiin`, creates the Desktop and Start Menu
shortcuts, shows the product splash while it works, and launches the
app. It bundles the prerequisites it may need - the .NET 10 x64 runtime
and the Visual C++ 2022 Redistributable - and installs each only when
missing. The first-run wizard (not the installer) asks the questions
that matter: where data lives and what may be downloaded.

Installer flags for scripts: `--silent` (no dialogs, no auto-launch),
`--installto <dir>`, `--verbose`, `--log <file>`. Locked-down
machines: the self-contained `EnJiin-win-sc-Setup.exe` needs nothing.
IT-managed machines: the per-machine MSI (`VELOPACK_INSTALLDIR`
overrides the install directory). Linux (AppImage) and macOS packages
are built and published but labelled **experimental** until verified on
real hardware.

### How the first run handles PostgreSQL

Every build carries a verified, signed list of the packages it can
download (the baseline catalog), so **a download is offered whenever
the machine has internet access** - it never depends on a GitHub
release being marked "latest" or on any website being reachable. On
first run the wizard's Components step (step 3 of 5) searches the
machine for an existing PostgreSQL the way an administrator would:
the registry, the `PGBIN`/`PGHOME`/`PGROOT` variables, the standard
Program Files and per-user folders, scoop/Chocolatey/winget locations,
other drives and the `PATH` - and shows every location it looked at
("Where I looked") plus every installation it found, with its version
and whether it fits (usable, too old, too new, wrong architecture). For
each requirement you can, in order: use what was found (one click),
point at a folder yourself (typed or picked, validated live while you
type), download a copy into a folder you choose (the exact size and
the free space are shown, nothing downloads before you tick the
checkbox), import an offline bundle, or - advanced - download from a
specific address with its SHA-256, verified before anything is
extracted. EnJiin never modifies an installation it did not create.

The same report is available from the command line on any PC:

```
EnJiin components scan [postgresql]
```

prints every searched location, every found installation with its fit,
and which catalog the build would use - the output to attach to a bug
report when a machine finds something unexpected.

On first run EnJiin provisions a private PostgreSQL cluster under its
own data directory. The app updates itself from the repository's
releases; data and downloaded components survive every update. Full
details: [docs/deployment.md](docs/deployment.md). Command line:
`EnJiin diagnose`, `EnJiin components list`. The eight-step install
check a human can run in two minutes:
[docs/qa/install-check.md](docs/qa/install-check.md).

> No release with installers has been published yet (Phase 2); until
> the release runbook is completed the releases page carries
> source tags only.

## Develop

Prerequisites: .NET SDK 10 (see `global.json`), Docker for the
development database.

```bash
git clone https://github.com/hatamihanzamorteza/EnJiin.git
cd EnJiin
docker compose up -d          # PostgreSQL for development
dotnet run --project src/GameStudio.Desktop
```

Tests: `dotnet test EnJiin.slnx` (all three OSes run in CI).
Architecture: [docs/architecture.md](docs/architecture.md).
Walkthrough: [docs/getting-started.md](docs/getting-started.md).
Release engineering: [docs/release-runbook.md](docs/release-runbook.md).
Release tooling is pinned in `.config/dotnet-tools.json`
(`dotnet tool restore`).

## What it does

- **Project wizard** - five steps from basic information (name,
  description, audience) through game scale, game type and technical
  choices (engine, platforms, multiplayer, performance target) to a
  generated project structure.
- **Structured game definition** - genre, scale, perspective, visual
  style, platforms, engine and complexity, stored in PostgreSQL and
  mirrored to a typed `project.json` manifest.
- **Game bible as markdown** - every project generates a
  `ProjectDocumentation/` tree (game, characters, locations, factions,
  items, quests, mechanics, programming, art, animation, audio,
  production) with structured placeholder documents. Markdown is the
  source of truth.
- **Characters** - identity, personality, history, appearance,
  abilities and gameplay role - one folder per character, generated on
  creation.
- **Directional relationships** - relationships are stored per
  direction: `A → B` and `B → A` are independent records with their own
  type, sentiment and perspective, because "my father abandoned me" and
  "my son hates me" are two different stories.
- **World, assets and documentation browsing** - locations, factions,
  items, quests, mechanics; asset briefs across six categories; a
  documentation tree with file preview and structure regeneration.
- **Template packs** - genre/scale packs (fantasy RPG, action, horror,
  strategy) select which documents a project starts with.
- **HTTP API** - the same application layer exposed under `/api/v1`
  with an OpenAPI document, ready for future web clients and team
  features.

## Architecture

Clean Architecture with DDD vocabulary - dependencies point inward:

| Layer | Projects |
| --- | --- |
| Presentation | `GameStudio.Api` (REST), `GameStudio.UI` + `GameStudio.Desktop` (Avalonia, MVVM) |
| Application | `GameStudio.Application` (use cases, commands, abstractions), `GameStudio.Contracts` (wire DTOs) |
| Infrastructure | `GameStudio.Infrastructure` (markdown template engine, workspace, file storage) |
| Persistence | `GameStudio.Persistence` (EF Core + Npgsql, repositories, unit of work, migrations) |
| Domain | `GameStudio.Domain` (aggregates, events, rules), `GameStudio.SharedKernel` (primitives) |

Full details: [docs/architecture.md](docs/architecture.md).

## Technology

- .NET 10, C# (nullable enabled, warnings as errors)
- Avalonia UI 12 with CommunityToolkit.Mvvm
- PostgreSQL with Entity Framework Core 10 (migrations, audit
  interception, soft delete)
- xUnit (252 tests across domain, application, infrastructure, UI)
- Central package management (`Directory.Packages.props`)

## Getting started

```bash
git clone https://github.com/hatamihanzamorteza/EnJiin.git
cd EnJiin
docker compose up -d

dotnet ef database update \
  --project src/GameStudio.Persistence \
  --startup-project src/GameStudio.Api

dotnet run --project src/GameStudio.Desktop   # run from the repo root
```

The full walkthrough (including API, tests and configuration):
[docs/getting-started.md](docs/getting-started.md).

## Repository layout

```
EnJiin/
├── src/
│   ├── GameStudio.Domain/            # aggregates, events, invariants
│   ├── GameStudio.Application/       # use cases and abstractions
│   ├── GameStudio.Infrastructure/    # template engine, workspace, files
│   ├── GameStudio.Persistence/       # EF Core, repositories, migrations
│   ├── GameStudio.Api/               # HTTP API (/api/v1)
│   ├── GameStudio.UI/                # Avalonia views + view models
│   ├── GameStudio.Desktop/           # desktop host (composition root)
│   ├── GameStudio.Contracts/         # public wire contracts
│   └── GameStudio.SharedKernel/      # entity, Result, guards
├── tests/                            # domain, application, infrastructure, UI
├── docs/                             # architecture, database, templates, ...
├── templates/                        # template packs + markdown templates
├── database/                         # container init scripts
├── generated_projects/               # output workspaces (git-ignored)
├── scripts/                          # dev bootstrap, reset, test
└── tools/                            # template validator CLI
```

## Generated workspace

```
generated_projects/<project-slug>/
├── README.md                         # project overview
├── project.json                      # typed manifest (schemaVersion)
├── ProjectDocumentation/
│   ├── game/                         # architecture, gameplay rules, ...
│   ├── characters/<slug>/            # identity, personality, history, ...
│   ├── relationships/                # <a>_to_<b>.md, one per direction
│   ├── locations/  factions/  items/
│   ├── quests/  mechanics/
│   ├── programming/  art/  animation/  audio/  production/
└── Assets/
    ├── Characters/  Environments/  Weapons/
    └── Vehicles/  Creatures/  UI/
```

## Roadmap

The current release builds the foundation. Planned, in order:

1. **World depth** - richer editing for locations, factions, quests;
   cross-linking between documents.
2. **Team collaboration** - users, permissions and project sharing on
   top of the existing API.
3. **Version history** - change tracking for project definitions and
   documents.
4. **Knowledge index and retrieval** - indexing the markdown corpus
   (see [docs/future_ai_architecture.md](docs/future_ai_architecture.md)).
5. **AI assistants and agents** - documentation completion, consistency
   review and generation workflows operating on the indexed project.
6. **Development tool integration** - exporting prepared projects into
   development pipelines.

No AI functionality ships in the current release; the design keeps the
seams those features will plug into.

## Documentation

- [Architecture](docs/architecture.md)
- [Getting started](docs/getting-started.md)
- [Database](docs/database.md)
- [Templates](docs/templates.md) and [templates/README.md](templates/README.md)
- [Future AI architecture](docs/future_ai_architecture.md)
- [Coding standards](docs/coding-standards.md)
- [Contributing](CONTRIBUTING.md) | [Security](SECURITY.md)

## License

Proprietary - all rights reserved. See [LICENSE](LICENSE). Commercial
licensing is planned; contact via GitHub.
