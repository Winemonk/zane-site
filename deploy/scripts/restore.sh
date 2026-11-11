#!/usr/bin/env sh
set -eu

SCRIPT_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
DEPLOY_DIR=$(CDPATH= cd -- "$SCRIPT_DIR/.." && pwd)
ENV_FILE="${ENV_FILE:-$DEPLOY_DIR/.env.production}"
COMPOSE_FILE="${COMPOSE_FILE:-$DEPLOY_DIR/docker-compose.prod.yml}"
LOW_MEMORY_COMPOSE_FILE="${LOW_MEMORY_COMPOSE_FILE:-$DEPLOY_DIR/docker-compose.2g.yml}"
DB_BACKUP="${1:-}"
MEDIA_BACKUP="${2:-}"

if [ "${CONFIRM_RESTORE:-}" != "yes" ]; then
  echo "Restore is destructive. Re-run with CONFIRM_RESTORE=yes."
  echo "Usage: CONFIRM_RESTORE=yes $0 <postgres.sql.gz> [media.tar.gz]"
  exit 1
fi

if [ -z "$DB_BACKUP" ] || [ ! -f "$DB_BACKUP" ]; then
  echo "Missing database backup file."
  echo "Usage: CONFIRM_RESTORE=yes $0 <postgres.sql.gz> [media.tar.gz]"
  exit 1
fi

if [ ! -f "$ENV_FILE" ]; then
  echo "Missing env file: $ENV_FILE"
  exit 1
fi

# shellcheck disable=SC1090
. "$ENV_FILE"

cd "$DEPLOY_DIR"

compose() {
  if [ "${LOW_MEMORY_MODE:-yes}" = "yes" ]; then
    docker compose -f "$COMPOSE_FILE" -f "$LOW_MEMORY_COMPOSE_FILE" --env-file "$ENV_FILE" "$@"
  else
    docker compose -f "$COMPOSE_FILE" --env-file "$ENV_FILE" "$@"
  fi
}

echo "Stopping API, web and admin before restore"
compose stop api web admin
compose up -d postgres

echo "Restoring PostgreSQL from $DB_BACKUP"
compose exec -T postgres \
  psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -v ON_ERROR_STOP=1 \
  -c "DROP SCHEMA public CASCADE; CREATE SCHEMA public;"
gzip -dc "$DB_BACKUP" | compose exec -T postgres \
  psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -v ON_ERROR_STOP=1

if [ -n "$MEDIA_BACKUP" ]; then
  if [ ! -f "$MEDIA_BACKUP" ]; then
    echo "Media backup does not exist: $MEDIA_BACKUP"
    exit 1
  fi

  BACKUP_DIR=$(CDPATH= cd -- "$(dirname -- "$MEDIA_BACKUP")" && pwd)
  BACKUP_NAME=$(basename "$MEDIA_BACKUP")
  echo "Restoring media from $MEDIA_BACKUP"
  docker run --rm \
    -v "${COMPOSE_PROJECT_NAME:-deploy}_api_media_data:/data" \
    -v "$BACKUP_DIR:/backup:ro" \
    alpine:3.20 \
    sh -c "rm -rf /data/* && tar xzf /backup/$BACKUP_NAME -C /data"
fi

echo "Starting services"
compose up -d
