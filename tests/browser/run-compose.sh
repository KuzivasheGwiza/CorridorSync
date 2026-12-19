#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/../.."
project="corridor-check-$(openssl rand -hex 6)"
export MSSQL_SA_PASSWORD="Aa9_$(openssl rand -hex 20)"
export CORRIDOR_SQL_PORT=0 CORRIDOR_API_PORT=0
stack() { docker compose --env-file /dev/null -p "$project" -f docker-compose.yml "$@"; }
trap 'stack down --volumes --remove-orphans' EXIT
stack config --quiet
stack up -d --build api
origin="http://$(stack port api 8080)"
for attempt in {1..60}; do
  if curl -fs --max-time 5 "$origin/health" >/dev/null; then
    CORRIDORSYNC_TEST_ORIGIN="$origin" npm test --prefix tests/browser
    exit 0
  fi
  sleep 2
done
stack ps
echo "API failed to become healthy." >&2
exit 1
