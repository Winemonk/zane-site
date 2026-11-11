#!/usr/bin/env sh
set -eu

SCRIPT_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
DEPLOY_DIR=$(CDPATH= cd -- "$SCRIPT_DIR/.." && pwd)
ENV_FILE="${ENV_FILE:-$DEPLOY_DIR/.env.production}"
COMPOSE_FILE="${COMPOSE_FILE:-$DEPLOY_DIR/docker-compose.prod.yml}"
LOW_MEMORY_COMPOSE_FILE="${LOW_MEMORY_COMPOSE_FILE:-$DEPLOY_DIR/docker-compose.2g.yml}"
PREFLIGHT_SCRIPT="$SCRIPT_DIR/preflight.sh"

if [ ! -f "$ENV_FILE" ]; then
  echo "Missing env file: $ENV_FILE"
  echo "Copy deploy/.env.production.example to deploy/.env.production and edit it first."
  exit 1
fi

cd "$DEPLOY_DIR"

if [ "${SKIP_PREFLIGHT:-no}" != "yes" ]; then
  sh "$PREFLIGHT_SCRIPT"
fi

if [ "${LOW_MEMORY_MODE:-yes}" = "yes" ]; then
  docker compose -f "$COMPOSE_FILE" -f "$LOW_MEMORY_COMPOSE_FILE" --env-file "$ENV_FILE" pull
  docker compose -f "$COMPOSE_FILE" -f "$LOW_MEMORY_COMPOSE_FILE" --env-file "$ENV_FILE" up -d --remove-orphans
  docker compose -f "$COMPOSE_FILE" -f "$LOW_MEMORY_COMPOSE_FILE" --env-file "$ENV_FILE" ps
else
  docker compose -f "$COMPOSE_FILE" --env-file "$ENV_FILE" pull
  docker compose -f "$COMPOSE_FILE" --env-file "$ENV_FILE" up -d --remove-orphans
  docker compose -f "$COMPOSE_FILE" --env-file "$ENV_FILE" ps
fi
