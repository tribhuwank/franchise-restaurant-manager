#!/bin/bash
# Is the app all right? Only looks, changes nothing, so it is safe on the live server at any time.
#   ./scripts/check.sh        waits up to 5 minutes for a fresh start (WAIT=0: look once)
set -uo pipefail
cd "$(dirname "$0")/.."
until_=$((SECONDS + ${WAIT:-300}))
while :; do
  wrong=$(docker compose ps -a --format '{{.Service}} {{.State}} {{.Health}} {{.ExitCode}}' \
    | awk '($2 != "running" && !($2 == "exited" && $4 == 0)) || $3 == "starting" || $3 == "unhealthy" { print $1 " is " ($3 != "" && $2 == "running" ? $3 : $2) }')
  for s in db api web shop caddy backup; do
    docker compose ps --status running --services | grep -qx "$s" || wrong="$wrong${wrong:+$'\n'}$s isn't running"
  done
  [ -n "$wrong" ] || break
  [ $SECONDS -lt $until_ ] || { echo "$wrong"; echo "Look at: docker compose logs --tail 50 <name>"; exit 1; }
  sleep 3
done
docker compose exec -T backup sh -c 'sh /scripts/watch.sh || { cat /tmp/watch.state; exit 1; }' || exit 1
echo "All right: every part is running and answering, there is a recent backup, and the disk has room."
