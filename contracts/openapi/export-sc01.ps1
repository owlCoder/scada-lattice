<#
.SYNOPSIS
Exports the SC-01 contract from the running API's generated Swagger document.
.EXAMPLE
./contracts/openapi/export-sc01.ps1
.EXAMPLE
./contracts/openapi/export-sc01.ps1 -Check
#>
[CmdletBinding()]
param(
    [uri]$SwaggerUri = 'http://localhost:5248/swagger/v1/swagger.json',
    [switch]$Check
)

$ErrorActionPreference = 'Stop'
$document = Invoke-RestMethod -Uri $SwaggerUri -TimeoutSec 15
if (-not $document.openapi -or -not $document.components.schemas) {
    throw 'The endpoint did not return an OpenAPI document.'
}

# Export only the SC-01 project operations from the shared API.
$selectedPaths = [ordered]@{}
$operations = @(
    @{ Path = '/api/v1/projects'; Method = 'post' },
    @{ Path = '/api/v1/projects'; Method = 'get' },
    @{ Path = '/api/v1/projects/{id}'; Method = 'get' },
    @{ Path = '/api/v1/projects/{id}/copy'; Method = 'post' },
    @{ Path = '/api/v1/projects/{id}/export'; Method = 'get' },
    @{ Path = '/api/v1/projects/import'; Method = 'post' }
)
foreach ($item in $operations) {
    $operation = $document.paths.($item.Path).($item.Method)
    if ($null -eq $operation -or $null -eq $operation.responses.'503') {
        throw "Missing operation or 503 contract: $($item.Method) $($item.Path)."
    }
    if ($item.Method -eq 'post') {
        $key = @($operation.parameters | Where-Object { $_.name -eq 'Idempotency-Key' -and $_.in -eq 'header' })
        if ($key.Count -ne 1 -or -not $key[0].required) {
            throw "Missing required Idempotency-Key contract: $($item.Path)."
        }
    }
    if (-not $selectedPaths.Contains($item.Path)) {
        $selectedPaths[$item.Path] = [ordered]@{}
    }
    $selectedPaths[$item.Path][$item.Method] = $operation
}
$document.paths = $selectedPaths
$json = ($document | ConvertTo-Json -Depth 100).Replace("`r`n", "`n").TrimEnd() + "`n"
$outputPath = Join-Path $PSScriptRoot 'sc01.openapi.json'

if ($Check) {
    if (-not (Test-Path -LiteralPath $outputPath)) {
        throw 'SC-01 contract is missing. Run the script without -Check to export it.'
    }
    $saved = Get-Content -LiteralPath $outputPath -Raw | ConvertFrom-Json
    $savedJson = ($saved | ConvertTo-Json -Depth 100).Replace("`r`n", "`n").TrimEnd() + "`n"
    if ($savedJson -cne $json) {
        throw 'SC-01 contract differs from generated Swagger. Regenerate it without -Check.'
    }
    Write-Output 'SC-01 contract matches generated Swagger.'
}
else {
    [System.IO.File]::WriteAllText($outputPath, $json, [System.Text.UTF8Encoding]::new($false))
    Write-Output "Exported SC-01 contract to $outputPath"
}
