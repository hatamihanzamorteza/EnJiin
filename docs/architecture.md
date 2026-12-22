# Architecture

EnJiin is a desktop-first application for designing, organizing and preparing
large-scale video game projects before development begins. It produces a
structured project definition, a markdown "game bible" and a generated
workspace that later AI-assisted workflows will operate on.

This document describes the system's layering, its core patterns and the
rules every change must follow.

## Layering

The solution follows Clean Architecture with Domain-Driven Design vocabulary.
Dependencies point inward only:

```
                ┌─────────────────────────────┐
                │        GameStudio.Api       │   HTTP surface (v1)
                │      GameStudio.Desktop     │   Avalonia host
                │        GameStudio.UI        │   Views + ViewModels
                └──────────────┬──────────────┘
                               │
                ┌──────────────▼──────────────┐
                │   GameStudio.Application    │   Use cases, abstractions
                └──────────────┬──────────────┘
                               │
        ┌──────────────────────┼──────────────────────┐
        │                      │                      │
┌───────▼────────┐   ┌─────────▼──────────┐   ┌───────▼────────┐
│ Infrastructure │   │    Persistence     │   │   Contracts    │
│ files, engine  │   │  EF Core, repos    │   │  public DTOs   │
└───────┬────────┘   └─────────┬──────────┘   └───────┬────────┘
        │                      │                      │
        └──────────────┬───────┴──────────────────────┘
                       │
          ┌────────────▼────────────┐
          │    GameStudio.Domain    │   Aggregates, events, rules
          └────────────┬────────────┘
                       │
          ┌────────────▼─────────────┐
          │ GameStudio.SharedKernel  │   Entity, Result, guards
          └──────────────────────────┘
```

Rules:

- **Domain** and **SharedKernel** reference nothing. They contain no EF, no
  IO, no Avalonia, no ASP.NET types.
- **Application** references Domain and SharedKernel only. It defines the
  abstractions (`IGameProjectRepository`, `IUnitOfWork`,
  `IDocumentationGenerator`, ...) that outer layers implement.
- **Infrastructure** (file system, markdown template engine) and
  **Persistence** (EF Core + Npgsql) implement Application abstractions.
- **Api** and **Desktop** are composition roots; they wire everything through
  dependency injection and host the same application layer.
- **Contracts** holds the wire-format DTOs consumed by the API and external
  clients, independent from internal domain types.

## Project map

| Project | Purpose |
| --- | --- |
| `GameStudio.SharedKernel` | `Entity`, `AggregateRoot`, `IDomainEvent`, guard clauses, `Result`/`Error`, `IClock`, `ISoftDeletable`, `IAuditableEntity` |
| `GameStudio.Domain` | Aggregates: `GameProject`, `Character`, `CharacterRelationship`, `WorldEntry`, `GameAsset`, `DocumentationEntry`; enums; domain events; `DomainException` |
| `GameStudio.Contracts` | API request/response records for projects, characters, relationships, world entries, assets and documentation |
| `GameStudio.Application` | Services (`IProjectManagementService`, `ICharacterManagementService`, `IWorldService`, `IAssetManagementService`, `IDocumentationService`), commands, repository + generator abstractions, DTOs, validation |
| `GameStudio.Infrastructure` | `DocumentationGenerator` (workspace + markdown), `TemplateProvider` (packs), `TemplateRenderer` (token replacement), `LocalFileStorage`, `SystemClock`, options + DI |
| `GameStudio.Persistence` | `GameStudioDbContext`, entity configurations, `SaveChanges` audit interceptor, soft-delete query filters, repositories, `UnitOfWork`, design-time factory, migrations |
| `GameStudio.Api` | Minimal-API endpoints under `/api/v1`, ProblemDetails error mapping, OpenAPI, health check |
| `GameStudio.UI` | Avalonia views, view models, dialogs, navigation, wizard, converters, theme |
| `GameStudio.Desktop` | Process entry point, generic host, DI composition root |
| `tools/GameStudio.TemplateValidator` | CLI validator for the `templates/` directory |

## Domain model

Aggregates and their invariants:

- **`GameProject`** — name, slug (unique, kebab-case, workspace folder name),
  description, genre, scale, engine, camera perspective, multiplayer mode,
  visual style, development complexity, target audience, target performance,
  target platforms, audit + soft delete. Raises `GameProjectCreatedDomainEvent`.
- **`Character`** — belongs to a project; name, slug, `IsPlayableCharacter`,
  optional age, role, summary. Rich data lives in generated markdown, not in
  columns. Raises `CharacterCreatedDomainEvent`.
- **`CharacterRelationship`** — strictly directional. A row describes how the
  **source** character relates to the **target** (`A → B`). The reverse
  perspective is a separate, independent relationship (`B → A`) with its own
  type, sentiment and perspective text. Source and target cannot be equal.
