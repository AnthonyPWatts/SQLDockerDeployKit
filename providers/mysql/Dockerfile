FROM mysql:8.4

ARG SQLPARCEL_DATABASE=moviesdb
ENV MYSQL_DATABASE=${SQLPARCEL_DATABASE}
LABEL io.sqlparcel.provider="mysql"

COPY providers/mysql/scripts/*.sql /docker-entrypoint-initdb.d/
COPY providers/mysql/smoke-query.sql /usr/local/share/sqlparcel/smoke-query.sql

# First-start scripts run on a private socket before TCP is available.
HEALTHCHECK --interval=3s --timeout=5s --start-period=30s --retries=12 \
    CMD MYSQL_PWD="$MYSQL_ROOT_PASSWORD" mysql --protocol=TCP -h 127.0.0.1 -u root -D "$MYSQL_DATABASE" -e "SELECT 1" >/dev/null || exit 1
