#!/usr/bin/env bash
# Compares the migrations in this commit with the target database's EF history and writes
# pending=true|false to $GITHUB_OUTPUT. Anything it cannot confirm counts as pending, so the
# idempotent script still runs whenever the database state is unknown.
#
# Usage: pending-migrations.sh <database>
# Env: SSH_HOST, SSH_PORT, SSH_USERNAME, DB_USERNAME, DB_PASSWORD
set -euo pipefail

database="$1"
output="${GITHUB_OUTPUT:-/dev/stdout}"
summary="${GITHUB_STEP_SUMMARY:-/dev/null}"

# The [Migration] attribute is the id EF records; one migration may span several partial files.
expected="$(grep -rhoE '\[Migration\("[^"]+"\)\]' INFRASTRUCTURE/Migrations \
  | sed -E 's/\[Migration\("([^"]+)"\)\]/\1/' | sort -u)"
if [ -z "$expected" ]; then
  echo "::error::No migrations found under INFRASTRUCTURE/Migrations."
  exit 1
fi

remote="docker exec -i -e PGPASSWORD=$(printf '%q' "$DB_PASSWORD") postgres_db psql -At -v ON_ERROR_STOP=1 -U $(printf '%q' "$DB_USERNAME") -d $(printf '%q' "$database")"
if ! applied="$(echo 'select "MigrationId" from "__EFMigrationsHistory";' \
  | ssh -o StrictHostKeyChecking=no -p "$SSH_PORT" "$SSH_USERNAME@$SSH_HOST" "$remote" | sort -u)"; then
  echo "::warning::Could not read the migration history of $database; applying the migration script."
  echo "pending=true" >> "$output"
  exit 0
fi

pending="$(comm -23 <(echo "$expected") <(echo "$applied"))"
if [ -z "$pending" ]; then
  echo "No pending migrations for $database; the migration script is skipped."
  echo "No pending migrations for \`$database\`; migration skipped." >> "$summary"
  echo "pending=false" >> "$output"
else
  echo "Pending migrations for $database:"
  echo "$pending"
  { echo "Pending migrations for \`$database\`:"; echo; echo "$pending" | sed 's/^/- /'; } >> "$summary"
  echo "pending=true" >> "$output"
fi
