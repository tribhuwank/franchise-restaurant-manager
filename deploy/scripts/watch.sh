#!/bin/sh
# Looks after the restaurant's server from inside: are the app, the website and the backups all right, and is there room on the disk?
# Runs every 10 minutes in the backup container (backup-cron.sh) and only reads. By hand:  docker compose exec backup sh /scripts/watch.sh
# With ALERT_URL set (deploy/DEPLOY.md, section 6) it tells you on your phone when something breaks, and again when it is fixed.
set -u
problems=""
bad() { problems="$problems$1
"; }
answers() { wget -q -T 15 -O /dev/null "$1" 2>/dev/null; }

answers http://api:8080/health || { sleep 20; answers http://api:8080/health; } || bad "The app's server or its database isn't answering."
answers http://web:3000/ || { sleep 20; answers http://web:3000/; } || bad "The staff website isn't answering."
answers http://web:3000/order || { sleep 20; answers http://web:3000/order; } || bad "The customer website isn't answering."

# A new server gets its first backup in the first minutes, so having none is only a problem later.
if [ -z "$(find /backups/daily -name 'franchise-*.dump*' ! -name '*.part*' -mmin -3000 2>/dev/null)" ]; then
  [ -n "$(find /tmp/started -mmin -120 2>/dev/null)" ] || bad "There is no backup from the last two days. See deploy/backups/backup.log."
fi
free=$(df -Pk /backups | awk 'NR==2 { print int($4 / 1024) }')
[ "$free" -ge "${DISK_MIN_MB:-3000}" ] || bad "Only $free MB is free on the disk."

# Tell only when something changed, not every 10 minutes.
state=/tmp/watch.state
before=$(cat "$state" 2>/dev/null || true)
if [ "$problems" != "${before:+$before
}" ]; then
  printf %s "$problems" > "$state"
  if [ -n "$problems" ]; then words="Needs attention:
$problems"; else words="All right again."; fi
  echo "$(date '+%F %T') $words"
  if [ -n "${ALERT_URL:-}" ]; then
    wget -q -T 15 -O /dev/null --header "Title: Restaurant app" --post-data "$words" "$ALERT_URL" || { echo "Couldn't send the alert. Trying again in 10 minutes."; echo unsent > "$state"; }
  fi
fi
[ -z "$problems" ]
