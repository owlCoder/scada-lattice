<#
.SYNOPSIS
Exports the SC-02 simulator contract from the running API's generated Swagger document.
.EXAMPLE
./contracts/openapi/export-sc02.ps1
.EXAMPLE
./contracts/openapi/export-sc02.ps1 -Check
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

# Export only the SC-02 simulator operations from the shared API.
$selectedPaths = [ordered]@{}
$operations = @(
    @{ Path = '/api/v1/simulators/definitions'; Method = 'get' },
    @{ Path = '/api/v1/simulators/instances'; Method = 'post' },
    @{ Path = '/api/v1/simulators/instances'; Method = 'get' },
    @{ Path = '/api/v1/simulators/instances/{instanceId}'; Method = 'delete' }
)
foreach ($item in $operations) {
    $operation = $document.paths.($item.Path).($item.Method)
    if ($null -eq $operation -or $null -eq $operation.responses.'401') {
        throw "Missing operation or 401 contract: $($item.Method) $($item.Path)."
    }
    if (-not $selectedPaths.Contains($item.Path)) {
        $selectedPaths[$item.Path] = [ordered]@{}
    }
    $selectedPaths[$item.Path][$item.Method] = $operation
}
$document.paths = $selectedPaths

# Keep only the schemas these operations use, directly or through another schema.
$needed = [System.Collections.Generic.HashSet[string]]::new()
$pending = [System.Collections.Generic.Queue[string]]::new()
$pattern = '#/components/schemas/([A-Za-z0-9_.]+)'
foreach ($match in [regex]::Matches(($selectedPaths | ConvertTo-Json -Depth 100), $pattern)) {
    $pending.Enqueue($match.Groups[1].Value)
}
while ($pending.Count -gt 0) {
    $name = $pending.Dequeue()
    if (-not $needed.Add($name)) { continue }
    $schema = $document.components.schemas.$name
    if ($null -eq $schema) { throw "Missing schema: $name." }
    foreach ($match in [regex]::Matches(($schema | ConvertTo-Json -Depth 100), $pattern)) {
        $pending.Enqueue($match.Groups[1].Value)
    }
}
$schemas = [ordered]@{}
foreach ($name in ($needed | Sort-Object)) {
    $schemas[$name] = $document.components.schemas.$name
}
$document.components = [ordered]@{ schemas = $schemas }

$description = 'List simulator definitions and register, list and remove the simulator instances of a project. ' +
    'A rejected request stores nothing. The caller comes from the authenticated context, never from the body.'
$document.info = [ordered]@{
    title = 'SCADALattice SC-02 simulator API'
    description = $description
    version = '1.0.0'
}
$json = ($document | ConvertTo-Json -Depth 100).Replace("`r`n", "`n").TrimEnd() + "`n"
$outputPath = Join-Path $PSScriptRoot 'sc02.openapi.json'

if ($Check) {
    if (-not (Test-Path -LiteralPath $outputPath)) {
        throw 'SC-02 contract is missing. Run the script without -Check to export it.'
    }
    $saved = Get-Content -LiteralPath $outputPath -Raw | ConvertFrom-Json
    $savedJson = ($saved | ConvertTo-Json -Depth 100).Replace("`r`n", "`n").TrimEnd() + "`n"
    if ($savedJson -cne $json) {
        throw 'SC-02 contract differs from generated Swagger. Regenerate it without -Check.'
    }
    Write-Output 'SC-02 contract matches generated Swagger.'
}
else {
    [System.IO.File]::WriteAllText($outputPath, $json, [System.Text.UTF8Encoding]::new($false))
    Write-Output "Exported SC-02 contract to $outputPath"
}