#!/bin/sh
# Put a backup back. This REPLACES everything in the database with the backup's contents.
#   ./scripts/restore.sh backups/daily/franchise-2026-12-13.dump [backups/daily/uploads-2026-12-13.tar.gz]
# The file name says which restaurant's database it goes into; the others are left alone. The uploads file holds every restaurant's
# files, so give it only when all of them should go back.
# Run from the deploy folder on the server.
set -eu
dump=${1:?give the .dump file}
cd "$(dirname "$0")/.."
db=$(basename "$dump" | sed -E 's/-[0-9]{4}-[0-9]{2}-[0-9]{2}\.dump$//')
case "$db" in franchise|franchise_*) ;; *) echo "Expected a file called franchise-YYYY-MM-DD.dump or franchise_<code>-YYYY-MM-DD.dump."; exit 1;; esac
echo "This replaces the live database $db with $dump. Type RESTORE to go on:"
read answer
[ "$answer" = "RESTORE" ] || { echo "Stopped."; exit 1; }
docker compose stop api
docker compose exec -T db pg_restore -U franchise -d "$db" --clean --if-exists --no-owner < "$dump"
if [ -n "${2:-}" ]; then
  docker compose run --rm -T --no-deps --entrypoint sh -v "$(pwd)/$2:/restore.tar.gz:ro" api -c "rm -rf /data/uploads/* && tar -xzf /restore.tar.gz -C /data/uploads"
fi
docker compose start api
echo "Restored."
