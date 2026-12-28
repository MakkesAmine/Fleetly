#!/bin/bash
# One backup every night at 02:30 (UTC), kept 14 days in the folder "backups". The first one is made at once.
# Copy this folder to another machine as well: a broken disk would take the database and its backups together.
set -euo pipefail
# The names, papers and addresses of the customers are in there: readable by their owner only
umask 077

save() {
  local file="/backups/fleetly-$(date +%F).dump"
  # Written under another name first: a file that ends in .dump is always complete
  pg_dump --format=custom --file="$file.part"
  mv "$file.part" "$file"
  find /backups -name 'fleetly-*.dump' -mtime +13 -delete
  echo "Saved $file, $(du -h "$file" | cut -f1)"
}

[ -f "/backups/fleetly-$(date +%F).dump" ] || save
while true; do
  now=$(date +%s)
  next=$(date -d 'today 02:30' +%s)
  [ "$next" -gt "$now" ] || next=$(date -d 'tomorrow 02:30' +%s)
  sleep $((next - now))
  save || echo "The backup failed: it will be tried again tomorrow." >&2
done
