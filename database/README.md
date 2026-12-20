# Database folder

- `init/` - SQL scripts mounted into the PostgreSQL container on first
  start (`docker compose up`). The application schema itself is owned
  by EF Core migrations - see `docs/database.md`.
- ERD and schema documentation: `docs/database.md`.
