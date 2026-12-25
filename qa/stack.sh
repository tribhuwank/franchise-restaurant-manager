#!/bin/bash
# The real server, as customers get it: installs the version before this one with Docker, sells something, updates to this version with
# update.sh, then checks that nothing was lost, that a backup can really be put back, and that a broken version is taken back by itself.
#   BASE=origin/main qa/stack.sh        Needs Docker. About 10 minutes. It uses its own project name, volumes and folder.
set -euo pipefail
repo=$(cd "$(dirname "$0")/.." && pwd)
base=${BASE:-origin/main}
new=${NEW:-HEAD}
work=$(mktemp -d)
export COMPOSE_PROJECT_NAME=nepaligrains
if [ -n "$(docker ps -aq --filter label=com.docker.compose.project=$COMPOSE_PROJECT_NAME)" ] || docker volume inspect ${COMPOSE_PROJECT_NAME}_pgdata >/dev/null 2>&1; then
  echo "This computer already runs the app in Docker. Don't run this test here: it would use the same names."; exit 1
fi
done_() {
  code=$?
  [ $code = 0 ] || (cd "$work/server/deploy" 2>/dev/null && docker compose ps -a && docker compose logs --no-color --tail 40) || true
  (cd "$work/server/deploy" 2>/dev/null && docker compose down -v --remove-orphans >/dev/null 2>&1) || true
  sudo rm -rf "$work"
  [ $code = 0 ] && echo "STACK OK" || echo "STACK FAILED"
}
trap done_ EXIT
step() { echo; echo "=== $* ($(date +%T))"; }
fail() { echo "FAILED: $*"; exit 1; }

git init -q --bare "$work/origin.git"
git -C "$work/origin.git" config receive.shallowUpdate true
git -C "$repo" push -q "$work/origin.git" "$(git -C "$repo" rev-parse "$base"):refs/heads/main"
git clone -q -b main "$work/origin.git" "$work/server"
cd "$work/server/deploy"
cat > .env <<ENV
SHOP_DOMAIN=localhost
API_DOMAIN=api.localhost
POSTGRES_PASSWORD=$(openssl rand -hex 16)
JWT_KEY=$(openssl rand -hex 32)
BACKUP_PASSPHRASE=$(openssl rand -hex 16)
ENV
sql() { docker compose exec -T db psql -U franchise -d franchise -Atc "$1"; }
api() { curl -sS --fail-with-body --max-time 30 -k --resolve api.localhost:443:127.0.0.1 -H 'Content-Type: application/json' "https://api.localhost$1" "${@:2}"; }
site() { curl -sS -o /dev/null -w '%{http_code}' --max-time 30 -k --resolve localhost:443:127.0.0.1 "https://localhost$1"; }
# Every table with its number of rows, except the ones the app itself keeps writing to.
counts() { sql "SELECT format('SELECT %L || '' '' || count(*) FROM %I.%I;', schemaname||'.'||tablename, schemaname, tablename) FROM pg_tables WHERE schemaname NOT IN ('pg_catalog','information_schema') ORDER BY 1" \
  | docker compose exec -T db psql -U franchise -d franchise -At | grep -vE 'MigrationsHistory|Audit' ; }

step "Install the version before: $(git log --oneline -1)"
docker compose up -d --build --quiet-pull 2>&1 | tail -3
for i in $(seq 60); do api /health >/dev/null 2>&1 && break; sleep 3; done
api /health >/dev/null || fail "the version before doesn't start"

step "Sell something on it"
pw="Stack-$(openssl rand -hex 6)-aA1"
docker compose run --rm -T -e OWNER_PASSWORD="$pw" api create-owner owner "Stack Test" | tail -2
token=$(api /api/auth/login -d "{\"username\":\"owner\",\"password\":\"$pw\"}" | jq -r .token)
[ -n "$token" ] && [ "$token" != null ] || fail "the owner can't sign in"
own=(-H "Authorization: Bearer $token")
outlet=$(api /api/outlets "${own[@]}" | jq '[.[]|select(.countryCode=="NP")][0].id')
dish=$(api "/api/shop/outlets/$outlet" | jq '.menu[0].id')
for i in 1 2 3; do
  api "/api/outlets/$outlet/orders" "${own[@]}" -d "{\"type\":\"Takeaway\",\"paymentMethod\":\"Cash\",\"lines\":[{\"menuItemId\":$dish,\"quantity\":$i}]}" >/dev/null || fail "can't take an order"
