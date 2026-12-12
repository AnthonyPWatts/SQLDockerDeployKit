FROM postgres:16

ARG SQLPARCEL_DATABASE=moviesdb
ENV POSTGRES_DB=${SQLPARCEL_DATABASE}
ENV POSTGRES_USER=postgres
LABEL io.sqlparcel.provider="postgres"

COPY providers/postgres/scripts/*.sql /docker-entrypoint-initdb.d/
COPY providers/postgres/smoke-query.sql /usr/local/share/sqldockerdeploykit/smoke-query.sql

# The temporary server used for initialisation accepts Unix sockets only.
HEALTHCHECK --interval=3s --timeout=5s --start-period=10s --retries=12 \
    CMD pg_isready -h 127.0.0.1 -U "$POSTGRES_USER" -d "$POSTGRES_DB" || exit 1