- **`WorldEntry`** — locations, factions, items, quests and mechanics share a
  shape (kind, name, slug, summary) and are distinguished by `WorldEntryKind`.
- **`GameAsset`** — production asset with category (characters, environments,
  weapons, vehicles, creatures, UI), status, description, requirements,
  notes and references.
- **`DocumentationEntry`** — registry of every generated file (relative path
  + area) so the workspace can be indexed later.

Enums live in `GameStudio.Domain/Enums` and are stored as strings in the
database: `GameScale`, `GameGenre`, `GameEngine`, `Platform`, `VisualStyle`,
`CameraPerspective`, `MultiplayerMode`, `DevelopmentComplexity`,
`CharacterRole`, `RelationshipType`, `RelationshipSentiment`,
`WorldEntryKind`, `AssetCategory`, `AssetStatus`, `DocumentationArea`.

## Application layer

Services are small and single-purpose. Each use case takes a command record,
validates it, works through repositories, calls `IDocumentationGenerator` for
markdown generation and returns `Result<T>` — failures carry `Error` entries
with stable codes (`Project.NameRequired`, `Character.SlugTaken`, ...) rather
than exceptions. Domain invariants throw `DomainException`; the API maps that
to HTTP 400/409 and the UI presents the message.

Commands mirror the five-step creation wizard:

```
CreateProjectCommand
  Name, Description, Genre, Scale, Engine, Perspective,
  Multiplayer, Complexity, VisualStyle, TargetAudience,
  TargetPerformance, TargetPlatforms
```

## Generated workspace

Markdown is the source of truth. A project with slug `my-game` generates:

```
generated_projects/
└── my-game/
    ├── README.md
    ├── project.json                    # structured manifest (future indexing)
    ├── ProjectDocumentation/
    │   ├── game/                       # overview, architecture, gameplay rules...
    │   ├── characters/
    │   │   └── <character-slug>/       # identity, personality, history,
    │   │                               # appearance, abilities, gameplay_role
    │   ├── relationships/              # <a>_to_<b>.md (one per direction)
    │   ├── locations/ factions/ items/ quests/ mechanics/
    │   ├── programming/ art/ animation/ audio/ production/
    │   └── ...
    └── Assets/
        ├── Characters/ Environments/ Weapons/
        ├── Vehicles/ Creatures/ UI/
        └── ...
```

Template packs in `templates/packs/*.json` match a genre/scale selection and
list the files to render from `templates/markdown/*.md`. The `base` pack is
the wildcard fallback. See `docs/templates.md`.

## Installation, updates and components (Phase 2)

Two subsystems were added on top of the layers above; both sit behind
application ports so the frameworks stay replaceable:

- **Self-update** — `IUpdateService` (Application) with the
  `UpdateCoordinator` (policy precedence, check interval, quiet
  backoff, minimum supported version); the Velopack adapter lives in
  Infrastructure, and an architecture test keeps Velopack out of every
  other assembly. Feed: GitHub Releases of this repository, channels
  per OS and variant (ADR 0009). Installers: Velopack
  (`VelopackApp.Build().Run()` is the first statement of `Main`), with
  the runtime strategy per platform in ADR 0008.
- **Component provisioning** — the requirements manifest (embedded),
  the signed catalog (Ed25519, ADR 0003), the managed store, the
  acquirer (resumable, hash-verified, atomic installs) and resolution
  with the location contract of ADR 0006 (install root + bin
  directory). Machine policy outranks user paths; discovery reads
  environment variables, wildcards and the Windows registry behind
  `IPathCandidateExpander`/`IRegistryLookup`.

The same executable hosts a CLI (`components`, `diagnose`) that reuses
the production services headlessly.

## Cross-cutting concerns

- **Dependency injection** — every layer ships `Add<Layer>()` extension
  methods; the hosts compose them.
- **Configuration** — `ConnectionStrings:GameStudio` (PostgreSQL),
  `Workspace:RootPath` (default `generated_projects`), `Templates:RootPath`
  (default `templates`).
- **Audit** — a `SaveChangesInterceptor` sets `CreatedUtc/ModifiedUtc` and
  the acting user from `ICurrentUserContext`.
- **Soft delete** — entities implement `ISoftDeletable`; global query
  filters exclude deleted rows; `ArchiveAsync` use cases set the flag.
- **Async** — all IO is async; every public async API accepts a
  `CancellationToken`.
- **Logging** — `Microsoft.Extensions.Logging` abstractions only; no static
  loggers.

## Future AI compatibility

The current system deliberately stops at the foundation. The extension
seams — markdown as source of truth, the `project.json` manifest,
`DocumentationEntry` registry, versioned contracts and the layer boundaries —
are described in `docs/future_ai_architecture.md`. Nothing in this codebase
calls an AI service.
