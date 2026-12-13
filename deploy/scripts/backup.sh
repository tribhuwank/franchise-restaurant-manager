#!/bin/sh
# One backup: database dump + uploaded files. Keeps 14 daily and 8 weekly (Sunday) copies.
# Run by hand any time:  docker compose exec backup sh /scripts/backup.sh
set -eu
umask 077
day=$(date +%F)
mkdir -p /backups/daily /backups/weekly
pg_dump -Fc -f "/backups/daily/franchise-$day.dump.part"
mv "/backups/daily/franchise-$day.dump.part" "/backups/daily/franchise-$day.dump"
tar -czf "/backups/daily/uploads-$day.tar.gz" -C /uploads .
if [ "$(date +%u)" = "7" ]; then
  cp "/backups/daily/franchise-$day.dump" "/backups/daily/uploads-$day.tar.gz" /backups/weekly/
fi
# Oldest first: drop all but the newest 14 daily and 8 weekly of each kind.
for kind in franchise uploads; do
  ls -1t /backups/daily/$kind-* 2>/dev/null | tail -n +15 | xargs -r rm -f
  ls -1t /backups/weekly/$kind-* 2>/dev/null | tail -n +9 | xargs -r rm -f
done
if [ -n "${BACKUP_REMOTE:-}" ]; then
  rclone sync /backups "offsite:$BACKUP_REMOTE" --exclude backup.log
fi
echo "$(date '+%F %T') backup ok: $(du -h "/backups/daily/franchise-$day.dump" | cut -f1) database, $(du -h "/backups/daily/uploads-$day.tar.gz" | cut -f1) uploads"
