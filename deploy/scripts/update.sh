#!/bin/bash
# Get the latest code from GitHub and restart with it. The database is backed up first.
set -euo pipefail
cd "$(dirname "$0")/.."
docker compose exec -T backup sh /scripts/backup.sh
git pull --ff-only
docker compose up -d --build
docker image prune -f >/dev/null
echo "Updated to $(git log --oneline -1)"
