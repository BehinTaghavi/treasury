#!/usr/bin/env bash
# Runs in the db-init container at every start ('docker compose up'). It never resets the data (owner, 1 Dec 2026):
#   1. Backup:  when the database already holds the Treasury schema, a copy is written to $DATA_DIR/backups first
#               (treasury-YYYY-MM-DD-HHMMSS.dump, pg_dump custom format; the newest $BACKUPS_TO_KEEP are kept, default 10).
#   2. Import:  a data file (*.dump, made by "Export data" on the Windows test PC or by deploy/backup.sh) placed in
#               $DATA_DIR/import replaces the data with the file's, e.g. the owner's test data on the reviewer's PC.
#               The file is then renamed *.dump.imported-<time>, so it is imported once. The data before the import is
#               in the backup of step 1. A wrong file is set aside (*.dump.refused-<time>) and the data stays as it was.
#   3. Schema:  db/postgres/apply.sh brings the database up to this version. Its scripts only add; they never delete data.
#   4. The services' database passwords and the fiscal years from .env.
# $DATA_DIR is a folder on the computer (deploy/data, or TREASURY_DATA_DIR in .env), not inside Docker, so backups and
# import files survive 'docker compose down -v'. Data files never go to GitHub (deploy/data is in .gitignore).
set -euo pipefail

db_dir="${DB_DIR:-/db}"
data_dir="${DATA_DIR:-/data}"
db="${TREASURY_DB:-treasury}"
keep="${BACKUPS_TO_KEEP:-10}"
stamp="$(date +%Y-%m-%d-%H%M%S)"
mkdir -p "$data_dir/backups" "$data_dir/import"
# On Linux Docker creates the folders as root: the import folder must take a file copied in without sudo.
chmod a+rwx "$data_dir/import" 2> /dev/null || true
export PGOPTIONS="${PGOPTIONS:--c client_min_messages=warning}"   # no "already exists, skipping" notices in the log

has_schema() {
  [[ "$(psql -tAq -d "$db" -c "SELECT count(*) FROM pg_namespace WHERE nspname = 'cashflow'" 2>/dev/null)" == 1 ]]
}

# 1. Backup of what is there now. A file pg_restore cannot list is broken: it is removed and the start stops, so nothing
#    is imported or changed without a good copy.
if has_schema; then
  backup="$data_dir/backups/treasury-$stamp.dump"
  pg_dump -Fc -d "$db" -f "$backup.part"
  pg_restore --list "$backup.part" > /dev/null || { rm -f "$backup.part"; echo "db-init: the backup could not be read back; nothing was changed" >&2; exit 1; }
  mv "$backup.part" "$backup"
  echo "db-init: backup $(basename "$backup") ($(du -h "$backup" | cut -f1))"
  # Only this script's backups are counted and removed (newest first).
  find "$data_dir/backups" -maxdepth 1 -name 'treasury-*.dump' -printf '%T@ %p\n' | sort -rn | tail -n +"$((keep + 1))" | cut -d' ' -f2- | xargs -r rm -f
fi

# Replaces the whole database with the content of a data file.
replace_with() {
  # The services may still hold connections from before this start: FORCE closes them (they reconnect by themselves).
  psql -v ON_ERROR_STOP=1 -q -d postgres -c "DROP DATABASE IF EXISTS \"$db\" WITH (FORCE)" -c "CREATE DATABASE \"$db\"" &&
  # Roles belong to the server, not to the file: created first (a new server has none yet).
  psql -v ON_ERROR_STOP=1 -q -d "$db" -f "$db_dir/000_roles.sql" &&
  pg_restore --exit-on-error --single-transaction -d "$db" "$1"
}

# 2. Import the newest data file of the import folder, if there is one. A file that is not a data file, or that cannot
#    be imported, is renamed *.dump.refused-<time> and the start goes on with the data from before (restored from the
#    backup of step 1 when the import had already begun), so a wrong file never stops the system.
import="$(find "$data_dir/import" -maxdepth 1 -name '*.dump' -printf '%T@ %p\n' | sort -rn | head -n 1 | cut -d' ' -f2-)"
if [[ -n "$import" ]]; then
  name="$(basename "$import")"
  echo "db-init: importing $name"
  if ! pg_restore --list "$import" > /dev/null 2>&1; then
    mv "$import" "$import.refused-$stamp"
    echo "db-init: $name is not a Treasury data file (it must come from 'Export data' or deploy/backup.sh); it was set aside and nothing was changed" >&2
  elif replace_with "$import"; then
    mv "$import" "$import.imported-$stamp"
    echo "db-init: $name imported; the data from before is in the backup above"
  else
    mv "$import" "$import.refused-$stamp"
    echo "db-init: $name could not be imported (see the lines above); it was set aside" >&2
    if [[ -n "${backup:-}" ]]; then
      replace_with "$backup"
      echo "db-init: the data from before was put back from $(basename "$backup")" >&2
    fi
  fi
fi

# 3. Schema of this version (forward only; safe to run at every start).
bash "$db_dir/apply.sh" "$db"

# 4. Passwords of the services' roles and the fiscal years.
psql -v ON_ERROR_STOP=1 -q -d "$db" -c "ALTER ROLE cashflow_svc PASSWORD '${CASHFLOW_DB_PASSWORD}'"
psql -v ON_ERROR_STOP=1 -q -d "$db" -c "ALTER ROLE reference_svc PASSWORD '${REFERENCE_DB_PASSWORD}'"
psql -v ON_ERROR_STOP=1 -q -d "$db" -c "ALTER ROLE accounts_svc PASSWORD '${ACCOUNTS_DB_PASSWORD}'"
psql -v ON_ERROR_STOP=1 -q -d "$db" -c "ALTER ROLE requests_svc PASSWORD '${REQUESTS_DB_PASSWORD}'"
for fy in ${FISCAL_YEARS}; do
  IFS=: read -r y s e <<< "$fy"
  psql -v ON_ERROR_STOP=1 -q -d "$db" -c "SELECT cashflow.open_fiscal_year($y, '$s', '$e')" > /dev/null
done
echo "db-init: database ready"
