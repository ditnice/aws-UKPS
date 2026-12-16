#!/usr/bin/env bash
set -euo pipefail

name=ukps-db

if ! docker container inspect "$name" > /dev/null 2>&1; then
  echo "$name does not exist"
  exit 0
fi

docker stop "$name" > /dev/null
echo "$name stopped"
