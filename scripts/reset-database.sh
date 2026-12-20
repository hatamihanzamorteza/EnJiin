#!/usr/bin/env bash
# Drops and recreates the development database, then re-applies
# migrations. Generated project files on disk are not touched.
set -euo pipefail

cd "$(dirname "$0")/.."

read -rp "Recreate the gamestudio database (all project data will be lost)? [y/N] " answer
if [[ ! "$answer" =~ ^[Yy]$ ]]; then
  echo "Aborted."
  exit 0
fi

docker compose down -v
docker compose up -d postgres

for _ in $(seq 1 30); do
  if docker compose exec -T postgres pg_isready -U gamestudio -d gamestudio >/dev/null 2>&1; then
    break
  fi
  sleep 1
done

dotnet ef database update \
  --project src/GameStudio.Persistence \
  --startup-project src/GameStudio.Api

echo "Database recreated."
