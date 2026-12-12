# Read list --json from the CLI while both test instances are alive.
param(
    [Parameter(Mandatory)][string] $First,
    [Parameter(Mandatory)][string] $Second,
    [Parameter(Mandatory)][string] $Other,
    [Parameter(Mandatory)][string] $Provider
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$raw = [Console]::In.ReadToEnd()
if ($raw.Contains($env:MSSQL_SA_PASSWORD)) { throw 'List contained a runtime password' }
$instances = @($raw | ConvertFrom-Json)
$published = @($instances | Where-Object name -CEQ $First)
$privateInstance = @($instances | Where-Object name -CEQ $Second)
if ($published.Count -ne 1 -or $privateInstance.Count -ne 1 -or $Other -cin $instances.name) {
    throw 'Unexpected managed instance set'
}
foreach ($item in $published[0], $privateInstance[0]) {
    if ($item.provider -cne $Provider -or $item.health -cne 'healthy' -or $item.state -cne 'running') {
        throw "Wrong status for $($item.name)"
    }
    if ($item.imageId -ne (docker inspect --format '{{.Image}}' $item.name)) {
        throw "Wrong image ID for $($item.name)"
    }
}
$actual = (docker port $First) -split ' -> ' | Select-Object -Last 1
if ($actual -notmatch '^127\.0\.0\.1:\d+$' -or $published[0].endpoint -ne $actual -or $null -ne $privateInstance[0].endpoint) {
    throw 'Endpoints do not match Docker bindings'
}
