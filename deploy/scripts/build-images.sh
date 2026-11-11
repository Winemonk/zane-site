#!/usr/bin/env sh
set -eu

SCRIPT_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
DEPLOY_DIR=$(CDPATH= cd -- "$SCRIPT_DIR/.." && pwd)
REPO_DIR=$(CDPATH= cd -- "$DEPLOY_DIR/.." && pwd)
ENV_FILE="${ENV_FILE:-$DEPLOY_DIR/.env.production}"

if [ ! -f "$ENV_FILE" ]; then
  echo "Missing env file: $ENV_FILE"
  echo "Copy deploy/.env.production.example to deploy/.env.production and set API_IMAGE, WEB_IMAGE, ADMIN_IMAGE."
  exit 1
fi

# shellcheck disable=SC1090
. "$ENV_FILE"

cd "$REPO_DIR"

docker build -f apps/api/Zane.Api/Dockerfile -t "$API_IMAGE" .
docker build -f apps/web/Dockerfile -t "$WEB_IMAGE" .
docker build -f apps/admin/Dockerfile -t "$ADMIN_IMAGE" .

if [ "${PUSH_IMAGES:-}" = "yes" ]; then
  docker push "$API_IMAGE"
  docker push "$WEB_IMAGE"
  docker push "$ADMIN_IMAGE"
else
  echo "Images built locally. Set PUSH_IMAGES=yes to push them."
fi
