[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$output = Join-Path $root 'output\sql2008-win11-fix'
[void](New-Item -ItemType Directory -Path $output -Force)
$archive = Join-Path $output 'ps2DLC.zip'
$expected = 'D9812E7BE1F72FF49D73F3179E207AA0000852D9D0EFD92455AD376FAD5D9B7C'
if (-not (Test-Path -LiteralPath $archive)) {
    Invoke-WebRequest 'https://download.microsoft.com/download/2b37839b-e146-465a-a78c-c9066609c553/ps2DLC.zip' -OutFile $archive
}
if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $expected) { throw 'Microsoft payload hash mismatch. Do not build from an unexpected archive.' }
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$legacyCompiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v2.0.50727\csc.exe'
$extracted = Join-Path $output 'official-package'
Expand-Archive -LiteralPath $archive -DestinationPath $extracted -Force
$binaries = Join-Path $extracted 'ps2DLC\Binaries\amd64'
foreach ($dll in Get-ChildItem -LiteralPath $binaries -Filter *.dll) {
    if ((Get-AuthenticodeSignature -LiteralPath $dll.FullName).Status -ne 'Valid') { throw ('Microsoft AMD64 assembly signature did not validate: ' + $dll.Name) }
}
$probe = Join-Path $output 'LegacyPowerShellProbe.exe'
& $legacyCompiler /nologo /target:exe /platform:x64 ('/out:' + $probe) ('/reference:' + (Join-Path $binaries 'System.Management.Automation.dll')) (Join-Path $PSScriptRoot 'LegacyPowerShellProbe.cs')
if ($LASTEXITCODE -ne 0) { throw 'The CLR 2 runtime probe could not compile. Install .NET 3.5 on the build PC.' }
$probeX86 = Join-Path $output 'LegacyPowerShellProbeX86.exe'
$legacyCompilerX86 = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v2.0.50727\csc.exe'
& $legacyCompilerX86 /nologo /target:exe /platform:x86 ('/out:' + $probeX86) ('/reference:' + (Join-Path $binaries 'System.Management.Automation.dll')) (Join-Path $PSScriptRoot 'LegacyPowerShellProbe.cs')
if ($LASTEXITCODE -ne 0) { throw 'The x86 CLR 2 runtime probe could not compile.' }
$target = Join-Path $output 'Fix-SQL2008R2-Windows11.exe'
$refs = @('System.dll','System.Core.dll','System.Windows.Forms.dll','System.EnterpriseServices.dll','System.IO.Compression.dll','System.IO.Compression.FileSystem.dll') | ForEach-Object { '/reference:' + $_ }
& $compiler /nologo /target:exe /platform:x64 /optimize+ ('/out:' + $target) $refs ('/resource:' + $archive + ',OfficialPs2Payload') ('/resource:' + $probe + ',LegacyPowerShellProbe') ('/resource:' + $probeX86 + ',LegacyPowerShellProbeX86') (Join-Path $PSScriptRoot 'FixSql2008PowerShell.cs')
if ($LASTEXITCODE -ne 0) { throw 'Compatibility helper compilation failed.' }
& $target --self-test
if ($LASTEXITCODE -ne 0) { throw 'Embedded compatibility payload failed validation.' }
$bootstrap = Join-Path $output 'SqlExpressBootstrap.exe'
$bootstrapRefs = @('System.dll','System.Core.dll','System.Data.dll','System.ServiceProcess.dll') | ForEach-Object { '/reference:' + $_ }
& $compiler /nologo /target:exe /platform:x64 /optimize+ ('/out:' + $bootstrap) $bootstrapRefs (Join-Path $PSScriptRoot 'SqlExpressBootstrap.cs')
if ($LASTEXITCODE -ne 0) { throw 'SQL bootstrapper compilation failed.' }
& $bootstrap --self-test
if ($LASTEXITCODE -ne 0) { throw 'SQL preservation-policy validation failed.' }
$hash = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash
($hash + '  ' + [IO.Path]::GetFileName($target)) | Set-Content -LiteralPath ($target + '.sha256') -Encoding ascii
Get-Item -LiteralPath $target | Select-Object FullName,Length
