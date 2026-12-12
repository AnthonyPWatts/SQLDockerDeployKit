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
