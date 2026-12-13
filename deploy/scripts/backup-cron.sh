#!/bin/sh
# Runs inside the backup container: installs what it needs, then runs backup.sh every night at BACKUP_AT ("minute hour", local time).
set -e
apk add --no-cache tzdata rclone >/dev/null || echo "Could not install tzdata/rclone (no internet?): times are UTC and the off-server copy is off."
echo "${BACKUP_AT:-30 2} * * * /bin/sh /scripts/backup.sh >> /backups/backup.log 2>&1" > /etc/crontabs/root
echo "Backups scheduled at '${BACKUP_AT:-30 2} * * *' ($TZ). Log: deploy/backups/backup.log"
exec crond -f -l 8
