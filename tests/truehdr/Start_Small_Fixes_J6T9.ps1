$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
$exeName = 'FilmGrain_Studio_5.2.1_Small_Fixes_J6T9.exe'
$installed = 'E:\EnCoder\FilmGrain_Studio'
if (-not (Test-Path -LiteralPath (Join-Path $installed 'FilmGrain_Studio.exe') -PathType Leaf)) {
    $picker = New-Object System.Windows.Forms.FolderBrowserDialog
    try {
        $picker.Description = '选择已有的 Film Grain Studio 安装目录'
        if ($picker.ShowDialog() -ne 'OK') { exit 0 }
        $installed = $picker.SelectedPath
    } finally { $picker.Dispose() }
}
if (-not (Test-Path -LiteralPath (Join-Path $installed 'FilmGrain_Studio.exe') -PathType Leaf)) {
    throw '所选目录没有 FilmGrain_Studio.exe。'
}
$source = Join-Path $PSScriptRoot $exeName
$temporaryName = [IO.Path]::GetFileNameWithoutExtension($exeName) + '_' + [guid]::NewGuid().ToString('N').Substring(0,6) + '.exe'
$target = Join-Path $installed $temporaryName
$title = 'FGS J6T9 · T600 验收'
$checks = @(
    '单击 FFmpeg 检查稳定版与特殊版路径、版本。双击只刷新，状态栏始终只显示 FFmpeg。'
    '检查 NVEncC 三项独立能力标记，悬停没有路径。单击看详情，双击只刷新。'
    '在 T600 上启动 FGS，待 NVEncC 能力检测结束后选一个普通 SDR 视频。确认 SDR → TrueHDR 灰显，悬停提示此硬件不支持，点击也不弹窗。'
)
$instructions = ($checks -join "`n`n") + "`n`n完成后关闭测试版，逐项确认结果。"
if ([System.Windows.Forms.MessageBox]::Show($instructions,$title,'OKCancel','Information') -ne 'OK') { exit 0 }
[IO.File]::Copy($source,$target,$false)
try {
    $process = Start-Process -FilePath $target -WorkingDirectory $installed -Wait -PassThru
} finally {
    Remove-Item -LiteralPath $target -ErrorAction SilentlyContinue
}
$answers = foreach ($check in $checks) {
    $answer = [System.Windows.Forms.MessageBox]::Show($check,$title,'YesNoCancel','Question')
    [pscustomobject]@{ Check = $check; Result = $answer.ToString() }
}
$resultPath = Join-Path $PSScriptRoot ('Results_J6T9_' + [guid]::NewGuid().ToString('N').Substring(0,8))
[pscustomobject]@{
    ExecutableSHA256 = (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash
    ExitCode = $process.ExitCode
    Checks = @($answers)
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath ($resultPath + '.json') -Encoding UTF8
Compress-Archive -LiteralPath ($resultPath + '.json') -DestinationPath ($resultPath + '.zip')
Remove-Item -LiteralPath ($resultPath + '.json')
[void][System.Windows.Forms.MessageBox]::Show("验收结果已保存。请回传此文件。`n`n" + $resultPath + '.zip',$title)
