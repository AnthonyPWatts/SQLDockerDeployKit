# Moving to SQLParcel

SQLParcel continues SQLDockerDeployKit in the same repository. The CLI is
optional. Existing scripts, image names, Dockerfiles, smoke commands, ARM
password parameter and Terraform variables still work.

## Repository

The repository moved to [AnthonyPWatts/SQLParcel](https://github.com/AnthonyPWatts/SQLParcel).
Existing clones keep their history. To update an HTTPS remote, run the
following command from the original checkout.

```sh
git remote set-url origin https://github.com/AnthonyPWatts/SQLParcel.git
```

For an SSH remote use `git@github.com:AnthonyPWatts/SQLParcel.git`. Update any
saved [ARM template URL](https://raw.githubusercontent.com/AnthonyPWatts/SQLParcel/refs/heads/main/src/azure-resource-manager-template.json)
or use the updated [Quick Deploy button](../readme.md#quicklinks).

## Registry and Azure

Both public namespaces receive the same build. Their names are independent
of the GitHub repository name. The original pull commands still work.

```sh
docker pull ghcr.io/anthonypwatts/sqldockerdeploykit/database-container:main
docker pull ghcr.io/anthonypwatts/sqldockerdeploykit/database-container-postgres:main
```

New deployments use SQLParcel. To check both pairs locally, run the helper
from the repository root. It pulls anonymously and compares image IDs.

```sh
docker pull ghcr.io/anthonypwatts/sqlparcel/database-container:main
docker pull ghcr.io/anthonypwatts/sqlparcel/database-container-postgres:main
bash scripts/check-pulls.sh
```

**Existing Azure deployments** can keep the original image reference by
setting `imageNamespace=sqldockerdeploykit` in ARM or
`-var=image_namespace=sqldockerdeploykit` in Terraform. Review the plan before
applying. A changed image reference can recreate a disposable database even
when the image content is identical. Both templates still default to SQL
Server in UK South. ARM accepts an optional `containerLocation` override.

## SQLBox

The [prototype](https://github.com/AnthonyPWatts/SQLBox) and its
[MIT notice](SQLBox-LICENSE.txt) remain separate. The public prototype listed
files. The in-progress CLI added provider selection, a temporary Docker build
context and an optional start. Use `build --start <instance>` for that workflow
or run `build` and `start` separately to reuse one image. The prototype built
without Docker's layer cache. In SQLParcel that behaviour is opt-in with
`--no-cache`. The two MoviesDB examples match `src/SQLScripts`.

The prototype's direct ADO.NET builder and integrated authentication settings
were unwired experiments. To [run scripts against an existing database](../readme.md#existing-databases),
SQLParcel uses `sqlcmd` or `psql`. SQL Server supports `--integrated`.
The local Docker workflow delegates execution and readiness to the provider
images, which also work without .NET. The old Docker templates,
fixed sleeps, embedded passwords and machine-specific launch profile are
unnecessary. Use the [local walkthrough](../readme.md#local-development)
with your original script directory and supply credentials at runtime.

## Verifying the migration

Run the [provider checks](providers.md#dialect-boundary) from a clean checkout.
Both engines should return five movies, five actors and five links. Each
isolation test also checks its index and confirms that resetting a modified
database leaves the other instance intact. The default-branch workflow checks
both public registry paths after every publication.