done
sold=$(sql 'SELECT count(*), sum("Total") FROM selling."Orders"'); echo "Orders and money: $sold"
docker compose exec -T api sh -c 'echo keep > /data/uploads/stack-test.txt'
counts > "$work/before.txt"

step "Update to this version: $(git -C "$repo" log --oneline -1 "$new")"
git -C "$repo" push -qf "$work/origin.git" "$new^{commit}:refs/heads/main"
./scripts/update.sh 2>&1 | tail -4
# From here the new version's own scripts.
docker compose up -d --force-recreate backup >/dev/null 2>&1
./scripts/check.sh
[ "$(git rev-parse HEAD)" = "$(git -C "$repo" rev-parse "$new")" ] || fail "update.sh didn't get this version"
[ "$(sql 'SELECT count(*), sum("Total") FROM selling."Orders"')" = "$sold" ] || fail "orders changed in the update"
counts > "$work/after.txt"
lost=$(awk 'NR==FNR { n[$1]=$2; next } $1 in n && $2 < n[$1] { print $1, n[$1], "to", $2 }' "$work/before.txt" "$work/after.txt")
[ -z "$lost" ] || fail "the update lost rows: $lost"
api /api/auth/login -d "{\"username\":\"owner\",\"password\":\"$pw\"}" >/dev/null || fail "the owner can't sign in after the update"
for page in /order / /about; do [ "$(site $page)" = 200 ] || fail "$page doesn't open"; done
echo "Nothing lost, sign-in and pages work."

step "Put a backup back"
docker compose exec -T backup sh /scripts/backup.sh
today=$(docker compose exec -T backup date +%F)
file=backups/daily/franchise-$today.dump.gpg
sudo test -s "$file" || fail "no locked backup made"
sudo chmod a+rX backups backups/daily; sudo chmod a+r backups/daily/*
sql 'TRUNCATE selling."Orders" CASCADE' >/dev/null
docker compose exec -T api rm /data/uploads/stack-test.txt
[ "$(sql 'SELECT count(*) FROM selling."Orders"')" = 0 ] || fail "couldn't lose the orders on purpose"
echo RESTORE | ./scripts/restore.sh "$file" "backups/daily/uploads-$today.tar.gz.gpg" | tail -1
./scripts/check.sh
[ "$(sql 'SELECT count(*), sum("Total") FROM selling."Orders"')" = "$sold" ] || fail "the restored orders differ"
[ "$(docker compose exec -T api cat /data/uploads/stack-test.txt)" = keep ] || fail "the uploaded files didn't come back"
echo "All orders and files are back: $sold"

step "The watchman notices when a part stops"
docker compose stop shop >/dev/null 2>&1
if docker compose exec -T backup sh /scripts/watch.sh; then fail "nobody noticed the website was down"; fi
docker compose start shop >/dev/null 2>&1

step "A broken version is taken back"
git clone -q -b main "$work/origin.git" "$work/dev"
sed -i 's/^ENTRYPOINT .*/ENTRYPOINT ["false"]/' "$work/dev/backend/Dockerfile"
git -C "$work/dev" -c user.name=qa -c user.email=qa@example.com commit -qam "Broken on purpose"
git -C "$work/dev" push -q
if WAIT=60 ./scripts/update.sh > "$work/broken.txt" 2>&1; then cat "$work/broken.txt"; fail "a broken version counted as updated"; fi
tail -2 "$work/broken.txt"
grep -q "NOT updated" "$work/broken.txt" || fail "the version before wasn't put back"
api /health >/dev/null || fail "the app is down after the failed update"
[ "$(sql 'SELECT count(*), sum("Total") FROM selling."Orders"')" = "$sold" ] || fail "orders changed in the failed update"
