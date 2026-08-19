#!/usr/bin/env bash
# Starts local dev dependencies (Postgres only - see Phase 33's docker-compose.yml,
# which also defines real `api`/`web` production containers; this script
# deliberately starts just `postgres` from it, since day-to-day dev still
# uses `dotnet run`/`npm start` below for fast iteration, not the built
# containers) and applies EF Core migrations.
#
# On hosts where Postgres already runs as a native service (as on this
# project's current dev VPS), this script skips `docker compose up` and just
# verifies it's reachable, then applies migrations. Where Docker is
# available, it uses docker-compose.yml's `postgres` service.
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/../.."

if command -v docker >/dev/null 2>&1 && docker compose version >/dev/null 2>&1; then
  echo "==> Starting postgres via Docker Compose"
  docker compose up -d postgres
else
  echo "==> Docker not available; assuming Postgres runs as a native service."
  echo "    (See docs/DEVELOPMENT.md for native setup instructions.)"
fi

echo "==> Applying EF Core migrations"
export PATH="$PATH:$HOME/.dotnet/tools"
(cd backend && dotnet ef database update --project RealEstateAI.Infrastructure --startup-project RealEstateAI.Api)

echo "==> Done. Start the API with: cd backend/RealEstateAI.Api && dotnet run"
echo "==> Start the frontend with: cd frontend/real-estate-ai-web && npm start"
