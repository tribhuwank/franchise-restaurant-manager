#!/bin/sh
# Makes the daily backup late rather than never, when the computer was off or asleep at BACKUP_AT. Runs every 10 minutes in the backup container.
set -eu
[ -n "$(find /backups/daily -name 'franchise-*.dump*' ! -name '*.part*' -mmin -1560 2>/dev/null)" ] && exit 0
echo "$(date '+%F %T') no backup in the last 26 hours, making one now"
exec /bin/sh /scripts/backup.sh
