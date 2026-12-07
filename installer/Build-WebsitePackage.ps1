[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$sourceDirectory = Join-Path $repoRoot 'online-ordering'
$packagePath = Join-Path $repoRoot 'output\installer\Hitech_OnlineOrdering_Server_14.1.5.22.zip'
$approvedFiles = @('README.md','LOCAL_NGROK_HOSTING.md','package.json','server.mjs','Dockerfile','compose.yaml','Caddyfile','.dockerignore','.env.example','public\index.html','public\app.js','public\style.css','public\bg-pattern.svg','public\default-logo.svg','public\hero-art.jpg')
New-Item -ItemType Directory -Path (Split-Path -Parent $packagePath) -Force | Out-Null
Add-Type -AssemblyName System.IO.Compression
$stream = [IO.File]::Open($packagePath, [IO.FileMode]::Create, [IO.FileAccess]::Write)
try {
    $archive = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Create, $true)
    try {
        foreach ($relativePath in $approvedFiles) {
            $entry = $archive.CreateEntry($relativePath.Replace('\','/'), [IO.Compression.CompressionLevel]::Optimal)
            $sourcePath = if ($relativePath -eq 'LOCAL_NGROK_HOSTING.md') { Join-Path $repoRoot 'docs\LOCAL_NGROK_HOSTING.md' } else { Join-Path $sourceDirectory $relativePath }
            $inputStream = [IO.File]::OpenRead($sourcePath)
            $outputStream = $entry.Open()
            try { $inputStream.CopyTo($outputStream) } finally { $outputStream.Dispose(); $inputStream.Dispose() }
        }
    } finally { $archive.Dispose() }
} finally { $stream.Dispose() }
$hash = Get-FileHash -LiteralPath $packagePath -Algorithm SHA256
"$($hash.Hash)  $([IO.Path]::GetFileName($packagePath))" | Set-Content -LiteralPath "$packagePath.sha256" -Encoding ascii
Get-Item -LiteralPath $packagePath | Select-Object FullName,Length
