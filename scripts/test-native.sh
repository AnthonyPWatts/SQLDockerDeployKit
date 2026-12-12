#!/usr/bin/env bash
# Supplied over stdin to the temporary inventory container by test-application.sh.
set -euo pipefail
cd "$(mktemp -d)"
provider=$1
connection=(--provider "$provider" --server localhost --database inventory)
if [ "$provider" = sqlserver ]; then
    connection+=(--trust-server-certificate)
    query() { sqlcmd -b -C -U SA -S localhost -d inventory -h -1 -W -Q "SET NOCOUNT ON; $1" | tr -d '\r'; }
else
    query() { psql -X -w -Atq -h localhost -U postgres -d inventory -v ON_ERROR_STOP=1 -c "$1"; }
fi

parcel() { /tmp/sqlparcel "$@" "${connection[@]}"; }
reject() {
    local expected=$1 result
    shift
    if result=$(parcel "$@" 2>&1) || [[ "$result" != *"$expected"* ]]; then
        echo "Expected failure containing $expected" >&2
        exit 1
    fi
}

mkdir 'apply stock'
echo 'UPDATE stock SET units = units * 2;' > 'apply stock/02 double.sql'
echo 'UPDATE stock SET units = units + 1;' > 'apply stock/01 add.SQL'
if [ "$provider" = sqlserver ]; then echo GO >> 'apply stock/01 add.SQL'; fi
parcel apply 'apply stock'
test "$(query 'SELECT SUM(units) FROM stock;')" = 27
parcel apply 'apply stock' --execute
test "$(query 'SELECT SUM(units) FROM stock;')" = 58
mkdir broken
echo 'SELECT * FROM missing_table_for_failure_test;' > broken/01.sql
echo 'DELETE FROM stock;' > broken/02.sql
reject '01.sql' apply broken --execute
test "$(query 'SELECT COUNT(*) FROM stock;')" = 2
if [ "$provider" = sqlserver ]; then
    reject 'Choose --user or --integrated' apply broken --integrated --user sa
else
    reject 'SQL Server options' apply broken --integrated
fi
echo "$provider native script application passed."

mkdir migrations
echo 'CREATE TABLE shipments (id int PRIMARY KEY);' > migrations/001_table.up.sql
echo 'DROP TABLE shipments;' > migrations/001_table.down.sql
echo 'INSERT INTO shipments VALUES (101);' > migrations/002_seed.up.sql
echo 'DELETE FROM shipments WHERE id = 101;' > migrations/002_seed.down.sql
if [ "$provider" = sqlserver ]; then echo GO >> migrations/001_table.up.sql; fi
reject 'rollback scripts' apply migrations --execute
parcel migrate migrations
parcel migrate migrations --execute
parcel migrate migrations --execute
test "$(query 'SELECT COUNT(*) FROM shipments;')" = 1
parcel rollback migrations
test "$(query 'SELECT COUNT(*) FROM shipments;')" = 1

cp migrations/002_seed.down.sql original
echo '-- edited' >> migrations/002_seed.down.sql
reject 'history differs' rollback migrations --execute
mv original migrations/002_seed.down.sql
parcel rollback migrations --execute
test "$(query 'SELECT COUNT(*) FROM shipments;')" = 0
parcel migrate migrations --execute
test "$(query 'SELECT COUNT(*) FROM shipments;')" = 1

# A later failing statement must leave neither the row nor a history entry.
echo 'INSERT INTO shipments VALUES (102);' > migrations/003_bad.up.sql
reject 'Missing migration pair' migrate migrations --execute
echo 'DELETE FROM shipments WHERE id = 102;' > migrations/003_bad.down.sql
if [ "$provider" = sqlserver ]; then echo GO >> migrations/003_bad.up.sql; fi
echo 'INSERT INTO shipments VALUES (101);' >> migrations/003_bad.up.sql
reject '003_bad' migrate migrations --execute
test "$(query 'SELECT COUNT(*) FROM shipments;')" = 1
echo 'INSERT INTO shipments VALUES (102);' > migrations/003_bad.up.sql
parcel migrate migrations --execute
test "$(query 'SELECT COUNT(*) FROM shipments;')" = 2
echo "$provider migration integrity and rollback passed."

# Version numbers may have gaps. Reject invalid directions before applying any SQL.
echo 'INSERT INTO shipments VALUES (110);' > migrations/010_extra.up.sql
echo 'DELETE FROM shipments WHERE id = 110;' > migrations/010_extra.down.sql
reject 'Unknown migration version' migrate migrations --to 005 --execute
reject 'Use migrate' rollback migrations --to 10 --execute
reject 'Use rollback' migrate migrations --to 001 --execute
test "$(query 'SELECT COUNT(*) FROM shipments;')" = 2
parcel migrate migrations --to 010 --execute
parcel rollback migrations --to 1
test "$(query 'SELECT COUNT(*) FROM shipments;')" = 3
parcel rollback migrations --to 1 --execute
test "$(query 'SELECT COUNT(*) FROM shipments;')" = 0
parcel migrate migrations --to 003 --execute
test "$(query 'SELECT COUNT(*) FROM shipments;')" = 2
parcel rollback migrations --to 0 --execute
parcel migrate migrations --to 001 --execute
test "$(query 'SELECT COUNT(*) FROM shipments;')" = 0
echo "$provider explicit migration targets passed."
