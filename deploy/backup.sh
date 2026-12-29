#!/bin/bash
set -euo pipefail
cd /srv/lightbilling
umask 077
file="backups/billing-$(date +%Y%m%d-%H%M%S).dump"
tmp=$(mktemp backups/.dump.XXXXXXXX)
trap 'rm -f -- "$tmp"' EXIT
docker compose exec -T db pg_dump -U billing -d billing -Fc > "$tmp"
docker compose exec -T db pg_restore -l < "$tmp" >/dev/null
mv "$tmp" "$file"
find backups -type f -name 'billing-????????-??????.dump' -mtime +14 -delete
