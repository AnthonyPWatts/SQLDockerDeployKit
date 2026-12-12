# Moving to SQLParcel

SQLParcel continues SQLDockerDeployKit in the same repository. The CLI is
optional. Existing scripts, image names, Dockerfiles, smoke commands, ARM
password parameter and Terraform variables still work.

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
context and an optional start. SQLParcel separates build and start so the same
image can be used repeatedly. The two MoviesDB examples match `src/SQLScripts`.

The prototype's direct ADO.NET builder, connection parameters and integrated
authentication settings were unwired experiments. SQLParcel targets disposable
containers. It delegates batches, execution and readiness to the existing
provider images, which also work without .NET. The old Docker templates,
fixed sleeps, embedded passwords and machine-specific launch profile are
unnecessary. Use the [local walkthrough](../readme.md#local-development)
with your original script directory and supply credentials at runtime.

## Release checklist

1. Pass the direct Docker, CLI isolation and Azure template checks in CI.
2. Publish from the default branch. Verify anonymous pulls above for both
   engines. Check package visibility and repository access if GHCR denies a pull.
3. Before renaming the repository, check the target name again. After the
   rename replace the repository segment in both README quick-deploy URLs,
   the Actions badge and package-list link. Fetch the decoded template URL
   and compare it with the checked-in ARM JSON. Keep the image namespaces.
4. Publish the SQLBox migration link and confirm both engines work from a clean
   checkout. Retain the original source and its licence when archiving SQLBox.
