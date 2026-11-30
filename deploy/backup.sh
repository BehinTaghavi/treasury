#!/usr/bin/env bash
# Daily backup of the Treasury database on a client's server (docs/pilot-server-linux.fa.md, step 8).
# Usage: deploy/backup.sh <backup-folder> [days-to-keep, default 30]
# Writes <backup-folder>/treasury-YYYY-MM-DD-HHMM.dump (pg_dump custom format), checks that the file can be read back,
# then deletes this script's backups older than the given number of days. Exits non-zero if the backup failed.
# Run it from cron as root, e.g.: 30 1 * * * /opt/treasury/deploy/backup.sh /backup >> /var/log/treasury-backup.log 2>&1
set -euo pipefail
dir="${1:?usage: deploy/backup.sh <backup-folder> [days-to-keep]}"
keep="${2:-30}"
here="$(cd "$(dirname "$0")" && pwd)"
compose=(docker compose -f "$here/docker-compose.yml" --env-file "$here/.env")
mkdir -p "$dir"
file="$dir/treasury-$(date +%Y-%m-%d-%H%M).dump"
trap 'rm -f "$file.part"' EXIT   # nothing half-written is left behind
"${compose[@]}" exec -T postgres pg_dump -U postgres -Fc treasury > "$file.part"
# A dump that pg_restore cannot list is broken (disk full, interrupted); keep the previous backups and fail loudly.
"${compose[@]}" exec -T postgres pg_restore --list < "$file.part" > /dev/null
mv "$file.part" "$file"
find "$dir" -maxdepth 1 -name 'treasury-*.dump' -mtime +"$keep" -delete
echo "$(date '+%F %T') backup OK: $file ($(du -h "$file" | cut -f1))"
