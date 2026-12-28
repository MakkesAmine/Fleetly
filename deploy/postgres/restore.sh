#!/bin/bash
# Puts a backup back:
#   docker compose stop api
#   docker compose exec backup bash /restore.sh fleetly-2027-01-31.dump
#   docker compose start api
# The backup is first read into a new database. The current one is set aside, never erased, and only if that worked.
set -euo pipefail

file="/backups/${1:?give the name of a file of the backups folder}"
aside="${PGDATABASE}_$(date +%Y%m%d_%H%M%S)"
[ -f "$file" ] || { echo "There is no $file" >&2; exit 1; }

dropdb --if-exists "${PGDATABASE}_new"
createdb --template=template0 "${PGDATABASE}_new"
pg_restore --exit-on-error --single-transaction --dbname="${PGDATABASE}_new" "$file"

psql --dbname=postgres --quiet --set=ON_ERROR_STOP=1 \
  --command="SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = '$PGDATABASE'" \
  --command="ALTER DATABASE \"$PGDATABASE\" RENAME TO \"$aside\"" \
  --command="ALTER DATABASE \"${PGDATABASE}_new\" RENAME TO \"$PGDATABASE\"" > /dev/null
echo "Restored $file. The database from before is kept under the name $aside."
