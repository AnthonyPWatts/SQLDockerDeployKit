# Exercise template generation and command dispatch without access to a real Azure CLI.
param([string] $Terraform)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$tool = (Resolve-Path "$PSScriptRoot/../cli/bin/Release/net10.0/SqlParcel.dll").Path
$dotnet = (Get-Command dotnet -CommandType Application | Select-Object -First 1).Source
$work = [IO.Directory]::CreateTempSubdirectory('sqlparcel-test-')
$previousPath = $env:PATH
$previousTrace = $env:SQLPARCEL_AZ_TRACE
$previousTerraformData = $env:TF_DATA_DIR
try {
    $file = Join-Path $work.FullName 'my database.json'
    $image = 'registry.example.org/inventory:1.0'
    & $dotnet $tool azure $image --provider postgres --output $file
    if ($LASTEXITCODE) { throw 'Render failed' }
    $arm = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
    if ($arm.parameters.databaseProvider.defaultValue -cne 'postgres' -or
        $arm.parameters.databaseImage.defaultValue -cne $image -or
        $arm.parameters.saPassword.PSObject.Properties.Name -contains 'defaultValue') { throw 'Incorrect ARM parameters' }
    & $dotnet $tool azure $image --provider sqlserver --output $file 2>$null
    if (!$LASTEXITCODE) { throw 'Overwrote existing ARM file' }
    $vars = Join-Path $work.FullName 'inventory.tfvars.json'
    $digest = 'registry.example.org/inventory@sha256:' + ('a' * 64)
    & $dotnet $tool azure $digest --provider sqlserver --output $vars --format tfvars
    if ($LASTEXITCODE) { throw 'Terraform export failed' }
    $values = Get-Content -LiteralPath $vars -Raw | ConvertFrom-Json
    if ($values.database_image -cne $digest -or $values.database_provider -cne 'sqlserver' -or
        $values.PSObject.Properties.Name -contains 'sa_password') { throw 'Incorrect Terraform export' }
    & $dotnet $tool azure 'https://registry.example.org/inventory' --provider postgres --output "$file.bad" 2>$null
    if (!$LASTEXITCODE -or (Test-Path "$file.bad")) { throw 'Accepted a URL' }

    $project = Join-Path $work.FullName 'standalone project'
    & $dotnet $tool azure $image --provider postgres --database inventory --format terraform --output $project
    if ($LASTEXITCODE) { throw 'Project export failed' }
    & $dotnet $tool azure $image --provider sqlserver --format terraform --output $project 2>$null
    if (!$LASTEXITCODE) { throw 'Overwrote an existing Terraform directory' }
    foreach ($name in 'main.tf', '.terraform.lock.hcl') {
        if ((Get-FileHash "$PSScriptRoot/../src/$name").Hash -ne (Get-FileHash "$project/$name").Hash) {
            throw "Incorrect $name in Terraform export"
        }
    }
    $inputs = Get-Content "$project/terraform.tfvars.json" -Raw | ConvertFrom-Json
    if ($inputs.database_image -cne $image -or $inputs.database_provider -cne 'postgres' -or
        $inputs.database_name -cne 'inventory' -or $inputs.PSObject.Properties.Name -contains 'sa_password') {
        throw 'Unexpected standalone project inputs'
    }
    if ($Terraform) {
        # Reuse the providers installed by the repository's read-only init.
        $env:TF_DATA_DIR = (Resolve-Path "$PSScriptRoot/../src/.terraform").Path
        Copy-Item "$PSScriptRoot/terraform-export.tftest.hcl" -Destination $project
        & $Terraform "-chdir=$project" validate -no-color
        if ($LASTEXITCODE) { throw 'Exported Terraform project validation failed' }
        & $Terraform "-chdir=$project" test -no-color
        if ($LASTEXITCODE) { throw 'Exported Terraform project test failed' }
    }

    # Only the recording stub can be resolved as az.
    $env:SQLPARCEL_AZ_TRACE = Join-Path $work.FullName 'az.log'
    if ($IsWindows) {
        Set-Content -LiteralPath (Join-Path $work.FullName 'az.cmd') -Encoding ascii -Value '@echo %*>"%SQLPARCEL_AZ_TRACE%"'
        $env:PATH = "$($work.FullName);$env:SystemRoot\System32"
    } else {
        $stub = Join-Path $work.FullName 'az'
        Set-Content -LiteralPath $stub -Value '#!/bin/sh','echo "$*" > "$SQLPARCEL_AZ_TRACE"'
        & chmod +x $stub
        $env:PATH = $work.FullName
    }
    foreach ($mode in 'what-if','deploy') {
        $subscription = [guid]::NewGuid().ToString()
        & $dotnet $tool azure $image --provider postgres --mode $mode --subscription $subscription --resource-group demo --name inventory
        if ($LASTEXITCODE) { throw "Dispatch failed for $mode" }
        $action = if ($mode -eq 'what-if') { 'what-if' } else { 'create' }
        $argsText = (Get-Content -LiteralPath $env:SQLPARCEL_AZ_TRACE -Raw).Trim()
        if ($argsText -cne "deployment group $action --subscription $subscription --resource-group demo --template-file template.json") {
            throw "Unexpected command for $mode"
        }
    }
    Write-Host 'ARM and Terraform exports and offline Azure CLI dispatch passed.'
} finally {
    $env:PATH = $previousPath
    $env:SQLPARCEL_AZ_TRACE = $previousTrace
    $env:TF_DATA_DIR = $previousTerraformData
    $work.Delete($true)
}
