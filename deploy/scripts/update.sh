#!/bin/bash
# Get the latest code from GitHub and restart with it. The database is backed up first, the new version is built while the old one
# keeps working, and if the new one doesn't come up properly the old one is put back.
set -euo pipefail
cd "$(dirname "$0")/.."
# Keep the version that works now. Before building: Docker may drop the old image as soon as a new one takes its name.
parts="api web shop"
for p in $parts; do
  id=$(docker compose ps -q "$p"); [ -n "$id" ] || { echo "$p isn't running, so there is nothing to go back to. Start the app first: docker compose up -d"; exit 1; }
  docker tag "$(docker inspect -f '{{.Image}}' "$id")" "nepaligrains-$p:previous"
done
docker compose exec -T backup sh /scripts/backup.sh
from=$(git log --oneline -1); old=$(git rev-parse HEAD)
git pull --ff-only
docker compose build || { echo "NOT updated: the new version could not be built. The app keeps running on the version from before ($from)."; exit 1; }
# These two read files from this folder only when they start.
restart=""; git diff --quiet "$old" HEAD -- Caddyfile Caddyfile.restaurants scripts || restart="docker compose up -d --no-deps --force-recreate caddy backup"
if docker compose up -d && $restart && ./scripts/check.sh; then
  docker image prune -f >/dev/null
  echo "Updated to $(git log --oneline -1)"
  exit 0
fi
echo "The new version isn't working. Putting the previous one back."
docker compose logs --no-color --tail 200 api web shop > "backups/failed-update-$(date +%F-%H%M).log" 2>&1 || true
for p in $parts; do docker tag "nepaligrains-$p:previous" "nepaligrains-$p:latest"; done
docker compose up -d --no-build
if ./scripts/check.sh; then
  echo "NOT updated: still on the version from before ($from). What went wrong is in backups/failed-update-*.log."
else
  echo "The previous version isn't working either, probably because the database was already changed for the new one."
  echo "Put back the backup made at the start: ./scripts/restore.sh backups/daily/franchise-$(date +%F).dump"
fi
exit 1
