$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
$exeName = 'FilmGrain_Studio_5.2.1_Small_Fixes_Q7J2.exe'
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
$title = 'FGS Q7J2 · T600 验收'
$checks = @(
    '用一个普通 SDR 视频确认 NVEncC 状态栏提示列出 TrueHDR，且点 SDR → TrueHDR 后显示不可用原因。'
    '在 CPU · SVT 状态切到 HEVC，再切到 H.264。确认支持的硬编被选中，CPU 勾选自动清除，也可手动重新勾选。'
    '打开 LUT 图库。确认有扫描窗口，随后自动进入图库。'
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
$resultPath = Join-Path $PSScriptRoot ('Results_Q7J2_' + [guid]::NewGuid().ToString('N').Substring(0,8))
[pscustomobject]@{
    ExecutableSHA256 = (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash
    ExitCode = $process.ExitCode
    Checks = @($answers)
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath ($resultPath + '.json') -Encoding UTF8
Compress-Archive -LiteralPath ($resultPath + '.json') -DestinationPath ($resultPath + '.zip')
Remove-Item -LiteralPath ($resultPath + '.json')
[void][System.Windows.Forms.MessageBox]::Show("验收结果已保存。请回传此文件。`n`n" + $resultPath + '.zip',$title)
