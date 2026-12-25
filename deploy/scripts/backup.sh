#!/bin/sh
# One backup: a dump of every restaurant's database + uploaded files. Keeps 14 daily and 8 weekly (Sunday) copies of each.
# Run by hand any time:  docker compose exec backup sh /scripts/backup.sh
set -eu
umask 077
# One at a time: the nightly one, one made late, and one before an update.
exec 9>/tmp/backup.lock
flock 9
day=$(date +%F)
mkdir -p /backups/daily /backups/weekly
# With BACKUP_PASSPHRASE set, every file is locked with it (AES-256) before it is kept or copied anywhere.
enc=""
if [ -n "${BACKUP_PASSPHRASE:-}" ]; then
  command -v gpg >/dev/null || { echo "BACKUP_PASSPHRASE is set but gpg is missing: no backup made. Restart the backup container with internet on."; exit 1; }
  enc=.gpg
fi
keep() { # keep <finished .part file> <final name>
  if [ -n "$enc" ]; then
    printf '%s' "$BACKUP_PASSPHRASE" | gpg --batch --yes --quiet --homedir "$gpgdir" --pinentry-mode loopback --passphrase-fd 0 \
      --symmetric --cipher-algo AES256 --compress-algo none -o "$1.gpg" "$1"
    rm -f "$1"
    mv "$1.gpg" "$2.gpg"
  else
    mv "$1" "$2"
  fi
}
gpgdir=$(mktemp -d)
# A run that stops halfway must not leave an unlocked copy behind.
trap 'rm -rf "$gpgdir"; rm -f /backups/daily/*.part /backups/daily/*.part.gpg' EXIT
# The first business's database, and one called franchise_<code> for each other restaurant.
dbs=$(psql -Atc "SELECT datname FROM pg_database WHERE datname = 'franchise' OR datname LIKE 'franchise\\_%' ORDER BY 1")
[ -n "$dbs" ] || { echo "No database found to back up"; exit 1; }
for db in $dbs; do
  pg_dump -Fc -d "$db" -f "/backups/daily/$db-$day.dump.part"
  keep "/backups/daily/$db-$day.dump.part" "/backups/daily/$db-$day.dump"
done
tar -czf "/backups/daily/uploads-$day.tar.gz.part" -C /uploads .
keep "/backups/daily/uploads-$day.tar.gz.part" "/backups/daily/uploads-$day.tar.gz"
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
echo "$(date '+%F %T') backup ok: $(echo "$dbs" | wc -l) database(s), $(du -h "/backups/daily/uploads-$day.tar.gz$enc" | cut -f1) uploads${enc:+, locked with your passphrase}"
