# SQLParcel

[![Docker CI/CD](https://github.com/AnthonyPWatts/SQLParcel/actions/workflows/docker_ci_cd.yml/badge.svg)](https://github.com/AnthonyPWatts/SQLParcel/actions/workflows/docker_ci_cd.yml)
![SQL Server 2022](https://img.shields.io/badge/SQL%20Server-2022-CC2927)
![PostgreSQL 16](https://img.shields.io/badge/PostgreSQL-16-336791)
[![Licence: Public Domain](https://img.shields.io/badge/licence-public%20domain-brightgreen.svg)](#licence)

Build a Docker image from a directory of SQL scripts, then start as many
independent development databases as you need. Reset one after a test and
keep working in the others. SQLParcel combines SQLDockerDeployKit's SQL
Server 2022 and PostgreSQL 16 images with the directory workflow from SQLBox.
You can also [build MySQL 8.4 databases locally](providers/mysql/README.md).

| Workflow | SQL Server 2022 | PostgreSQL 16 | MySQL 8.4 |
| --- | --- | --- | --- |
| Offline example, local image, named instances, reset | Yes | Yes | Yes |
| Apply scripts inside a managed instance | Yes | Yes | Yes |
| Apply scripts to an existing server | `sqlcmd` | `psql` | — |
| Versioned migrations and rollback | Yes | Yes | — |
| Verified local snapshot | Yes | Yes | — |
| Published demo images and Azure templates | Yes | Yes | — |

Azure is the current cloud target. AWS support is deferred.

## Local development

Use Docker with Linux containers to build and run databases. The CLI can
run as a standalone executable. The resulting database image does not
require SQLParcel or .NET on the target machine.

### Get the executable

Choose a successful `main` run of [CLI downloads](https://github.com/AnthonyPWatts/SQLParcel/actions/workflows/executables.yml).
Download the artefact for your OS and processor, extract the outer ZIP,
verify the enclosed archive against its SHA-256 file, then unpack it.
These are unsigned preview builds. Each archive includes a
[first-run guide](docs/cli-quick-start.md) and runtime notices.
The workflow tests each executable
on its native runner. The executable includes the .NET runtime, so use an
updated build when the runtime receives fixes.

```powershell
# From the directory containing the archive and its checksum
$file = 'sqlparcel-win-x64.zip'
if ((Get-FileHash $file).Hash -ne (Get-Content "$file.sha256").Split(' ')[0]) { throw 'Checksum mismatch' }
Expand-Archive $file -DestinationPath ./tools
$parcel = './tools/sqlparcel.exe'
& $parcel --version
```

On Linux use `sha256sum -c sqlparcel-linux-x64.tar.gz.sha256` and
`tar -xzf sqlparcel-linux-x64.tar.gz`. On macOS use `shasum -a 256 -c`
with the matching file. Run `./sqlparcel --help` after extracting.

### Build from source

With PowerShell 7 and the .NET 10 SDK, run `pwsh -File scripts/publish-cli.ps1`
to create an archive in `cli/bin/downloads`. Use the standalone build on
machines without .NET. Teams that already install .NET 10 can build a
smaller, runtime-dependent tool. The following commands use a locally built
package. SQLParcel does not require a public NuGet feed.

```powershell
dotnet pack cli -c Release -o ./cli/bin/packages
dotnet tool install SqlParcel --version 0.1.0-preview.1 --source ./cli/bin/packages --tool-path ./cli/bin/tools
$parcel = './cli/bin/tools/sqlparcel'
```

### Try MoviesDB

Set `$parcel` to your executable or local tool path. From any working
directory, use `init` to create an editable MoviesDB example. It runs
offline and requires a new directory. If you already have SQL scripts,
skip `init` and give `build` their directory.

```powershell
& $parcel init ./movie-scripts --provider sqlserver
$env:MSSQL_SA_PASSWORD = 'Sp1!' + [guid]::NewGuid().ToString('N')
& $parcel build ./movie-scripts --provider sqlserver --tag movies:dev --start movies-a --port 0
& $parcel start movies:dev --name movies-b --port 0
& $parcel list
docker exec movies-a bash -c 'SQLCMDPASSWORD="$MSSQL_SA_PASSWORD" sqlcmd -C -S localhost -U SA -i /tmp/app/provider/smoke-query.sql'
```

The smoke query returns five movies, five actors and five links.
Each start prints its own loopback port when ready. Connect to
`127.0.0.1,<port>` as `sa` with the password in `$env:MSSQL_SA_PASSWORD`.
Use `list` to find it again after a reset. For automation, `list --json`
returns each managed instance's name, provider, state, health, image ID and
endpoint. The endpoint is null when no port is bound.

```powershell
$instances = & $parcel list --json | ConvertFrom-Json
($instances | Where-Object name -eq 'movies-a').endpoint
```

Make a change in `movies-a`, then recreate just that instance from its original image.

```powershell
& $parcel reset movies-a
& $parcel remove movies-a
& $parcel remove movies-b
```

For PostgreSQL, use the same commands with a PostgreSQL script directory
and runtime password. This example leaves the port private and queries the
database inside the container.

```powershell
& $parcel init ./movie-scripts-pg --provider postgres
& $parcel build ./movie-scripts-pg --provider postgres --tag movies:pg
$env:POSTGRES_PASSWORD = 'Pg1!' + [guid]::NewGuid().ToString('N')
& $parcel start movies:pg --name movies-pg
docker exec movies-pg psql -U postgres -d moviesdb -f /usr/local/share/sqldockerdeploykit/smoke-query.sql
& $parcel remove movies-pg
```

- Replace the example directory with a quoted path such as `"./my SQL"`.
  Top-level `.sql` files run in ordinal filename order. Use zero-padded
  names such as `001_schema.sql`, `002_seed.sql` and `003_indexes.sql`.
  SQL Server supports `GO` via `sqlcmd`. PostgreSQL uses `psql`.
  Each file gets a new connection. Include `USE` or `\connect` as needed.
- Omit `--start` to build only. With `--start`, SQLParcel uses the image ID
  from this build, even if another build moves the tag. If startup fails,
  the image remains available for a separate `start`. Add `--no-cache` to
  rebuild without reusing Docker build layers.
- Use trusted SQL only. The scripts become part of the image. Keep credentials
  and private data out of scripts you share. Supply the provider password in
  the calling environment on each start or reset. Docker administrators can
  inspect container environment variables.
- Omit `--port` to keep the database private. Use `--port 15433` for a fixed
  loopback port or `--port 0` for a dynamically assigned port, which may
  change on reset. Use `--timeout 300` to extend the 180-second readiness limit.
- **A successful reset or removal discards the selected container and its
  anonymous data volumes.** Reset uses the original image ID even if the tag moves. After
  rebuilding, use remove and start to adopt the new image. A failed start
  removes its incomplete instance. Existing unmanaged containers are refused.
- Reset checks the replacement before deleting the original. With a private
  or automatically assigned port the original keeps running during startup.
  With a fixed port, Docker must stop it first. If that reset fails, the
  original container and data remain available under the same name. Check
  your scripts before using `docker start` to recover it. SQL Server runs
  its scripts again. Retrying `sqlparcel reset` creates another fresh copy.

### Use your own database

If your scripts start with schema and seed data, have SQLParcel create the
database before running them. The name travels with the image, including
when started directly with Docker or reset on another machine.

```powershell
& $parcel build "./Order processing" --provider sqlserver --database inventory --tag inventory:dev
& $parcel build "./Order processing" --provider postgres --database inventory --tag inventory:pg
```

Use the SQL dialect of the selected engine. Names can contain up to 63 ASCII
letters, digits and underscores, beginning with a letter or underscore.
Use lower case for PostgreSQL to avoid quoted identifiers. Omit `--database`
for scripts that create their own SQL Server database or rely on PostgreSQL's
original `moviesdb` default. The bundled smoke queries are for MoviesDB only.

See the [migration guide](docs/migration.md) for SQLBox and existing Docker
users, and the [provider guide](docs/providers.md) for startup and CI checks.

### Save a database state

If you have prepared a useful test case in a SQL Server or PostgreSQL instance,
capture that single database in a new local image. For example, with the
PostgreSQL image above and `POSTGRES_PASSWORD` set in your environment, run

```powershell
& $parcel start inventory:pg --name orders
# Make the changes you want to reproduce in orders.
& $parcel snapshot orders --database inventory --tag inventory:case-42
& $parcel start inventory:case-42 --name replay --port 0
& $parcel reset replay
```

Resetting `replay` returns it to the captured state. The source stays
running. Use a new tag to keep earlier versions. SQLParcel only assigns
the requested tag after restoring the backup into a fresh private container.
`--timeout` controls how long to wait for that container to become ready.

SQL Server uses a copy-only backup with checksums and a physical consistency
check after restore. PostgreSQL uses a custom dump restored as `postgres`
without original owners or grants. Both use the bundled provider image.
Server logins, other databases and external files are outside the snapshot.

**Use synthetic data.** The image and local Docker build cache can retain
all data and secrets stored in the database. SQLParcel never pushes these
images. Keep ordinary script builds as the default for reproducible fixtures.
See the [startup measurements](docs/startup-comparison.md) for the trade-offs.

## Existing databases

### Run changes inside a managed instance

Use `--instance` to run scripts on a healthy local database without opening a
host port or installing a database client. SQLParcel uses the native client
and administrator account inside the container. Select the database explicitly
and review the scripts before executing. The preview lists files in order.

```powershell
& $parcel apply ./changes --instance orders --database inventory
& $parcel apply ./changes --instance orders --database inventory --execute
```

SQL Server and PostgreSQL also support [migrate and rollback](docs/migrations.md)
with the same target. MySQL supports `apply` only. The client receives each
file separately. Referenced local files are unavailable inside the container.

### Run changes from the host

Use `apply` to run trusted scripts with a local `sqlcmd` or `psql` installation.
The default prints the target and file order without opening a connection.

```powershell
$target = @('--provider', 'postgres', '--server', 'localhost', '--port', '5432', '--database', 'inventory', '--user', 'developer')
& $parcel apply ./changes @target
# Supply PGPASSWORD through your secret manager before executing.
& $parcel apply ./changes @target --execute
```

SQL Server uses `SQLCMDPASSWORD` with `--user`, or `--integrated` with the
current identity and an appropriately configured SQL Server client.
Use `--trust-server-certificate` only for a trusted development server with
a self-signed certificate. The default users are `sa` and `postgres`.
Use a dedicated account with only the required database permissions.

Each file runs in a separate client session. An error stops subsequent
files. Earlier changes can remain and running `apply` again repeats all
files. Native clients can execute shell commands in scripts. Review the
files and confirm the target before using `--execute`.

For repeatable upgrades, [write paired up and down migrations](docs/migrations.md).
`migrate` applies pending versions and `rollback` reverts one by default.
Use `--to 003` to stop at a specific version. Both commands preview changes
unless you pass `--execute`.

## Choose Your Path

| If you need... | Start here | Result |
| --- | --- | --- |
| A local SQL Server demo database | [Quick Start with Docker](#option-1---quick-start-with-docker) | `MoviesDB` on `localhost,1433` |
| A local PostgreSQL demo database | [PostgreSQL provider](#postgresql-provider) | `moviesdb` on `localhost:5432` |
| A local MySQL demo database | [MySQL provider](providers/mysql/README.md) | `moviesdb` on a loopback port |
| A one-click Azure demo | [ARM Quick Deploy](#option-2---quick-deploy-to-azure-with-arm-template) | Azure Container Instances with the selected provider |
| Repeatable Azure infrastructure | [Terraform deployment](#option-3---quick-deploy-with-terraform) | Provider-aware ACI deployment outputs |
| Provider internals | [Database Provider Model](docs/providers.md) | Build, smoke-test, and extension details |

## Quicklinks

[![Deploy to Azure](https://aka.ms/deploytoazurebutton)](https://portal.azure.com/#create/Microsoft.Template/uri/https%3A%2F%2Fraw.githubusercontent.com%2FAnthonyPWatts%2FSQLParcel%2Frefs%2Fheads%2Fmain%2Fsrc%2Fazure-resource-manager-template.json)

| Image | Provider | Published tag |
| --- | --- | --- |
| `database-container` | SQL Server | `ghcr.io/anthonypwatts/sqlparcel/database-container:main` |
| `database-container-postgres` | PostgreSQL | `ghcr.io/anthonypwatts/sqlparcel/database-container-postgres:main` |

The original `sqldockerdeploykit` images are still published. For existing
Azure deployments, see the [migration guide](docs/migration.md) before
applying a plan that changes the image reference.

Browse the [GitHub Container Registry package list](https://github.com/AnthonyPWatts?tab=packages&repo_name=SQLParcel)
for published image metadata.

## See It in Action

<p align="center">
  <img src="project-docs/images/screenshots/00-portfolio-overview.png" alt="SQLDockerDeployKit portfolio overview showing SQL scripts, Docker CLI usage, and a MoviesDB query" width="100%">
</p>

<table>
  <tr>
    <td width="50%">
      <a href="project-docs/images/screenshots/01-sql-script-workspace.png"><img src="project-docs/images/screenshots/01-sql-script-workspace.png" alt="Provider SQL scripts open in Visual Studio Code"></a><br>
      <sub>Provider-specific SQL stays visible and maintainable.</sub>
    </td>
    <td width="50%">
      <a href="project-docs/images/screenshots/02-cli-usage.png"><img src="project-docs/images/screenshots/02-cli-usage.png" alt="Docker CLI starting PostgreSQL and returning the 5:5:5 smoke result"></a><br>
      <sub>Pull, run, inspect, and query through the CLI.</sub>
    </td>
  </tr>
  <tr>
    <td width="50%">
      <a href="project-docs/images/screenshots/03-docker-desktop.png"><img src="project-docs/images/screenshots/03-docker-desktop.png" alt="SQL Server and PostgreSQL provider images in Docker Desktop"></a><br>
      <sub>Both database providers packaged as local Docker images.</sub>
    </td>
    <td width="50%">
      <a href="project-docs/images/screenshots/04-dbms-query-results.png"><img src="project-docs/images/screenshots/04-dbms-query-results.png" alt="SELECT query returning the MoviesDB demo rows"></a><br>
      <sub>The seeded MoviesDB queried through a familiar database client.</sub>
    </td>
  </tr>
</table>

The [complete screenshot pack](project-docs/screenshots/README.md) also includes
the provider-matrix CI smoke test and reuse notes for portfolio or article use.

## How It Fits Together

```mermaid
flowchart LR
    sqlserver["SQL Server provider<br/>src/Dockerfile<br/>MoviesDB on 1433"]
    postgres["PostgreSQL provider<br/>providers/postgres<br/>moviesdb on 5432"]
    smoke["CI smoke contract<br/>5:5:5 Movies demo rows"]
    ghcr["Published GHCR images"]
    docker["Local Docker"]
    arm["Azure ARM"]
    terraform["Terraform"]

    sqlserver --> smoke
    postgres --> smoke
    smoke --> ghcr
    ghcr --> docker
    ghcr --> arm
    ghcr --> terraform
```

## What Is Included

- Ready-to-run SQL Server and PostgreSQL demo images.
- Provider-specific bootstrap scripts, smoke queries, ports, and credentials.
- ARM and Terraform templates for Azure Container Instances demos.
- CI that builds and smoke-tests provider images before publishing from `main`.
- A provider model that keeps SQL dialect differences explicit and maintainable.

## Deployment Options
### Option 1 - Quick Start with Docker

Set the provider password in the calling shell first. The PowerShell
[local example](#local-development) generates one, or use Bash with OpenSSL.
The following commands publish the port on loopback only.

```bash
export MSSQL_SA_PASSWORD="Sp1!$(openssl rand -hex 16)"
export POSTGRES_PASSWORD="Pg1!$(openssl rand -hex 16)"
```

#### SQL Server, default provider
If you want to work with the unchanged example MoviesDB locally, pull the default SQL Server image from the GitHub Container Registry:
```shell
docker pull ghcr.io/anthonypwatts/sqlparcel/database-container:main
```

Start the container in detached mode on local port 1433.
```shell
docker run --name sqldockerdeploykit-sqlserver -d -p 127.0.0.1:1433:1433 -e MSSQL_SA_PASSWORD ghcr.io/anthonypwatts/sqlparcel/database-container:main
```

Run the SQL Server smoke query:

```shell
docker exec sqldockerdeploykit-sqlserver bash -lc 'SQLCMDPASSWORD="$MSSQL_SA_PASSWORD" sqlcmd -b -C -S localhost -U SA -i /tmp/app/provider/smoke-query.sql'
```

#### PostgreSQL provider
If you want the published PostgreSQL MoviesDB image, pull and run the PostgreSQL provider from the GitHub Container Registry:

```shell
docker pull ghcr.io/anthonypwatts/sqlparcel/database-container-postgres:main
docker run --name sqldockerdeploykit-postgres -d -p 127.0.0.1:5432:5432 -e POSTGRES_PASSWORD ghcr.io/anthonypwatts/sqlparcel/database-container-postgres:main
```

Alternatively, for provider development, build and run the PostgreSQL image locally from the repository root:

```shell
docker build -t sqldockerdeploykit-postgres -f providers/postgres/Dockerfile .
docker run --name sqldockerdeploykit-postgres -d -p 127.0.0.1:5432:5432 -e POSTGRES_PASSWORD sqldockerdeploykit-postgres
```

Run the PostgreSQL smoke query:

```shell
docker exec sqldockerdeploykit-postgres psql -U postgres -d moviesdb -f /usr/local/share/sqldockerdeploykit/smoke-query.sql
```


### Deploy your own image to Azure

Use an image you trust in a registry that Azure can pull anonymously. The
database administrator password is passed to that image at runtime. Review
the SQL content before making an image public. SQLParcel does not push local
images. Set `databaseImage` in ARM or `database_image` in Terraform to a full
reference with a tag or digest and select the matching database provider.

The CLI can generate an ARM template or a complete Terraform project offline.
Both leave the password out and refuse to overwrite an existing destination.
Replace the example reference with your published image.

```powershell
$image = 'registry.example.org/team/inventory:1.0'
& $parcel azure $image --provider postgres --output inventory.json
& $parcel azure $image --provider postgres --format terraform --database inventory --output ./inventory-azure
terraform -chdir=inventory-azure init -lockfile=readonly
terraform -chdir=inventory-azure validate
```

The generated directory includes `main.tf`, `.terraform.lock.hcl`,
`terraform.tfvars.json` and a local `.gitignore`. Terraform downloads the
locked providers during `init`. Follow the [Terraform steps](#option-3---quick-deploy-with-terraform)
for sign-in and planning. Use the generated directory in place of `src`.
Check the public network settings and resource names before applying a plan.
Keep Terraform state and saved plans private. They can contain passwords.

For an existing checkout, use `--format tfvars --output inventory.tfvars.json`
and run `terraform plan -var-file=../inventory.tfvars.json` in `src`.
In both Terraform formats, `--database` sets the connection output only.
The image determines which database is created.

For a live preview, sign in with Azure CLI and select an existing resource
group. The following command calls Azure's what-if API. Azure CLI prompts
for the missing secure password.

```powershell
$subscription = az account show --query id -o tsv
& $parcel azure $image --provider postgres --mode what-if --subscription $subscription --resource-group demo --name inventory
```

Review the preview first. Changing `--mode what-if` to `--mode deploy`
creates or updates a **billable, public** container group in UK South.
Recreating it discards data. Use an isolated group for disposable demos.

### Option 2 - Quick Deploy to Azure with ARM Template
The ARM template deploys the selected provider image to Azure Container
Instances. SQL Server remains the default provider so existing one-click
deployments continue to use the original SQL Server image, port, and
`MSSQL_SA_PASSWORD` setting.

Click the "Deploy to Azure" button below. You'll be redirected to the Azure portal.

Fill in the necessary parameters and deploy.

- For SQL Server, leave `databaseProvider` as `sqlserver`, then provide the
  `saPassword` value. The template exposes port `1433` and sets
  `MSSQL_SA_PASSWORD`.
- For PostgreSQL, set `databaseProvider` to `postgres`, then provide the
  `saPassword` value. The template exposes port `5432` and maps the password to
  `POSTGRES_PASSWORD` for the `postgres` account.

[![Deploy to Azure (ARM)](https://aka.ms/deploytoazurebutton)](https://portal.azure.com/#create/Microsoft.Template/uri/https%3A%2F%2Fraw.githubusercontent.com%2FAnthonyPWatts%2FSQLParcel%2Frefs%2Fheads%2Fmain%2Fsrc%2Fazure-resource-manager-template.json)

Azure Container Instances caveat: this template is intended for demos,
development, and smoke testing. It exposes the database port publicly and does
not configure persistent storage, private networking, TLS, firewall rules, or
backup policy. Recreating the container group recreates the database container.

---

### Option 3 - 'Quick' Deploy with Terraform
If you want to deploy a provider using Terraform for infrastructure as code,
first ensure you are authenticated with Azure.

1. Log in to your Azure account:
    ```shell
    az login
    ```

2. Set the desired subscription (if you have multiple subscriptions):
    ```shell
    az account set --subscription "<YourSubscriptionID>"
    ```

3. Verify that you are authenticated and the correct subscription is selected:
    ```shell
    az account show
    ```

   If the browser login flow is awkward in a terminal-only session, use `az login --use-device-code` instead.

Once authenticated, proceed with the Terraform steps outlined below.
1. Ensure you have [Terraform installed](https://developer.hashicorp.com/terraform/downloads) on your system.
2. Navigate to the `src` folder where the `main.tf` file is located.
3. Set `ARM_SUBSCRIPTION_ID` for the selected account. In PowerShell use
   `$env:ARM_SUBSCRIPTION_ID = az account show --query id -o tsv`.
   Supply `sa_password` when Terraform prompts or through your secret manager.
4. Initialise Terraform to download the required providers:
   ```shell
   terraform init
   ```
5. Review the execution plan to ensure the resources will be created as expected.
   SQL Server is the default provider:
   ```shell
   terraform plan
   ```
   To deploy PostgreSQL instead, set `database_provider`:
   ```shell
   terraform plan -var "database_provider=postgres"
   ```
   The `sa_password` variable name is retained for SQL Server compatibility. For
   PostgreSQL deployments it supplies `POSTGRES_PASSWORD` for the `postgres`
   account.
6. Apply the Terraform configuration to deploy the resources. For SQL Server:
   ```shell
   terraform apply
   ```
   For PostgreSQL:
   ```shell
   terraform apply -var "database_provider=postgres"
   ```
   Confirm the prompt with `yes` to proceed with the deployment.

Once the deployment is complete, Terraform outputs the selected provider, public
DNS name, endpoint, database name, and administrator username.

Example SQL Server connection details:
- Server: `<DNS_NAME>:1433`
- Authentication: SQL Server Authentication
- Username: `sa`
- Database: `MoviesDB`
- Password: the `sa_password` value supplied to Terraform.

Example PostgreSQL connection details:
- Server: `<DNS_NAME>`
- Port: `5432`
- Database: `moviesdb`
- Username: `postgres`
- Password: the `sa_password` value supplied to Terraform.

The Terraform template has the same Azure Container Instances caveat as the ARM
template: it is a public, non-durable demo/test deployment rather than a
production database architecture.

---

## Extending and Customising SQLParcel
For customisation or development:
1. Fork or clone this repository as appropriate.
2. Choose the provider you want to customise. SQL Server remains under `src` for backwards compatibility and is also represented under `providers/sqlserver`; PostgreSQL lives under `providers/postgres`.
3. Amend the provider's SQL scripts as required. Follow the `001`, `002`, `003` filename pattern. SQL Server scripts are executed by `src/entrypoint.sh` on each container start, so keep them idempotent or use fresh containers. PostgreSQL scripts are executed by the official PostgreSQL entrypoint when the data directory is first initialised.
4. Build the Docker image from the repository root. For SQL Server:
```shell
docker build -t sqldockerdeploykit -f src/Dockerfile .
```
5. Run the Docker container:
```shell
docker run --name myDatabaseContainer -d -p 127.0.0.1:1433:1433 -e MSSQL_SA_PASSWORD sqldockerdeploykit
```
6. For SQL Server, `MSSQL_SA_PASSWORD` is the preferred password environment variable. `SA_PASSWORD` remains accepted as a backwards-compatible alias.
7. For PostgreSQL, build with `providers/postgres/Dockerfile` and use `POSTGRES_PASSWORD` plus port `5432`.
8. Use or amend the provided IaC (infrastructure as code, e.g. ARM, Terraform) templates for SQL Server or PostgreSQL cloud deployments.
9. Run the CI-style smoke test before publishing or sharing a changed image:
```shell
bash scripts/smoke-test-provider.sh sqlserver sqldockerdeploykit
bash scripts/smoke-test-provider.sh postgres sqldockerdeploykit-postgres
```

---

## Connecting to the Database
### SQL Server
Connect to the default SQL Server instance using tools like SQL Server Management Studio, Azure Data Studio where available, or suitable VS Code SQL tooling:
- Server: e.g., `localhost,1433`
- Authentication: SQL Server Authentication
- Username: `sa`
- Password: the `MSSQL_SA_PASSWORD` value supplied when the container was started.

![ADS Connection](project-docs/images/ads-connected-local.png "Azure Data Studio Local Connection")

### PostgreSQL
Connect to the local PostgreSQL provider using a PostgreSQL client such as `psql`:
- Server: e.g., `localhost`
- Port: `5432`
- Database: `moviesdb`
- Username: `postgres`
- Password: the `POSTGRES_PASSWORD` value supplied when the container was started.

### SQL Server: Changing the SA Password
General instructions for changing the SA password on SQL Server:
1. Connect to your SQL Server instance using SQL Server Management Studio or another SQL client.
2. Once connected, open a new query window.
3. Run the following SQL command:
    `ALTER LOGIN sa WITH PASSWORD = 'YourNewStrongPassword!';`
    (Replace `YourNewStrongPassword!` with your desired new password. Ensure your new password adheres to SQL Server's password policy for security)
4. Execute the query to update the password.

---

## Contributing
Contributions to SQLParcel are welcome. Please fork the repository and submit a pull request with your changes.

## Licence

The SQLBox prototype has a separate [MIT notice](docs/SQLBox-LICENSE.txt).
SQLParcel implements its directory workflow independently using this project's providers.

The SQLParcel source is released into the public domain. Anyone is free to copy, modify, publish, use, compile, sell, or distribute it, for any purpose, commercial or non-commercial, and by any means.

The bundled [.NET runtime](https://github.com/dotnet/core/blob/main/license-information.md)
and the separately downloaded database images have their own terms. See the
runtime notices in the standalone archive.
