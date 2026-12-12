#!/usr/bin/env bash
# Run after dotnet build cli -c Release, from the repository root.
set -euo pipefail
export MSYS_NO_PATHCONV=1
provider="${1:?Specify sqlserver, postgres or mysql}"
case "$provider" in
    sqlserver)
        index_sql=$'USE MoviesDB;\nGO\nCREATE INDEX ix_parcel_title ON Movies(Title);\nGO'
        check_sql="SELECT CONCAT((SELECT COUNT(*) FROM Movies), ':', (SELECT COUNT(*) FROM Actors), ':', (SELECT COUNT(*) FROM MoviesActors), ':', (SELECT COUNT(*) FROM sys.indexes WHERE object_id=OBJECT_ID('Movies') AND name='ix_parcel_title'));"
        mutate="INSERT INTO Movies (Title, ReleaseYear) VALUES ('Private change', 2026);"
        ;;
    postgres)
        index_sql='CREATE INDEX ix_parcel_title ON movies(title);'
        check_sql="SELECT concat_ws(':', (SELECT count(*) FROM movies), (SELECT count(*) FROM actors), (SELECT count(*) FROM movie_actors), (SELECT count(*) FROM pg_indexes WHERE tablename='movies' AND indexname='ix_parcel_title'));"
        mutate="INSERT INTO movies (title, release_year) VALUES ('Private change', 2026);"
        ;;
    mysql)
        index_sql='CREATE INDEX ix_parcel_title ON movies(title);'
        check_sql="SELECT concat_ws(':', (SELECT count(*) FROM movies), (SELECT count(*) FROM actors), (SELECT count(*) FROM movie_actors), (SELECT count(*) FROM information_schema.statistics WHERE table_schema=DATABASE() AND table_name='movies' AND index_name='ix_parcel_title'));"
        mutate="INSERT INTO movies (title, release_year) VALUES ('Private change', 2026);"
        ;;
    *) exit 2 ;;
esac

work=$(mktemp -d)
prefix="sqlparcel-$provider-$$-$RANDOM"
image="$prefix:movies"
first="$prefix-first"
second="$prefix-second"
other="$prefix-other"
other_id=""
export MSSQL_SA_PASSWORD="Sp1!$(openssl rand -hex 16)"
export POSTGRES_PASSWORD="$MSSQL_SA_PASSWORD"
export MYSQL_ROOT_PASSWORD="$MSSQL_SA_PASSWORD"

parcel() {
    dotnet cli/bin/Release/net10.0/SqlParcel.dll "$@"
}

cleanup() {
    for name in "$first" "$second" "$prefix-bad"; do
        parcel remove "$name" >/dev/null 2>&1 || true
    done
    if [ -n "$other_id" ]; then docker rm -fv "$other_id" >/dev/null; fi
    docker image rm "$image" "$prefix:bad" >/dev/null 2>&1 || true
    rm -rf -- "$work"
}
trap cleanup EXIT

reject() {
    local expected="$1" message
    shift
    if message=$(parcel "$@" 2>&1) || [[ "$message" != *"$expected"* ]]; then
        echo "Expected '$expected' from $* but got: $message" >&2
        exit 1
    fi
}

query() {
    if [ "$provider" = sqlserver ]; then
        SQLCMDPASSWORD="$MSSQL_SA_PASSWORD" docker exec -e SQLCMDPASSWORD "$1" \
            sqlcmd -b -C -S localhost -U SA -d MoviesDB -W -h -1 -Q "SET NOCOUNT ON; $2" | tr -d '\r'
    elif [ "$provider" = mysql ]; then
        MYSQL_PWD="$MYSQL_ROOT_PASSWORD" docker exec -e MYSQL_PWD "$1" mysql -u root -D moviesdb -BN -e "$2" | tr -d '\r'
    else
        docker exec "$1" psql -X -v ON_ERROR_STOP=1 -U postgres -d moviesdb -Atq -c "$2" | tr -d '\r'
    fi
}

assert_data() {
    local actual
    actual=$(query "$1" "$check_sql")
    if [ "$actual" != "$2" ]; then
        echo "Expected $2 on $1, got $actual" >&2
        exit 1
    fi
}

