# Both SQL Server build paths use the same bootstrap and health probe.
FROM mcr.microsoft.com/mssql/server:2022-latest

ENV ACCEPT_EULA=Y
ARG SQLPARCEL_DATABASE=""
ENV SQLPARCEL_DATABASE=${SQLPARCEL_DATABASE}
ENV PATH=${PATH}:/opt/mssql-tools18/bin:/opt/mssql-tools/bin
LABEL io.sqlparcel.provider="sqlserver"

WORKDIR /tmp/app
COPY --chmod=755 src/entrypoint.sh /tmp/app/src/entrypoint.sh
COPY src/SQLScripts/*.sql /tmp/app/src/SQLScripts/
COPY providers/sqlserver/smoke-query.sql /tmp/app/provider/smoke-query.sql

USER mssql
HEALTHCHECK --interval=3s --timeout=5s --start-period=30s --retries=12 \
    CMD ["/tmp/app/src/entrypoint.sh", "healthcheck"]
ENTRYPOINT ["/tmp/app/src/entrypoint.sh"]
