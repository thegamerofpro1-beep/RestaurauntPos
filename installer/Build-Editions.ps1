[CmdletBinding()]
param([switch]$SkipAppBuild)
$ErrorActionPreference = 'Stop'
foreach ($editionName in @('Standard','Online')) {
    & (Join-Path $PSScriptRoot 'Build-Installer.ps1') -Edition $editionName -SkipAppBuild:$SkipAppBuild
    if ($LASTEXITCODE -ne 0) { throw "$editionName setup failed." }
}
