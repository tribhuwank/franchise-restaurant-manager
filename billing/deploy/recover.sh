#!/bin/sh
# After a broken disk or a big mistake: brings EVERY company back to one moment, from last night's full copy and the log since then.
#   ./recover.sh "2027-01-15 14:30"     Nepal time (run from the deploy folder on the server)
#   ./recover.sh latest                 as far as the log goes
# For one company's nightly backup use restore.sh instead.
set -eu
to=${1:?give a time such as \"2027-01-15 14:30\", or latest}
cd "$(dirname "$0")"
case "$to" in
  latest) base=$(docker compose run --rm -T --no-deps --entrypoint sh db -c 'ls -1d /log/base-20* | sort | tail -1' </dev/null); aim="" ;;
  20??-??-??\ ??:??) base=$(docker compose run --rm -T --no-deps --entrypoint sh db -c "ls -1d /log/base-20* | sort | awk -v d='/log/base-${to%% *}' '\$0 < d' | tail -1" </dev/null)
    aim="recovery_target_time = '$to:00+05:45'" ;;
  *) echo "Write the time like \"2027-01-15 14:30\"."; exit 1 ;;
esac
[ -n "$base" ] || { echo "There's no full copy from before that day."; exit 1; }
echo "This replaces every company's data with $base and the log up to: $to. Bills made after that are lost. What's there now is kept in the log folder. Type RECOVER to go on:"
read -r answer
[ "$answer" = "RECOVER" ] || { echo "Stopped."; exit 1; }
docker compose stop app backup db
docker compose run --rm -T --no-deps --user root --entrypoint sh -e BASE="$base" -e AIM="$aim" db -euc '
  d=/var/lib/postgresql/data
  old=/log/before-recovery-$(date +%Y%m%d-%H%M%S).tar.gz
  if [ -n "$(ls -A $d)" ]; then tar -czf "$old" -C $d . && find $d -mindepth 1 -delete; fi
  tar -xzf "$BASE/base.tar.gz" -C $d
  mkdir -p $d/pg_wal
  { echo "restore_command = '"'"'gunzip < /log/%f.gz > %p'"'"'"; echo "$AIM"; echo "recovery_target_action = promote"; } >> $d/postgresql.auto.conf
  touch $d/recovery.signal
  chown -R postgres:postgres $d && chmod 700 $d'
docker compose up -d db
i=0
until [ "$(docker compose exec -T db psql -U billing -Atc 'SELECT pg_is_in_recovery()' 2>/dev/null)" = "f" ]; do
  i=$((i + 1)); [ $i -lt 600 ] || { echo "Still working. Look at: docker compose logs db"; exit 1; }
  sleep 1
done
docker compose exec -T db sh -c 'sed -i "/^restore_command/d;/^recovery_target/d" "$PGDATA/postgresql.auto.conf"'
docker compose up -d
echo "Recovered. Look at the newest bills of each company before anyone bills again."
