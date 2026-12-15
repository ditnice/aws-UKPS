#!/usr/bin/env bash
# Starts the local development Postgres. Data persists in the ukps-db-data volume, unlike the
# throwaway Postgres in docker-compose.yml.
set -euo pipefail

name=ukps-db

if docker container inspect "$name" > /dev/null 2>&1; then
  docker start "$name" > /dev/null
else
  docker run -d --name "$name" \
    -e POSTGRES_USER=postgres \
    -e POSTGRES_PASSWORD=postgres \
    -e POSTGRES_DB=ukps_backend \
    -p 127.0.0.1:5432:5432 \
    -v ukps-db-data:/var/lib/postgresql/data \
    postgres:17.9-alpine3.23 > /dev/null
fi

for _ in {1..30}; do
  # Over TCP: first-start setup runs a socket-only temporary server.
  if docker exec "$name" pg_isready -q -h 127.0.0.1 -U postgres; then
    echo "$name ready on 127.0.0.1:5432"
    exit 0
  fi
  sleep 1
done

echo "$name not ready after 30s; see: docker logs $name" >&2
exit 1
