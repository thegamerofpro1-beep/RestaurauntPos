[CmdletBinding()]
param([string]$SourceRoot = (Join-Path $PSScriptRoot '..\..\src\RestaurantPOS14\RestaurantPOS14'))
$ErrorActionPreference = 'Stop'
$issues = [System.Collections.Generic.List[string]]::new()
$files = @(Get-ChildItem -LiteralPath $SourceRoot -Recurse -Filter *.vb)
$reportScopes = 0
$runtimeFonts = 0
foreach ($file in $files) {
    $method = ''
    $lineNumber = 0
    foreach ($line in Get-Content -LiteralPath $file.FullName) {
        $lineNumber++
        if ($line -match '^\s*(?:(?:Private|Public|Protected|Friend|Shared|Overrides|Overridable|Async|Iterator|Static|NotOverridable|MustOverride|Shadows|Overloads)\s+)+(?:Sub|Function)\s+(\w+)') { $method = $Matches[1] }
        $location = $file.Name + ':' + $lineNumber
        if ($line -match '\.Controls\.Clear\(') { $issues.Add($location + ' clears controls without disposal') }
        if ($line -match '^\s*Private (UserButtons|UserBtn) As ') { $issues.Add($location + ' retains historical dynamic controls') }
        if ($line -match 'Image\.FromFile\(') { $issues.Add($location + ' retains an image file lock') }
        if ($line -match '^\s*Private Shared __ENCList As .*WeakReference\)\s*$') { $issues.Add($location + ' has an uninitialized form registry') }
        if ($line -match '^\s*Dim \w+ As RestaurantPOS14\.rpt\w+ = New ') { $issues.Add($location + ' allocates an unscoped report') }
        if ($line -match '^\s*Using \w+ As RestaurantPOS14\.rpt\w+ = New ') { $reportScopes++ }
        if ($method -ne 'InitializeComponent' -and $line -match 'New (?:System\.Drawing\.)?Font\(') {
            $runtimeFonts++
            if ($line -notmatch 'ImageResources\.SetFont\(|^\s*Using ') { $issues.Add($location + ' runtime font lacks explicit ownership') }
        }
        if ($line -match 'New System\.Windows\.Forms\.Timer\(\)') { $issues.Add($location + ' creates an unowned UI timer') }
        if ($line -match '^\s*Dim \w+ As System\.Drawing\.(?:SolidBrush|Pen|StringFormat|Printing.PrintDocument) = New ') { $issues.Add($location + ' creates an unscoped drawing/printing resource') }
    }
}
if ($issues.Count -gt 0) {
    $issues | ForEach-Object { Write-Output $_ }
    throw ('Resource ownership audit failed: ' + $issues.Count + ' issue(s).')
}
Write-Output ('PASS|ResourceOwnershipAudit|Files=' + $files.Count + '|ReportScopes=' + $reportScopes + '|OwnedRuntimeFonts=' + $runtimeFonts + '|Issues=0')
