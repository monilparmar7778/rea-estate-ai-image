#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/../.."

if command -v docker >/dev/null 2>&1 && docker compose version >/dev/null 2>&1; then
  echo "==> Stopping Docker Compose services"
  docker compose stop
else
  echo "==> Docker not available; nothing to stop (native services keep running)."
fi
