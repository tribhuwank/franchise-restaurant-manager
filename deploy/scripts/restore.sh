#!/bin/sh
# Put a backup back. This REPLACES everything in the database with the backup's contents.
#   ./scripts/restore.sh backups/daily/franchise-2026-12-13.dump [backups/daily/uploads-2026-12-13.tar.gz]
# Locked backups end in .gpg and open with BACKUP_PASSPHRASE from .env (the one that was there when they were made).
# The file name says which restaurant's database it goes into; the others are left alone. The uploads file holds every restaurant's
# files, so give it only when all of them should go back.
# Run from the deploy folder on the server.
set -eu
dump=${1:?give the .dump file}
cd "$(dirname "$0")/.."
db=$(basename "$dump" | sed -E 's/-[0-9]{4}-[0-9]{2}-[0-9]{2}\.dump(\.gpg)?$//')
case "$db" in franchise|franchise_*) ;; *) echo "Expected a file called franchise-YYYY-MM-DD.dump or franchise_<code>-YYYY-MM-DD.dump."; exit 1;; esac
echo "This replaces the live database $db with $dump. Type RESTORE to go on:"
read answer
[ "$answer" = "RESTORE" ] || { echo "Stopped."; exit 1; }
# Unlock everything first, so a wrong passphrase stops here and not halfway.
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
unlock() { # unlock <file> <name>: puts the plain file at $tmp/<name>
  case "$1" in
    *.gpg) docker compose exec -T backup sh -c 'f=$(mktemp) && trap "rm -f $f" EXIT && cat > "$f" && printf %s "$BACKUP_PASSPHRASE" | gpg --batch --quiet --pinentry-mode loopback --passphrase-fd 0 -d "$f"' < "$1" > "$tmp/$2" \
        || { echo "Couldn't unlock $1. Is BACKUP_PASSPHRASE the one it was made with? Nothing was changed."; exit 1; } ;;
    *) cp "$1" "$tmp/$2" ;;
  esac
}
unlock "$dump" db.dump
[ -z "${2:-}" ] || unlock "$2" uploads.tar.gz
docker compose stop api
docker compose exec -T db pg_restore -U franchise -d "$db" --clean --if-exists --no-owner < "$tmp/db.dump"
if [ -n "${2:-}" ]; then
  docker compose run --rm -T --no-deps --entrypoint sh -v "$tmp/uploads.tar.gz:/restore.tar.gz:ro" api -c "rm -rf /data/uploads/* && tar -xzf /restore.tar.gz -C /data/uploads"
fi
docker compose start api
echo "Restored."
