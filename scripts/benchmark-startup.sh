#!/usr/bin/env bash
# Local experiment only. Never push either of these images.
set -euo pipefail
export MSYS_NO_PATHCONV=1
provider="${1:?Specify sqlserver or postgres}"
case "$provider" in
    sqlserver)
        scripts=src/SQLScripts
        password=MSSQL_SA_PASSWORD
        index_count="SELECT COUNT(*) FROM sys.indexes WHERE name='ix_parcel_payload'"
        links=MoviesActors
        ;;
    postgres)
        scripts=providers/postgres/scripts
        password=POSTGRES_PASSWORD
        index_count="SELECT count(*) FROM pg_indexes WHERE indexname='ix_parcel_payload'"
        links=movie_actors
        ;;
    *) exit 2 ;;
esac
work=$(mktemp -d)
if command -v cygpath >/dev/null; then work=$(cygpath -m "$work"); fi
image="sqlparcel-experiment-$provider-$$-$RANDOM"
id=""
cleanup() {
    if [ -n "$id" ]; then docker rm -fv "$id" >/dev/null; fi
    docker image rm "$image:scripts" "$image:native" >/dev/null 2>&1 || true
    rm -rf -- "$work"
}
trap cleanup EXIT

now() { date +%s%3N; }

query() {
    if [ "$provider" = sqlserver ]; then
        SQLCMDPASSWORD="$MSSQL_SA_PASSWORD" docker exec -e SQLCMDPASSWORD "$id" \
            sqlcmd -b -l 2 -C -S localhost -U SA -d MoviesDB -h -1 -W -w 256 -Q "SET NOCOUNT ON; $1"
    else
        PGPASSWORD="$POSTGRES_PASSWORD" docker exec -e PGPASSWORD "$id" \
            psql -h 127.0.0.1 -X -Atq -U postgres -d moviesdb -v ON_ERROR_STOP=1 -c "$1"
    fi
}

build() {
    docker build --no-cache -q -f "$work/providers/$provider/Dockerfile" -t "$image:$1" "$work" >/dev/null
}

start_and_measure() {
    local begin result digest
    export "$password=Sp1!$(openssl rand -hex 16)"
    begin=$(now)
    id=$(docker run -d -e "$password" "$image:$1")
    # Require the complete fixture and its index, independently of the healthcheck interval.
    while true; do
        if result=$(query "SELECT CONCAT((SELECT COUNT(*) FROM movies), ':', (SELECT COUNT(*) FROM actors), ':', (SELECT COUNT(*) FROM $links), ':', (SELECT COUNT(*) FROM parcel_fixture), ':', ($index_count));" 2>/dev/null | tr -d '\r'); then
            if [ "$result" = "5:5:5:100000:1" ]; then break; fi
        fi
        if (( $(now) - begin > 180000 )) || [ "$(docker inspect -f '{{.State.Running}}' "$id")" != true ]; then
            echo "$1 failed to load the fixture" >&2
            return 1
        fi
        sleep 0.25
    done
    startup_ms=$(( $(now) - begin ))
    digest=$(query "SELECT CONCAT(id, ':', payload) FROM parcel_fixture ORDER BY id;" | tr -d '\r' | sha256sum | cut -d' ' -f1)
    echo "$provider $1 build_ms=$build_ms bytes=$(docker image inspect -f '{{.Size}}' "$image:$1") first_query_ms=$startup_ms data=$result sha256=$digest"
    if [ "$1" = scripts ]; then original=$digest; else test "$digest" = "$original"; fi
}

# Assemble only the public sample, synthetic fixture and the provider assets.
mkdir -p "$work/providers/$provider" "$work/$scripts"
cp "providers/$provider/"{Dockerfile,smoke-query.sql} "$work/providers/$provider/"
cp "$scripts/"*.sql "$work/$scripts/"
if [ "$provider" = sqlserver ]; then
    cp src/entrypoint.sh "$work/src/"
    cat > "$work/$scripts/003_fixture.sql" <<'SQL'
USE MoviesDB;
GO
CREATE TABLE parcel_fixture (id int PRIMARY KEY, payload varchar(128) NOT NULL);
WITH ids AS (
    SELECT TOP (100000) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS n
    FROM sys.all_objects a CROSS JOIN sys.all_objects b
)
INSERT INTO parcel_fixture SELECT n, REPLICATE(RIGHT('00000000' + CAST(n AS varchar(8)), 8), 16) FROM ids;
CREATE INDEX ix_parcel_payload ON parcel_fixture(payload);
GO
SQL
else
    cat > "$work/$scripts/003_fixture.sql" <<'SQL'
CREATE TABLE parcel_fixture (id integer PRIMARY KEY, payload varchar(128) NOT NULL);
INSERT INTO parcel_fixture SELECT n, repeat(lpad(n::text, 8, '0'), 16) FROM generate_series(1, 100000) n;
CREATE INDEX ix_parcel_payload ON parcel_fixture(payload);
SQL
fi

begin=$(now)
build scripts
build_ms=$(( $(now) - begin ))
start_and_measure scripts

# Charge the native build for preparing the database from scratch as well as the export.
begin=$(now)
rm -- "$work/$scripts/"*.sql
dockerfile="$work/providers/$provider/Dockerfile"
if [ "$provider" = sqlserver ]; then
    query "BACKUP DATABASE MoviesDB TO DISK='/tmp/movies.bak' WITH COPY_ONLY, CHECKSUM;
           RESTORE VERIFYONLY FROM DISK='/tmp/movies.bak' WITH CHECKSUM;" >/dev/null
    docker cp "$id:/tmp/movies.bak" "$work/movies.bak"
    echo 'COPY --chmod=0444 movies.bak /tmp/movies.bak' >> "$dockerfile"
    echo "RESTORE DATABASE MoviesDB FROM DISK='/tmp/movies.bak' WITH CHECKSUM;" > "$work/$scripts/001_restore.sql"
else
    docker exec "$id" pg_dump -U postgres -d moviesdb -Fc --no-owner --no-privileges -f /tmp/movies.dump
    docker exec "$id" pg_restore --list /tmp/movies.dump >/dev/null
    docker cp "$id:/tmp/movies.dump" "$work/movies.dump"
    cat >> "$dockerfile" <<'DOCKER'
COPY --chmod=0444 movies.dump /tmp/movies.dump
COPY --chmod=0555 restore.sh /docker-entrypoint-initdb.d/001_restore.sh
DOCKER
    printf '%s\n' '#!/bin/sh' 'exec pg_restore --exit-on-error --single-transaction --no-owner -U postgres -d moviesdb /tmp/movies.dump' > "$work/restore.sh"
    echo 'SELECT count(*) FROM parcel_fixture;' > "$work/$scripts/002_check.sql"
fi
docker rm -fv "$id" >/dev/null
id=""
build native
build_ms=$(( build_ms + startup_ms + $(now) - begin ))
start_and_measure native
