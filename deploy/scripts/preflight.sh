#!/usr/bin/env sh
set -eu

SCRIPT_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
DEPLOY_DIR=$(CDPATH= cd -- "$SCRIPT_DIR/.." && pwd)
ENV_FILE="${ENV_FILE:-$DEPLOY_DIR/.env.production}"
COMPOSE_FILE="${COMPOSE_FILE:-$DEPLOY_DIR/docker-compose.prod.yml}"
LOW_MEMORY_COMPOSE_FILE="${LOW_MEMORY_COMPOSE_FILE:-$DEPLOY_DIR/docker-compose.2g.yml}"

fail() {
  echo "ERROR: $1"
  exit 1
}

warn() {
  echo "WARN: $1"
}

if [ ! -f "$ENV_FILE" ]; then
  fail "Missing env file: $ENV_FILE"
fi

command -v docker >/dev/null 2>&1 || fail "Docker is not installed or not in PATH."
docker compose version >/dev/null 2>&1 || fail "Docker Compose plugin is not available."

# shellcheck disable=SC1090
. "$ENV_FILE"

for name in \
  POSTGRES_PASSWORD \
  ADMIN_INITIAL_PASSWORD \
  JWT_SIGNING_KEY \
  SECURITY_REFRESH_TOKEN_SALT \
  SECURITY_VERIFICATION_CODE_SALT \
  SECURITY_DELETED_EMAIL_SALT
do
  value=$(eval "printf '%s' \"\${$name:-}\"")
  if [ -z "$value" ]; then
    fail "$name is required in $ENV_FILE."
  fi
  case "$value" in
    change-this*) fail "$name still uses the example value." ;;
  esac
done

if [ "${#JWT_SIGNING_KEY}" -lt 32 ]; then
  fail "JWT_SIGNING_KEY should be at least 32 characters."
fi

cd "$DEPLOY_DIR"

if [ "${LOW_MEMORY_MODE:-yes}" = "yes" ]; then
  docker compose -f "$COMPOSE_FILE" -f "$LOW_MEMORY_COMPOSE_FILE" --env-file "$ENV_FILE" config >/dev/null
else
  docker compose -f "$COMPOSE_FILE" --env-file "$ENV_FILE" config >/dev/null
fi

if [ -r /proc/meminfo ]; then
  mem_kb=$(awk '/^MemTotal:/ {print $2}' /proc/meminfo)
  swap_kb=$(awk '/^SwapTotal:/ {print $2}' /proc/meminfo)
  mem_mb=$((mem_kb / 1024))
  swap_mb=$((swap_kb / 1024))

  echo "Memory: ${mem_mb}MB, swap: ${swap_mb}MB"

  if [ "$mem_mb" -lt 3072 ] && [ "${LOW_MEMORY_MODE:-yes}" != "yes" ]; then
    warn "Physical memory is below 3GB. Keep LOW_MEMORY_MODE=yes unless you know the server has enough headroom."
  fi

  if [ "$mem_mb" -lt 3072 ] && [ "$swap_mb" -eq 0 ]; then
    warn "No swap detected. 2GB servers may freeze during startup spikes."
  fi
fi

echo "Preflight passed."
