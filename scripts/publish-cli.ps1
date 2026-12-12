# Build for the host so verification exercises the actual executable in the archive.
[CmdletBinding()]
param(
    [string] $Destination = "$PSScriptRoot/../cli/bin/downloads"
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$rid = [Runtime.InteropServices.RuntimeInformation]::RuntimeIdentifier
$executable = if ($IsWindows) { 'sqlparcel.exe' } else { 'sqlparcel' }
$work = [IO.Directory]::CreateTempSubdirectory('sqlparcel-publish-')
try {
    $publish = Join-Path $work.FullName 'publish'
    $verify = Join-Path $work.FullName 'verify'
    $output = [IO.Directory]::CreateDirectory($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination))
    [void][IO.Directory]::CreateDirectory($verify)
    $extension = if ($IsWindows) { 'zip' } else { 'tar.gz' }
    $archive = Join-Path $work.FullName "sqlparcel-$rid.$extension"
    dotnet publish "$PSScriptRoot/../cli/SqlParcel.csproj" -c Release -r $rid --self-contained true `
        -p:AssemblyName=sqlparcel -p:PublishSingleFile=true -p:PublishTrimmed=true `
        -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
        -p:DebugType=None --artifacts-path "$($work.FullName)/build" -o $publish
    if ($LASTEXITCODE) { throw "Failed to publish $rid" }
    if ($IsWindows) {
        Compress-Archive -LiteralPath "$publish/$executable" -DestinationPath $archive
        Expand-Archive -LiteralPath $archive -DestinationPath $verify
    } else {
        tar -czf $archive -C $publish $executable
        if ($LASTEXITCODE) { throw 'Archive creation failed' }
        tar -xzf $archive -C $verify
        if ($LASTEXITCODE) { throw 'Extraction failed' }
    }

    # The embedded ARM template must still work after trimming and extraction.
    $version = & "$verify/$executable" --version
    if ($LASTEXITCODE -or !$version) { throw 'Missing version' }
    $template = Join-Path $verify 'inventory.json'
    & "$verify/$executable" azure example.org/team/inventory:v1 --provider postgres --output $template
    if ($LASTEXITCODE -or (Get-Content $template -Raw | ConvertFrom-Json).parameters.databaseImage.defaultValue -cne 'example.org/team/inventory:v1') {
        throw 'Extracted executable did not produce the expected template'
    }

    $project = Join-Path $verify 'terraform'
    & "$verify/$executable" azure example.org/team/inventory:v1 --provider postgres --format terraform --output $project
    if ($LASTEXITCODE -or !(Test-Path "$project/main.tf") -or !(Test-Path "$project/.terraform.lock.hcl")) {
        throw 'Missing Terraform project in extracted executable'
    }

    $examples = @{
        sqlserver = 'src/SQLScripts'
        postgres = 'providers/postgres/scripts'
        mysql = 'providers/mysql/scripts'
    }
    foreach ($provider in $examples.Keys) {
        $sample = Join-Path $verify "$provider example"
        & "$verify/$executable" init $sample --provider $provider
        if ($LASTEXITCODE) { throw "Could not create the $provider example" }
        $original = @(Get-ChildItem -LiteralPath "$PSScriptRoot/../$($examples[$provider])" -Filter '*.sql')
        if ($original.Count -ne @(Get-ChildItem -LiteralPath $sample -File).Count) {
            throw "Unexpected files in $provider example"
        }
        foreach ($file in $original) {
            $copy = Join-Path $sample $file.Name
            if ((Get-FileHash -LiteralPath $copy).Hash -ne (Get-FileHash -LiteralPath $file.FullName).Hash) {
                throw "Mismatched $provider example file $($file.Name)"
            }
        }
    }

    $hash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
    $filename = [IO.Path]::GetFileName($archive)
    Copy-Item -LiteralPath $archive -Destination $output.FullName
    Set-Content -LiteralPath (Join-Path $output.FullName "$filename.sha256") -Encoding ascii -Value "$hash  $filename"
    Write-Host "Verified SQLParcel $version in $filename"
} finally {
    $work.Delete($true)
}
