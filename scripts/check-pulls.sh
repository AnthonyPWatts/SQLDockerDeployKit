#!/usr/bin/env bash
set -euo pipefail

# Use an empty client config so CI cannot accidentally verify private packages.
config=$(mktemp -d)
trap 'rmdir "$config"' EXIT
if [ "$#" -eq 0 ]; then
    set -- database-container database-container-postgres
fi
for image in "$@"; do
    legacy="ghcr.io/anthonypwatts/sqldockerdeploykit/$image:main"
    parcel="ghcr.io/anthonypwatts/sqlparcel/$image:main"
    docker --config "$config" pull "$legacy"
    docker --config "$config" pull "$parcel"
    test "$(docker image inspect --format '{{.Id}}' "$legacy")" = "$(docker image inspect --format '{{.Id}}' "$parcel")"
done
