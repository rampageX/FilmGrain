param(
    [string]$Python = '',
    [string]$Ffmpeg = '',
    [string]$NvencC = '',
    [string]$Output = ''
)
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$exe = Join-Path $here 'FilmGrain_Studio_RL_R21_PXQ7.exe'
$runner = Join-Path $here 'tests\route_liberation\r21_pc_levels.py'

function Select-File([string]$Title, [string]$Filter, [string]$InitialDirectory) {
    Add-Type -AssemblyName System.Windows.Forms
    $dialog = New-Object System.Windows.Forms.OpenFileDialog
    $dialog.Title = $Title
    $dialog.Filter = $Filter
    $dialog.CheckFileExists = $true
    $dialog.Multiselect = $false
    if ($InitialDirectory -and (Test-Path -LiteralPath $InitialDirectory -PathType Container)) {
        $dialog.InitialDirectory = $InitialDirectory
    }
    if ($dialog.ShowDialog() -ne [System.Windows.Forms.DialogResult]::OK) {
        throw ('Cancelled: ' + $Title)
    }
    return $dialog.FileName
}

if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) { throw ('Missing R21 test executable: ' + $exe) }
if (-not (Test-Path -LiteralPath $runner -PathType Leaf)) { throw ('Missing R21 Python runner: ' + $runner) }

if ([string]::IsNullOrWhiteSpace($Python) -or -not (Test-Path -LiteralPath $Python -PathType Leaf)) {
    $preferredPython = 'D:\msys64\ucrt64\bin\python.exe'
    if (Test-Path -LiteralPath $preferredPython -PathType Leaf) {
        $Python = $preferredPython
    } else {
        $command = Get-Command python.exe -ErrorAction SilentlyContinue
        if ($command) { $Python = $command.Source }
        else { $Python = Select-File 'Select Python 3 executable' 'Python|python.exe|Executable|*.exe' 'D:\msys64\ucrt64\bin' }
    }
}

if ([string]::IsNullOrWhiteSpace($Ffmpeg) -or -not (Test-Path -LiteralPath $Ffmpeg -PathType Leaf)) {
    $preferredFfmpeg = 'E:\EnCoder\FFMpeg\x64\bin\ffmpeg.exe'
    if (Test-Path -LiteralPath $preferredFfmpeg -PathType Leaf) {
        $Ffmpeg = $preferredFfmpeg
    } else {
        $Ffmpeg = Select-File 'Select FFmpeg Stable 9.x executable' 'FFmpeg|ffmpeg.exe|Executable|*.exe' 'E:\EnCoder\FFMpeg'
    }
}

if ([string]::IsNullOrWhiteSpace($NvencC) -or -not (Test-Path -LiteralPath $NvencC -PathType Leaf)) {
    $preferredNvenc = 'E:\EnCoder\FFMpeg\NVEncC\NVEncC64.exe'
    if (Test-Path -LiteralPath $preferredNvenc -PathType Leaf) {
        $NvencC = $preferredNvenc
    } else {
        $NvencC = Select-File 'Select NVEncC64.exe' 'NVEncC|NVEncC64.exe|Executable|*.exe' 'E:\EnCoder\FFMpeg'
    }
}

if ([string]::IsNullOrWhiteSpace($Output)) { $Output = Join-Path $here 'Results' }
New-Item -ItemType Directory -Path $Output -Force | Out-Null

Write-Host 'R21: PC PQ to SDR Overlay and PC SDR to NVEncC AI Overlay pixel-level verification'
Write-Host ('EXE: ' + $exe)
Write-Host ('FFmpeg: ' + $Ffmpeg)
Write-Host ('NVEncC: ' + $NvencC)
Write-Host ('Results: ' + $Output)

$invokeArgs = @($runner, '--exe', $exe, '--ffmpeg', $Ffmpeg, '--nvenc', (Split-Path -Parent $NvencC), '--out', $Output)
& $Python @invokeArgs
$exitCode = $LASTEXITCODE
if ($exitCode -ne 0) { throw ('R21 pixel-level test failed. Exit code: ' + $exitCode) }
Write-Host 'R21 pixel-level tests PASS. Send the generated Results_RL_R21_*.zip back for review.'
