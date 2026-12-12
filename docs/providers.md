# Database Provider Model

SQLParcel builds the same provider images from the [CLI](../readme.md#local-development)
or directly with Docker. The CLI embeds the provider Dockerfiles, smoke queries
and SQL Server entrypoint. It stages the selected scripts with numeric prefixes
to preserve ordinal filename order across operating systems and database locales.

## Provider Picker

| Choose | When you want | Published image |
| --- | --- | --- |
| SQL Server | The default MoviesDB demo, SQL Server tooling, or backwards-compatible repository behaviour | `ghcr.io/anthonypwatts/sqlparcel/database-container:main` |
| PostgreSQL | The same demo shape on PostgreSQL, port `5432`, and native PostgreSQL bootstrap behaviour | `ghcr.io/anthonypwatts/sqlparcel/database-container-postgres:main` |
| MySQL 8.4 | A local MySQL test database with native client delimiters | [Local builds](../providers/mysql/README.md) |

## Container Lifecycle

```mermaid
flowchart LR
    choose["Choose provider"]
    build["Build or pull image"]
    start["Start container"]
    bootstrap["Run provider bootstrap scripts"]
    ready["Wait for provider readiness"]
    smoke["Run smoke query"]
    use["Connect, demo, test, or extend"]

    choose --> build
    build --> start
    start --> bootstrap
    bootstrap --> ready
    ready --> smoke
    smoke --> use
```

Each provider should document and implement:

- image build command;
- container run command;
- credentials and environment variables;
- public port;
- readiness behaviour;
- bootstrap script location;
- smoke-query command;
- cleanup command;
- provider-specific caveats.

## Current Providers

| Provider | Image path | Port | Credentials | Bootstrap scripts | Smoke query |
| --- | --- | --- | --- | --- | --- |
| [SQL Server](../providers/sqlserver/README.md) | `src/Dockerfile` or `providers/sqlserver/Dockerfile` | `1433` | `sa` / `MSSQL_SA_PASSWORD` | `src/SQLScripts/*.sql` | `providers/sqlserver/smoke-query.sql` |
| [PostgreSQL](../providers/postgres/README.md) | `providers/postgres/Dockerfile` | `5432` | `postgres` / `POSTGRES_PASSWORD` | `providers/postgres/scripts/*.sql` | `providers/postgres/smoke-query.sql` |
| [MySQL](../providers/mysql/README.md) | `providers/mysql/Dockerfile` | `3306` | `root` / `MYSQL_ROOT_PASSWORD` | `providers/mysql/scripts/*.sql` | `providers/mysql/smoke-query.sql` |

## SQL Server Baseline

The default SQL Server provider uses `mcr.microsoft.com/mssql/server:2022-latest`.
This keeps the default image on a supported, established major version without
moving consumers to the newer SQL Server 2025 line by surprise.

Use `MSSQL_SA_PASSWORD` for new SQL Server container runs. `SA_PASSWORD` remains
accepted as a backwards-compatible alias for existing local, ARM, or Terraform
usage.

SQL Server startup is managed by `src/entrypoint.sh`. It starts SQL Server,
waits for `SELECT 1` to succeed, then runs the files in `src/SQLScripts` in
filename order. The readiness wait can be adjusted with
`SQL_READY_TIMEOUT_SECONDS` and `SQL_READY_POLL_SECONDS`.

The SQL Server bootstrap path runs on container start. The included demo scripts
are intended for fresh containers; use idempotent scripts or add a first-run
guard before combining this path with persistent storage.

Both SQL Server Dockerfiles use the same entrypoint and health probe. The
probe requires a completion marker from the current start and a successful
`SELECT 1`. An early connection while scripts are running cannot signal readiness.

## PostgreSQL Baseline

The PostgreSQL provider uses `postgres:16`. `POSTGRES_DB` is set to `moviesdb`
and `POSTGRES_USER` is set to `postgres`; callers must provide
`POSTGRES_PASSWORD`.

Bootstrap files are copied into `/docker-entrypoint-initdb.d`, so the official
PostgreSQL entrypoint runs them only when the data directory is first
initialised. The Docker `HEALTHCHECK` uses `pg_isready` over TCP to exclude
the temporary socket-only server used during initialisation.

## Cloud Deployment Templates

The ARM and Terraform templates support SQL Server and PostgreSQL. SQL Server
remains the default to preserve the original Azure deployment path. PostgreSQL
is selected explicitly with `databaseProvider=postgres` in ARM or
`database_provider=postgres` in Terraform.

| Provider | Cloud image | Public port | Secure password variable | Username | Database |
| --- | --- | --- | --- | --- | --- |
| SQL Server | `ghcr.io/anthonypwatts/sqlparcel/database-container:main` | `1433` | `MSSQL_SA_PASSWORD` | `sa` | `MoviesDB` |
| PostgreSQL | `ghcr.io/anthonypwatts/sqlparcel/database-container-postgres:main` | `5432` | `POSTGRES_PASSWORD` | `postgres` | `moviesdb` |

The Terraform variable remains named `sa_password` so existing SQL Server
automation does not break. When PostgreSQL is selected, that value is mapped to
`POSTGRES_PASSWORD`.

Set `ARM_SUBSCRIPTION_ID` in the deployment environment. A custom
`database_image` (ARM `databaseImage`) overrides the example and namespace
while retaining the selected provider's credential and port bindings.
See [deploying your own image](../readme.md#deploy-your-own-image-to-azure).

The Azure Container Instances templates are intended for demonstrations,
development, and smoke testing. They expose the database port publicly and do
not configure persistent storage, private networking, TLS, firewall rules, or
backup policy. Treat container group recreation as database recreation unless
you add an explicit persistence design.

## Dialect Boundary

Provider SQL is intentionally separate. SQL Server scripts use T-SQL features
such as `GO`, `USE`, `PRINT`, `IDENTITY`, `NVARCHAR`, and `MERGE`. PostgreSQL
uses its own database creation flow, identity syntax, lowercase object names,
and `ON CONFLICT`.

The shared contract is observable setup behaviour, not byte-for-byte SQL
compatibility:

- the container starts;
- readiness can be checked;
- bootstrap scripts run in deterministic order;
- the Movies demo data is present;
- a smoke query returns row counts for the expected tables.

CI runs `scripts/smoke-test-provider.sh` for pull requests and pushes. The smoke
test starts the image, runs the provider's smoke query, and asserts the expected
`5:5:5` Movies demo row counts.

The workflow covers:

- the legacy `src/Dockerfile`, published as
  `ghcr.io/anthonypwatts/sqlparcel/database-container:main`;
- the provider-layout SQL Server Dockerfile, smoke-tested but not published;
- the PostgreSQL provider Dockerfile, published as
  `ghcr.io/anthonypwatts/sqlparcel/database-container-postgres:main`.

MySQL runs the same checks in its own job, independent of image publication.

You can run the same smoke helper locally after building an image:

```shell
bash scripts/smoke-test-provider.sh sqlserver sqldockerdeploykit
bash scripts/smoke-test-provider.sh postgres sqldockerdeploykit-postgres
```

The helper accepts `SQLDDK_SMOKE_PASSWORD`, `SQLDDK_SMOKE_TIMEOUT_SECONDS`, and
`SQLDDK_SMOKE_POLL_SECONDS` environment variables when defaults are unsuitable.

The CI isolation tests also start two instances of one CLI-built image, check
the index and rows, mutate one database, reset it and verify its neighbour.
They compare the endpoints in `list --json` with the actual Docker bindings.
Run from the repository root with the .NET 10 SDK, PowerShell 7, Bash, OpenSSL and Docker.

```sh
dotnet build cli -c Release
bash scripts/test-instances.sh sqlserver
bash scripts/test-instances.sh postgres
bash scripts/test-instances.sh mysql
```

Validate the ARM bindings with `pwsh -File scripts/test-arm.ps1`. From `src`,
run `terraform init -backend=false`, `terraform validate` and `terraform test`.
The test plans use mock providers and do not require Azure credentials.

See the [startup comparison](startup-comparison.md) for the separate local
experiment with SQL Server backups and PostgreSQL dumps.

## Adding Another Provider

Add a new folder under `providers/<engine>` with the provider's Dockerfile,
bootstrap scripts, smoke query, README, readiness behaviour, and cleanup notes.
Keep the SQL dialect native to that engine, and update this document plus the CI
image matrix when the provider is ready to build.

Avoid adding a cross-provider SQL abstraction unless the project has a real
consumer need for it. The first portability goal is repeatable container setup,
not identical SQL commands.
