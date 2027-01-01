#!/bin/sh
# Runs once, when the database is first made: lets the backup container take full copies, with the password.
echo "host replication billing all scram-sha-256" >> "$PGDATA/pg_hba.conf"