if command -v cygpath >/dev/null; then work=$(cygpath -m "$work"); fi
source_dir="$work/Movies example"
parcel init "$source_dir" --provider "$provider"
scripts="$work/My SQL scripts"
mkdir "$scripts"
reject "No SQL scripts" build "$scripts" --provider "$provider" --tag "$image"
# Create the last script first, and put invalid SQL outside the allowed input set.
printf '%s\n' "$index_sql" > "$scripts/003 title index.SQL"
cp "$source_dir"/*.sql "$scripts/"
echo 'local changes' > "$source_dir/002_seed_data.sql"
reject 'Choose a new directory' init "$source_dir" --provider "$provider"
grep -Fxq 'local changes' "$source_dir/002_seed_data.sql"
mkdir "$scripts/ignored"
echo 'invalid SQL' > "$scripts/ignored/004.sql"
echo 'invalid SQL' > "$scripts/notes.txt"
reject 'Unexpected option --port' build "$scripts" --provider "$provider" --tag "$image" --port 0
reject 'Docker container name' build "$scripts" --provider "$provider" --tag "$image" --start 'bad name'
(unset MSSQL_SA_PASSWORD SA_PASSWORD POSTGRES_PASSWORD MYSQL_ROOT_PASSWORD
 reject 'in the environment' build "$scripts" --provider "$provider" --tag "$image" --start "$first")
test -z "$(docker image ls -q "$image")"
parcel build "$scripts" --provider "$provider" --tag "$image" --start "$first" --port 0 --no-cache
test "$(docker inspect -f '{{.Image}}' "$first")" = "$(docker image inspect -f '{{.Id}}' "$image")"
other_id=$(docker create --name "$other" --volume /sentinel "$image")
volume=$(docker inspect -f '{{range .Mounts}}{{if eq .Destination "/sentinel"}}{{.Name}}{{end}}{{end}}' "$other_id")
reject "not a SQLParcel instance" reset "$other"
reject "not a SQLParcel instance" remove "$other"
reject "already in use" start "$image" --name "$other"
reject "did not become ready" start "$image" --name "$second" --timeout 1

parcel start "$image" --name "$second"
[[ "$(docker port "$first")" == *'127.0.0.1:'* ]]
test -z "$(docker port "$second")"
second_id=$(docker inspect -f '{{.Id}}' "$second")
test "$(docker inspect -f '{{.Image}}' "$first")" = "$(docker inspect -f '{{.Image}}' "$second")"
assert_data "$first" 5:5:5:1
assert_data "$second" 5:5:5:1
parcel list --json | pwsh -NoProfile -File scripts/test-list.ps1 "$first" "$second" "$other" "$provider"
query "$first" "$mutate"
assert_data "$first" 6:5:5:1
assert_data "$second" 5:5:5:1

# Missing runtime credentials must be caught before reset discards data.
(unset MSSQL_SA_PASSWORD SA_PASSWORD POSTGRES_PASSWORD MYSQL_ROOT_PASSWORD; reject "in the environment" reset "$first")
first_id=$(docker inspect -f '{{.Id}}' "$first")
reject "did not become ready" reset "$first" --timeout 1
reject "did not become ready" reset "$second" --timeout 1
test "$first_id" = "$(docker inspect -f '{{.Id}}' "$first")"
assert_data "$first" 6:5:5:1
assert_data "$second" 5:5:5:1
parcel reset "$first"
assert_data "$first" 5:5:5:1
[[ "$(docker port "$first")" == *'127.0.0.1:'* ]]
test "$second_id" = "$(docker inspect -f '{{.Id}}' "$second")"
endpoint=$(docker port "$first" | awk '/127\.0\.0\.1:/ {print $NF}')
parcel remove "$first"
assert_data "$second" 5:5:5:1
parcel remove "$second"

# A fixed port cannot serve both containers at once. Retain the stopped original
# on failure, then retry from the original image without replaying the old scripts.
parcel start "$image" --name "$first" --port "${endpoint##*:}"
first_id=$(docker inspect -f '{{.Id}}' "$first")
query "$first" "$mutate"
reject "may be stopped" reset "$first" --timeout 1
test "$first_id" = "$(docker inspect -f '{{.Id}}' "$first")"
test "$(docker inspect -f '{{.State.Status}}' "$first")" = exited
parcel reset "$first"
test "$first_id" != "$(docker inspect -f '{{.Id}}' "$first")"
[[ "$(docker port "$first")" == *"$endpoint" ]]
assert_data "$first" 5:5:5:1
parcel remove "$first"
test -z "$(docker ps -aq --filter "label=io.sqlparcel.instance=$first")"

echo 'SELECT * FROM missing_table_for_failure_test;' > "$scripts/004 broken.sql"
parcel build "$scripts" --provider "$provider" --tag "$prefix:bad"
reject "004 broken.sql" start "$prefix:bad" --name "$prefix-bad"
test -z "$(docker ps -aq --filter "name=^/$prefix-bad$")"
test "$other_id" = "$(docker inspect -f '{{.Id}}' "$other")"
docker volume inspect "$volume" >/dev/null
echo "$provider passed isolation, index, reset, error and ownership checks."
