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

cd "$DEPLOY_DIR"

compose() {
  if [ "${LOW_MEMORY_MODE:-yes}" = "yes" ]; then
    docker compose -f "$COMPOSE_FILE" -f "$LOW_MEMORY_COMPOSE_FILE" --env-file "$ENV_FILE" "$@"
  else
    docker compose -f "$COMPOSE_FILE" --env-file "$ENV_FILE" "$@"
  fi
}

echo "== Memory =="
if command -v free >/dev/null 2>&1; then
  free -h
elif [ -r /proc/meminfo ]; then
  awk '/^(MemTotal|MemAvailable|SwapTotal|SwapFree):/ {print}' /proc/meminfo
else
  echo "Memory details are unavailable on this system."
fi

echo
echo "== Compose Services =="
compose ps

echo
echo "== Container Usage =="
container_ids=$(compose ps -q)
if [ -n "$container_ids" ]; then
  docker stats --no-stream $container_ids
else
  echo "No running containers found."
fi

echo
echo "== Recent OOM Logs =="
if command -v journalctl >/dev/null 2>&1; then
  journalctl -k -b --no-pager | grep -i -E "oom|killed process|out of memory" | tail -n 20 || true
else
  echo "journalctl is unavailable."
fi
