# Database

PostgreSQL via EF Core. The schema is owned by the Persistence layer
(`src/GameStudio.Persistence`) and changed only through migrations.

## Layout

| Table | Aggregate | Notes |
| --- | --- | --- |
| `game_projects` | `GameProject` | unique index on `slug`; platforms stored as JSON; soft delete |
| `characters` | `Character` | unique index on (`project_id`, `slug`); soft delete |
| `character_relationships` | `CharacterRelationship` | one row per direction; FKs to both characters; soft delete |
| `world_entries` | `WorldEntry` | kind discriminator column; unique (`project_id`, `kind`, `slug`); soft delete |
| `game_assets` | `GameAsset` | references stored as JSON; soft delete |
| `documentation_entries` | `DocumentationEntry` | registry of generated files; no soft delete (rebuilt on regeneration) |

Cross-cutting behavior:

- **Enums are stored as strings** (`genre`, `scale`, `status`, ...) -
  readable data, safe reordering.
- **Audit fields** (`created_utc`, `created_by`, `modified_utc`,
  `modified_by`) are maintained by `AuditSaveChangesInterceptor`, never
  by hand.
- **Soft delete**: `is_deleted` + `deleted_utc` with global query
  filters. Archived rows stay in the database and are invisible to the
  application layer.
- **Slug uniqueness is permanent**: archiving a project or character
  reserves its slug; the name cannot be reused by a new entity. This is
  a deliberate product decision - workspace folders on disk are keyed
  by slug.
- **Relationships have no unique index** on (source, target): duplicate
  direction prevention is enforced by the application layer, which sees
  soft-deleted rows correctly (an archived direction can be redefined).

## ERD

```mermaid
erDiagram
    game_projects ||--o{ characters : "project"
    game_projects ||--o{ character_relationships : "project"
    game_projects ||--o{ world_entries : "project"
    game_projects ||--o{ game_assets : "project"
    game_projects ||--o{ documentation_entries : "project"
    characters ||--o{ character_relationships : "source"
    characters ||--o{ character_relationships : "target"

    game_projects {
        uuid id PK
        text name
        text slug UK
        text genre
        text scale
        jsonb target_platforms
        bool is_deleted
    }
    characters {
        uuid id PK
        uuid project_id FK
        text name
        text slug
        bool is_playable_character
        int age
        text role
    }
    character_relationships {
        uuid id PK
        uuid project_id FK
        uuid source_character_id FK
        uuid target_character_id FK
        text type
        text sentiment
        text source_perspective
    }
    world_entries {
        uuid id PK
        uuid project_id FK
        text kind
        text name
        text slug
    }
    game_assets {
        uuid id PK
        uuid project_id FK
        text category
        text name
        text status
        jsonb references
    }
    documentation_entries {
        uuid id PK
        uuid project_id FK
        text area
        text relative_path
    }
```

## Migrations

```bash
# create
dotnet ef migrations add <Name> \
  --project src/GameStudio.Persistence \
  --startup-project src/GameStudio.Api

# apply
dotnet ef database update \
  --project src/GameStudio.Persistence \
  --startup-project src/GameStudio.Api

# reset (dev)
scripts/reset-database.sh
```

Design-time uses `DesignTimeDbContextFactory`; the connection string
comes from `GAMESTUDIO_CONNECTION_STRING` or the documented dev
default.

## Testing

The test suite never touches PostgreSQL: persistence tests run against
in-memory SQLite with the same model (mappings are kept
cross-provider), and everything above the persistence layer uses
in-memory repository fakes.
