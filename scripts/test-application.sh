#!/usr/bin/env bash
# From the repository root after dotnet build cli -c Release.
set -euo pipefail
export MSYS_NO_PATHCONV=1
provider="${1:?Specify sqlserver, postgres or mysql}"
work=$(mktemp -d)
if command -v cygpath >/dev/null; then work=$(cygpath -m "$work"); fi
name="sqlparcel-app-$provider-$$-$RANDOM"
image="$name:dev"
snapshot="$name:snapshot"
copy="$name-copy"
export MSSQL_SA_PASSWORD="Sp1!$(openssl rand -hex 16)"
export POSTGRES_PASSWORD="$MSSQL_SA_PASSWORD"
export MYSQL_ROOT_PASSWORD="$MSSQL_SA_PASSWORD"

parcel() {
    if [ -n "${SQLPARCEL_EXE:-}" ]; then
        "$SQLPARCEL_EXE" "$@"
    else
        dotnet cli/bin/Release/net10.0/SqlParcel.dll "$@"
    fi
}
cleanup() {
    parcel remove "$name" >/dev/null 2>&1 || true
    parcel remove "$copy" >/dev/null 2>&1 || true
    docker image rm "$image" "$snapshot" >/dev/null 2>&1 || true
    rm -rf -- "$work"
}
trap cleanup EXIT

query() {
    if [ "$provider" = sqlserver ]; then
        SQLCMDPASSWORD="$MSSQL_SA_PASSWORD" docker exec -e SQLCMDPASSWORD "$name" \
            sqlcmd -b -C -U SA -S localhost -d inventory -h -1 -W -Q "SET NOCOUNT ON; $1" | tr -d '\r'
    elif [ "$provider" = mysql ]; then
        MYSQL_PWD="$MYSQL_ROOT_PASSWORD" docker exec -e MYSQL_PWD "$name" mysql -u root -D inventory -BN -e "$1" | tr -d '\r'
    else
        docker exec "$name" psql -X -v ON_ERROR_STOP=1 -U postgres -d inventory -Atq -c "$1" | tr -d '\r'
    fi
}

mkdir "$work/Order processing"
echo 'CREATE TABLE stock (sku int PRIMARY KEY, units int NOT NULL);' > "$work/Order processing/001.sql"
echo 'INSERT INTO stock VALUES (1, 20), (2, 7);' > "$work/Order processing/002.sql"
if [ "$provider" = mysql ]; then
    cat > "$work/Order processing/003.sql" <<'SQL'
DELIMITER //
CREATE PROCEDURE check_stock()
BEGIN
    SELECT SUM(units) FROM stock;
END//
DELIMITER ;
SQL
    if parcel build "$work/Order processing" --provider mysql --database MySQL --tag "$image"; then
        echo "System database accepted" >&2
        exit 1
    fi
fi
if parcel build "$work/Order processing" --provider "$provider" --database 'bad;name' --tag "$image"; then
    echo "Invalid database accepted" >&2
    exit 1
fi
parcel build "$work/Order processing" --provider "$provider" --database inventory --tag "$image"
parcel start "$image" --name "$name"
test "$(query 'SELECT SUM(units) FROM stock;')" = 27
query 'UPDATE stock SET units = 0 WHERE sku = 1;'
test "$(query 'SELECT SUM(units) FROM stock;')" = 7
if [ "$provider" = mysql ]; then
    test "$(query 'CALL check_stock();')" = 7
    if parcel snapshot "$name" --database inventory --tag "$snapshot" > "$work/failure" 2>&1; then
        echo 'MySQL snapshot unexpectedly accepted' >&2
        exit 1
    fi
    grep -Fq 'Snapshots are unavailable for mysql' "$work/failure"
elif [ -z "${SQLPARCEL_LINUX_CLI:-}" ]; then
    original=$(docker image inspect -f '{{.Id}}' "$image")
    if parcel snapshot "$name" --database missing_source --tag "$image" > "$work/failure" 2>&1; then
        echo "Missing database accepted" >&2
        exit 1
    fi
    test "$(docker image inspect -f '{{.Id}}' "$image")" = "$original"
    parcel snapshot "$name" --database inventory --tag "$snapshot"
    [[ "$(docker image inspect --format '{{json .Config.Env}}' "$snapshot")" != *"$MSSQL_SA_PASSWORD"* ]]
    parcel start "$snapshot" --name "$copy"
    test "$(name="$copy" query 'SELECT SUM(units) FROM stock;')" = 7
    name="$copy" query 'UPDATE stock SET units = 40;'
    test "$(query 'SELECT SUM(units) FROM stock;')" = 7
    parcel reset "$copy"
    test "$(name="$copy" query 'SELECT SUM(units) FROM stock;')" = 7
    parcel remove "$copy"
fi
parcel reset "$name"
test "$(query 'SELECT SUM(units) FROM stock;')" = 27
if [ "$provider" != mysql ] && [ -n "${SQLPARCEL_LINUX_CLI:-}" ]; then
    # Use the real client included in the disposable database container.
    docker cp "$SQLPARCEL_LINUX_CLI" "$name:/tmp/sqlparcel"
    docker exec -u root "$name" chmod 755 /tmp/sqlparcel
    SQLCMDPASSWORD="$MSSQL_SA_PASSWORD" PGPASSWORD="$POSTGRES_PASSWORD" \
        docker exec -i -e SQLCMDPASSWORD -e PGPASSWORD "$name" bash -s -- "$provider" < scripts/test-native.sh
fi
echo "$provider application database passed."
