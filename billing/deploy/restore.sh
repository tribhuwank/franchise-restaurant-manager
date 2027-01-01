#!/bin/sh
# Put one company's backup back. This REPLACES everything in that company's database, so bills made since the backup are lost from it.
#   ./restore.sh backups/daily/billing_c_himal-2027-01-15.dump.gpg       (run from the deploy folder on the server)
set -eu
file=${1:?give the .dump.gpg file}
cd "$(dirname "$0")"
[ -r "$file" ] || { echo "Can't read $file. Backups can only be read by root: run this with sudo, and check the name."; exit 1; }
db=$(basename "$file" | sed -E 's/-[0-9]{4}-[0-9]{2}-[0-9]{2}\.dump\.gpg$//')
case "$db" in billing|billing_c_*) ;; *) echo "Expected a file called billing_c_<code>-YYYY-MM-DD.dump.gpg."; exit 1;; esac
echo "This replaces the live database $db with $file. Type RESTORE to go on:"
read -r answer
[ "$answer" = "RESTORE" ] || { echo "Stopped."; exit 1; }
# Unlock first, so a wrong passphrase stops here and not halfway.
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
docker compose exec -T backup sh -c 'f=$(mktemp) && trap "rm -f $f" EXIT && cat > "$f" && printf %s "$BACKUP_PASSPHRASE" | gpg --batch --quiet --pinentry-mode loopback --passphrase-fd 0 -d "$f"' < "$file" > "$tmp/db.dump" \
  || { echo "Couldn't unlock it. Is BACKUP_PASSPHRASE the one it was made with? Nothing was changed."; exit 1; }
docker compose stop app
[ -n "$(docker compose exec -T db psql -U billing -Atc "SELECT 1 FROM pg_database WHERE datname = '$db'")" ] || docker compose exec -T db createdb -U billing "$db"
docker compose exec -T db pg_restore -U billing -d "$db" --clean --if-exists --no-owner < "$tmp/db.dump"
docker compose start app
echo "Restored."
