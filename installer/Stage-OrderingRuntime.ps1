[CmdletBinding()]
param([Parameter(Mandatory)][string]$Destination)
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$version = '24.23.0'
$expected = '7F8CB5585B380E593928948C25F94DEDEA987F5F5A8D51FBBF3B2A1511CC8772'
$expectedNode = '1A86B01B32F129527AAF4226C334A8F75A0D318FD021C9F05112F3B8BAC08C25'
$cache = Join-Path $PSScriptRoot 'prerequisites\node24'
New-Item -ItemType Directory -Path $cache -Force | Out-Null
$zip = Join-Path $cache "node-v$version-win-x64.zip"
if (-not (Test-Path -LiteralPath $zip)) {
    Invoke-WebRequest "https://nodejs.org/download/release/v$version/node-v$version-win-x64.zip" -OutFile $zip
}
if ((Get-FileHash -LiteralPath $zip).Hash -ne $expected) { throw 'The Node runtime archive failed SHA-256 verification.' }
$unpacked = Join-Path $cache "node-v$version-win-x64"
if (-not (Test-Path (Join-Path $unpacked 'node.exe'))) { Expand-Archive -LiteralPath $zip -DestinationPath $cache -Force }
$node = Join-Path $unpacked 'node.exe'
if ((Get-FileHash -LiteralPath $node).Hash -ne $expectedNode) { throw 'The unpacked Node executable failed SHA-256 verification.' }
if ((Get-AuthenticodeSignature -LiteralPath $node).Status -ne 'Valid') { throw 'The Node runtime Windows signature did not validate.' }
New-Item -ItemType Directory -Path $Destination -Force | Out-Null
$destinationNode = Join-Path $Destination 'node.exe'
if (-not (Test-Path -LiteralPath $destinationNode) -or (Get-FileHash -LiteralPath $destinationNode).Hash -ne $expectedNode) {
    Copy-Item -LiteralPath $node -Destination $destinationNode -Force
}
Copy-Item -LiteralPath (Join-Path $unpacked 'LICENSE') -Destination (Join-Path $Destination 'Node-LICENSE.txt') -Force
foreach ($file in @('server.mjs','package.json','README.md')) { Copy-Item -LiteralPath (Join-Path $repoRoot "online-ordering\$file") -Destination $Destination -Force }
Copy-Item -LiteralPath (Join-Path $repoRoot 'online-ordering\public') -Destination $Destination -Recurse -Force
Copy-Item -LiteralPath (Join-Path $repoRoot 'docs\LOCAL_NGROK_HOSTING.md') -Destination $Destination -Force
Write-Output 'Prepared the verified portable ordering runtime.'
