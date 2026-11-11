#!/usr/bin/env sh
set -eu

SCRIPT_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
DEPLOY_DIR=$(CDPATH= cd -- "$SCRIPT_DIR/.." && pwd)
ENV_FILE="${ENV_FILE:-$DEPLOY_DIR/.env.production}"
COMPOSE_FILE="${COMPOSE_FILE:-$DEPLOY_DIR/docker-compose.prod.yml}"
LOW_MEMORY_COMPOSE_FILE="${LOW_MEMORY_COMPOSE_FILE:-$DEPLOY_DIR/docker-compose.2g.yml}"

if [ ! -f "$ENV_FILE" ]; then
  echo "Missing env file: $ENV_FILE"
  exit 1
fi

# shellcheck disable=SC1090
. "$ENV_FILE"

DOMAIN="${SITE_DOMAIN:-localhost}"
BASE_URL="${HEALTHCHECK_BASE_URL:-https://$DOMAIN}"

cd "$DEPLOY_DIR"
if [ "${LOW_MEMORY_MODE:-yes}" = "yes" ]; then
  docker compose -f "$COMPOSE_FILE" -f "$LOW_MEMORY_COMPOSE_FILE" --env-file "$ENV_FILE" ps
else
  docker compose -f "$COMPOSE_FILE" --env-file "$ENV_FILE" ps
fi

echo "Checking $BASE_URL/api/health"
if command -v curl >/dev/null 2>&1; then
  curl -fsS "$BASE_URL/api/health"
else
  wget -qO- "$BASE_URL/api/health"
fi
echo
