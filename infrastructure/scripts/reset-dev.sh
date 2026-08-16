#!/usr/bin/env bash
# Drops and recreates the dev database schema from scratch, then re-applies
# all migrations. Destructive: all local dev data is lost.
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/../.."

export PATH="$PATH:$HOME/.dotnet/tools"
echo "==> Dropping local dev database (data will be lost)"
(cd backend && dotnet ef database drop --project RealEstateAI.Infrastructure --startup-project RealEstateAI.Api --force)

echo "==> Re-applying migrations"
(cd backend && dotnet ef database update --project RealEstateAI.Infrastructure --startup-project RealEstateAI.Api)

echo "==> Done."
