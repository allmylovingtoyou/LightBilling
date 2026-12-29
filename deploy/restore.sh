#!/bin/bash
# First installation only. Refuse to overwrite any existing billing DB or role.
set -euo pipefail
cd /srv/lightbilling
source .env
dc() { docker compose "$@"; }
dc up -d --wait db
dc exec -T db psql -X -v ON_ERROR_STOP=1 -U postgres <<SQL
CREATE ROLE billing LOGIN PASSWORD '$BILLING_PASSWORD';
CREATE DATABASE billing OWNER billing;
SQL
bunzip2 -c backups/import.sql.bz2 | sed -e '/^COMMENT ON EXTENSION plpgsql/d' -e '/^ALTER .* OWNER TO lightbilling;$/d' -e '/^SET default_with_oids = false;$/d' |
  dc exec -T db psql -X -q -1 -v ON_ERROR_STOP=1 -U billing -d billing >/dev/null
dc run -T --rm --no-deps api --migrate-only
bash backup.sh
dc up -d --wait
