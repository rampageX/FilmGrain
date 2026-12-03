$ErrorActionPreference = 'Stop'
$exe = Join-Path $PSScriptRoot 'FilmGrain_Studio_Lut_Gallery_N7K4.exe'
$audit = Join-Path $PSScriptRoot 'LutGalleryCompatibilityAudit.exe'
$stamp = Get-Date -Format yyyyMMdd_HHmmss
$results = Join-Path $PSScriptRoot ('Results_Lut_Gallery_' + $stamp + '_' + [guid]::NewGuid().ToString('N').Substring(0,6))
New-Item -ItemType Directory -Path $results | Out-Null
$log = Join-Path $results 'Gallery.log'
$exitCode = 1
try {
    ('EXE SHA256=' + (Get-FileHash -LiteralPath $exe).Hash) | Set-Content -LiteralPath $log -Encoding UTF8
    $stdOut = Join-Path $results 'Audit.stdout.txt'
    $stdErr = Join-Path $results 'Audit.stderr.txt'
    $process = Start-Process -FilePath $audit -ArgumentList @(('"' + $exe + '"'), '--interactive') -NoNewWindow -Wait -PassThru -RedirectStandardOutput $stdOut -RedirectStandardError $stdErr
    $exitCode = $process.ExitCode
    Get-Content -LiteralPath $stdOut | Write-Host
    Get-Content -LiteralPath $stdErr | Write-Host
} catch {
    $_ | Out-String | Add-Content -LiteralPath $log -Encoding UTF8
} finally {
    $status = if ($exitCode -eq 0) { 'PASS' } else { 'FAIL' }
    ('STATUS=' + $status) | Add-Content -LiteralPath $log -Encoding UTF8
    $items = @(Get-ChildItem -LiteralPath $results -File | ForEach-Object FullName)
    Compress-Archive -LiteralPath $items -DestinationPath ($results + '.zip')
    Write-Host ('RESULTS=' + $results + '.zip')
    Write-Host ('STATUS=' + $status)
    Read-Host 'Press Enter to close' | Out-Null
}
exit $exitCode
