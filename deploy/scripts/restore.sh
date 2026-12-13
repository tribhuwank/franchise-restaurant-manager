#!/bin/sh
# Put a backup back. This REPLACES everything in the database with the backup's contents.
#   ./scripts/restore.sh backups/daily/franchise-2026-12-13.dump [backups/daily/uploads-2026-12-13.tar.gz]
# Run from the deploy folder on the server.
set -eu
dump=${1:?give the .dump file}
cd "$(dirname "$0")/.."
echo "This replaces the live database with $dump. Type RESTORE to go on:"
read answer
[ "$answer" = "RESTORE" ] || { echo "Stopped."; exit 1; }
docker compose stop api
docker compose exec -T db pg_restore -U franchise -d franchise --clean --if-exists --no-owner < "$dump"
if [ -n "${2:-}" ]; then
  docker compose run --rm -T --no-deps --entrypoint sh -v "$(pwd)/$2:/restore.tar.gz:ro" api -c "rm -rf /data/uploads/* && tar -xzf /restore.tar.gz -C /data/uploads"
fi
docker compose start api
echo "Restored."
