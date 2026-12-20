#!/usr/bin/env bash
# Development bootstrap: database up, migrations applied, API and
# desktop client ready to run. Run from the repository root.
set -euo pipefail

cd "$(dirname "$0")/.."

echo "==> Starting PostgreSQL (docker compose)"
docker compose up -d postgres

echo "==> Waiting for the database"
for _ in $(seq 1 30); do
  if docker compose exec -T postgres pg_isready -U gamestudio -d gamestudio >/dev/null 2>&1; then
    break
  fi
  sleep 1
done

echo "==> Applying migrations"
dotnet ef database update \
  --project src/GameStudio.Persistence \
  --startup-project src/GameStudio.Api

echo
echo "Ready."
echo "  Desktop client: dotnet run --project src/GameStudio.Desktop"
echo "  API:            dotnet run --project src/GameStudio.Api  (http://localhost:5080)"
echo "  Tests:          dotnet test"
