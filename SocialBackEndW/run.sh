#!/usr/bin/env bash
# Ubuntu: starts the infrastructure, the backend and the frontend in Docker.
set -euo pipefail
cd "$(dirname "$0")/SocialBackEnd"

docker compose --env-file .env.prod --profile app up --build -d "$@"
docker compose --env-file .env.prod --profile app ps
