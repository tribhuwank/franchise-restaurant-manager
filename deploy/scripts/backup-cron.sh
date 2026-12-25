#!/bin/sh
# Runs inside the backup container: runs backup.sh every night at BACKUP_AT ("minute hour", local time).
# Every 10 minutes it also makes up for a missed backup and looks whether everything still works (watch.sh).
set -e
echo "${BACKUP_AT:-30 2} * * * /bin/sh /scripts/backup.sh >> /backups/backup.log 2>&1
*/10 * * * * flock -n /tmp/watch.lock sh -c 'sh /scripts/backup-if-missed.sh; sh /scripts/watch.sh' >> /backups/backup.log 2>&1" > /etc/crontabs/root
touch /tmp/started
echo "Backups scheduled at '${BACKUP_AT:-30 2} * * *' ($TZ). Log: deploy/backups/backup.log"
exec crond -f -l 8
