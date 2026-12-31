#!/bin/sh
# One backup of every company's database. By hand:  docker compose exec backup sh /backup.sh
set -eu
umask 077
day=$(date +%F)
mkdir -p /backups/daily /backups/monthly
gpgdir=$(mktemp -d)
# A run that stops halfway must not leave an unlocked copy behind.
trap 'rm -rf "$gpgdir"' EXIT
dbs=$(psql -Atc "SELECT datname FROM pg_database WHERE datname = 'billing' OR datname LIKE 'billing\\_c\\_%' ORDER BY 1")
[ -n "$dbs" ] || { echo "No database found to back up"; exit 1; }
for db in $dbs; do
  pg_dump -Fc -d "$db" -f "$gpgdir/dump"
  printf '%s' "$BACKUP_PASSPHRASE" | gpg --batch --yes --quiet --homedir "$gpgdir" --pinentry-mode loopback --passphrase-fd 0 \
    --symmetric --cipher-algo AES256 --compress-algo none -o "/backups/daily/$db-$day.dump.gpg.part" "$gpgdir/dump"
  mv "/backups/daily/$db-$day.dump.gpg.part" "/backups/daily/$db-$day.dump.gpg"
  [ "$(date +%d)" != "01" ] || cp "/backups/daily/$db-$day.dump.gpg" /backups/monthly/
  ls -1t /backups/daily/"$db"-20??-??-??.dump.gpg 2>/dev/null | tail -n +31 | xargs -r rm -f
  ls -1t /backups/monthly/"$db"-20??-??-??.dump.gpg 2>/dev/null | tail -n +13 | xargs -r rm -f
done
# The full copy recover.sh starts from. Replaced as a whole, so a broken one never takes a good one's place.
rm -rf /log/base.part
pg_basebackup -Ft -z -X none -c fast -D /log/base.part >/dev/null
rm -rf "/log/base-$day"
mv /log/base.part "/log/base-$day"
ls -1d /log/base-20* | sort -r | tail -n +9 | xargs -r rm -rf
find /log -maxdepth 1 -name '*.gz' -mtime +9 -delete
echo "$(date '+%F %T') backup ok: $(echo "$dbs" | wc -l) database(s)"
