#!/bin/bash
# Starts the real server with Docker on this computer and checks that a bill survives a restore and a lost disk. Used by CI. Never run it on the live server.
set -euo pipefail
cd "$(dirname "$0")"
[ ! -f .env ] || { echo "There's a .env here: this looks like a real server. Stopped."; exit 1; }
export COMPOSE_PROJECT_NAME=nepalbilling-test DOMAIN=localhost POSTGRES_PASSWORD=test-only BILLING_SECRET_KEY=test-only-0123456789-0123456789-abcdef BACKUP_PASSPHRASE="a test phrase"
work=$(mktemp -d)
export BACKUP_DIR=$work/backups LOG_DIR=$work/log
# Everything is asked from inside, so the test takes none of this computer's ports: another program may have them.
printf 'services:\n  caddy:\n    ports: !reset []\n' > "$work/no-ports.yml"
export COMPOSE_FILE=docker-compose.yml:$work/no-ports.yml
end() { [ $? = 0 ] || docker compose logs --tail 40 db app backup; docker compose down -v --remove-orphans >/dev/null 2>&1; }
trap end EXIT
ask() { docker compose exec -T caddy wget -q -O - "$@"; }
healthy() { for _ in $(seq 60); do ask http://app:8080/health 2>/dev/null | grep -q '"ok"' && return; sleep 1; done; echo "The program doesn't answer."; exit 1; }
bills() { docker compose exec -T db psql -U billing -d billing_c_himal -Atc 'SELECT string_agg("SaleRef", $$,$$ ORDER BY "Id") FROM "Bills"'; }
is() { [ "$1" = "$2" ] || { echo "Expected \"$2\", got \"$1\"."; exit 1; }; echo "ok: $3"; }

docker compose up -d --build --quiet-pull
healthy
docker compose exec -T -e ADMIN_PASSWORD=kathmandu-ledger-91 app dotnet NepalBilling.dll create-company himal "Himal Foods Pvt Ltd" 301234567 "Thamel, Kathmandu" asha
key=nb_himal_testkeytestkeytestkey
hash=$(printf %s "$key" | sha256sum | cut -d' ' -f1)
docker compose exec -T db psql -U billing -d billing_c_himal -qc "INSERT INTO \"Branches\" (\"Code\", \"Name\", \"Active\") VALUES ('KTM', 'Thamel', true); INSERT INTO \"Keys\" (\"Name\", \"Hash\", \"CreatedAt\") VALUES ('Test', '$hash', now())"
sell() { ask --header "Authorization: Bearer $key" --header "Content-Type: application/json" --post-data "{\"branch\":\"KTM\",\"saleRef\":\"$1\",\"lines\":[{\"name\":\"Momo\",\"quantity\":1,\"unitPrice\":113}]}" http://app:8080/api/v1/bills; }
sell one | grep -q '"vat":13'
docker compose exec -T backup sh /backup.sh
sell two >/dev/null
is "$(bills)" "one,two" "bills are made"
file=$(ls "$BACKUP_DIR"/daily/billing_c_himal-*.dump.gpg)
! grep -aq Momo "$file" || { echo "The backup isn't locked."; exit 1; }
echo RESTORE | ./restore.sh "$file"
healthy
is "$(bills)" "one" "a night's backup goes back"
sell three >/dev/null
docker compose exec -T db psql -U billing -qc "SELECT pg_switch_wal()" >/dev/null
sleep 3
# The server's disk is gone.
docker compose stop db app >/dev/null 2>&1
docker compose run --rm -T --no-deps --user root --entrypoint sh db -c 'find /var/lib/postgresql/data -mindepth 1 -delete'
echo RECOVER | ./recover.sh latest
healthy
is "$(bills)" "one,three" "a lost disk is recovered from the full copy and the log, the bill made after the backup included"
sell four | grep -q '"number":"KTM/[^"]*/000003"'
echo "ok: numbering goes on where it was"
