#!/bin/sh
# One backup: a dump of every restaurant's database + uploaded files. Keeps 14 daily and 8 weekly (Sunday) copies of each.
# Run by hand any time:  docker compose exec backup sh /scripts/backup.sh
set -eu
umask 077
day=$(date +%F)
mkdir -p /backups/daily /backups/weekly
# The first business's database, and one called franchise_<code> for each other restaurant.
dbs=$(psql -Atc "SELECT datname FROM pg_database WHERE datname = 'franchise' OR datname LIKE 'franchise\\_%' ORDER BY 1")
[ -n "$dbs" ] || { echo "No database found to back up"; exit 1; }
for db in $dbs; do
  pg_dump -Fc -d "$db" -f "/backups/daily/$db-$day.dump.part"
  mv "/backups/daily/$db-$day.dump.part" "/backups/daily/$db-$day.dump"
done
tar -czf "/backups/daily/uploads-$day.tar.gz" -C /uploads .
if [ "$(date +%u)" = "7" ]; then
  for kind in $dbs uploads; do cp /backups/daily/$kind-$day.* /backups/weekly/; done
fi
# Oldest first: drop all but the newest 14 daily and 8 weekly of each kind.
for kind in $dbs uploads; do
  ls -1t /backups/daily/$kind-20??-??-??.* 2>/dev/null | tail -n +15 | xargs -r rm -f
  ls -1t /backups/weekly/$kind-20??-??-??.* 2>/dev/null | tail -n +9 | xargs -r rm -f
done
if [ -n "${BACKUP_REMOTE:-}" ]; then
  rclone sync /backups "offsite:$BACKUP_REMOTE" --exclude backup.log
fi
echo "$(date '+%F %T') backup ok: $(echo "$dbs" | wc -l) database(s), $(du -h "/backups/daily/uploads-$day.tar.gz" | cut -f1) uploads"
