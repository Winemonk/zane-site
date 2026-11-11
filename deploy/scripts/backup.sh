#!/usr/bin/env sh
set -eu

SCRIPT_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
DEPLOY_DIR=$(CDPATH= cd -- "$SCRIPT_DIR/.." && pwd)
ENV_FILE="${ENV_FILE:-$DEPLOY_DIR/.env.production}"
COMPOSE_FILE="${COMPOSE_FILE:-$DEPLOY_DIR/docker-compose.prod.yml}"
LOW_MEMORY_COMPOSE_FILE="${LOW_MEMORY_COMPOSE_FILE:-$DEPLOY_DIR/docker-compose.2g.yml}"
BACKUP_DIR="${BACKUP_DIR:-$DEPLOY_DIR/backups}"
STAMP=$(date +%Y%m%d-%H%M%S)

if [ ! -f "$ENV_FILE" ]; then
  echo "Missing env file: $ENV_FILE"
  exit 1
fi

# shellcheck disable=SC1090
. "$ENV_FILE"

mkdir -p "$BACKUP_DIR"
cd "$DEPLOY_DIR"

DB_BACKUP="$BACKUP_DIR/postgres-$STAMP.sql.gz"
MEDIA_BACKUP="$BACKUP_DIR/media-$STAMP.tar.gz"

echo "Backing up PostgreSQL to $DB_BACKUP"
if [ "${LOW_MEMORY_MODE:-yes}" = "yes" ]; then
  docker compose -f "$COMPOSE_FILE" -f "$LOW_MEMORY_COMPOSE_FILE" --env-file "$ENV_FILE" exec -T postgres \
    pg_dump -U "$POSTGRES_USER" "$POSTGRES_DB" | gzip > "$DB_BACKUP"
else
  docker compose -f "$COMPOSE_FILE" --env-file "$ENV_FILE" exec -T postgres \
    pg_dump -U "$POSTGRES_USER" "$POSTGRES_DB" | gzip > "$DB_BACKUP"
fi

echo "Backing up media volume to $MEDIA_BACKUP"
docker run --rm \
  -v "${COMPOSE_PROJECT_NAME:-deploy}_api_media_data:/data:ro" \
  -v "$BACKUP_DIR:/backup" \
  alpine:3.20 \
  tar czf "/backup/media-$STAMP.tar.gz" -C /data .

echo "Backup complete:"
echo "  $DB_BACKUP"
echo "  $MEDIA_BACKUP"
