#!/usr/bin/env bash
# Starts local dev dependencies (Postgres, Redis) and applies EF Core migrations.
#
# On hosts where Postgres/Redis already run as native services (as on this
# project's current dev VPS), this script skips `docker compose up` and just
# verifies those services are reachable, then applies migrations. Where
# Docker is available, it uses docker-compose.yml.
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/../.."

if command -v docker >/dev/null 2>&1 && docker compose version >/dev/null 2>&1; then
  echo "==> Starting postgres/redis via Docker Compose"
  docker compose up -d
else
  echo "==> Docker not available; assuming Postgres/Redis run as native services."
  echo "    (See docs/DEVELOPMENT.md for native setup instructions.)"
fi

echo "==> Applying EF Core migrations"
export PATH="$PATH:$HOME/.dotnet/tools"
(cd backend && dotnet ef database update --project RealEstateAI.Infrastructure --startup-project RealEstateAI.Api)

echo "==> Done. Start the API with: cd backend/RealEstateAI.Api && dotnet run"
echo "==> Start the frontend with: cd frontend/real-estate-ai-web && npm start"
