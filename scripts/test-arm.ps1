$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$template = Get-Content -LiteralPath "$PSScriptRoot/../src/azure-resource-manager-template.json" -Raw | ConvertFrom-Json
$parameters = $template.parameters
$group = $template.resources[0].properties
$container = $group.containers[0].properties
$password = $container.environmentVariables[0]

if ($parameters.databaseProvider.defaultValue -cne 'sqlserver' -or
    $parameters.containerLocation.defaultValue -cne 'uksouth' -or
    $template.resources[0].location -cne "[parameters('containerLocation')]" -or
    $parameters.imageNamespace.defaultValue -cne 'sqlparcel' -or
    'sqldockerdeploykit' -cnotin $parameters.imageNamespace.allowedValues -or
    'sqlparcel' -cnotin $parameters.imageNamespace.allowedValues -or
    $parameters.saPassword.type -ine 'securestring' -or
    $template.variables.selectedProvider -cne "[variables('providerSettings')[parameters('databaseProvider')]]" -or
    $parameters.databaseImage.defaultValue -cne '' -or
    $parameters.containerGroupName.defaultValue -cne 'databasecontainergroup' -or
    $template.resources[0].name -cne "[parameters('containerGroupName')]" -or
    $container.image -cne "[if(empty(parameters('databaseImage')), variables('selectedProvider').image, parameters('databaseImage'))]" -or
    $container.ports[0].port -cne "[variables('selectedProvider').port]" -or
    $group.ipAddress.ports[0].port -cne $container.ports[0].port -or
    $password.name -cne "[variables('selectedProvider').passwordEnvironmentVariable]" -or
    $password.secureValue -cne "[parameters('saPassword')]") {
    throw 'ARM defaults or container bindings changed.'
}

foreach ($provider in 'sqlserver', 'postgres') {
    $settings = $template.variables.providerSettings.$provider
    $image, $port, $variable = if ($provider -eq 'sqlserver') {
        'database-container', 1433, 'MSSQL_SA_PASSWORD'
    } else {
        'database-container-postgres', 5432, 'POSTGRES_PASSWORD'
    }
    if ($provider -cnotin $parameters.databaseProvider.allowedValues -or
        $settings.image -cne "[format('ghcr.io/anthonypwatts/{0}/${image}:main', parameters('imageNamespace'))]" -or
        $settings.port -ne $port -or $settings.passwordEnvironmentVariable -cne $variable) {
        throw "Invalid ARM settings for $provider."
    }
    Write-Host "ARM bindings passed for $provider."
}
