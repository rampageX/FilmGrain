param([switch]$SelfTest,[switch]$VerifyOnly)
$ErrorActionPreference='Stop'
Set-StrictMode -Version 2.0
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
function Hash([string]$p){(Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash}
function Verify-Manifest([string]$base,[string]$manifest){
    $prefix=[IO.Path]::GetFullPath($base).TrimEnd('\')+'\'
    foreach($line in [IO.File]::ReadAllLines($manifest)){
        if($line -notmatch '^([0-9A-Fa-f]{64})  (.+)$'){throw 'Invalid manifest'}
        $wanted=$matches[1];$relative=$matches[2]
        $path=[IO.Path]::GetFullPath((Join-Path $base $relative))
        if([IO.Path]::IsPathRooted($relative) -or !$path.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase) -or (Hash $path) -ine $wanted){throw "Invalid candidate file: $relative"}
    }
}
if($SelfTest){Write-Host 'PowerShell entry parsed';return}
Verify-Manifest $root (Join-Path $root 'SHA256.txt')
if($VerifyOnly){Write-Host 'Manifest verified';return}
$app=Join-Path $root 'Candidate'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.IO.Compression.FileSystem
function Select-File([string]$title,[string]$filter,[string]$initial){
    $dialog=New-Object Windows.Forms.OpenFileDialog
    try{
        $dialog.Title=$title;$dialog.Filter=$filter;$dialog.CheckFileExists=$true
        if(Test-Path -LiteralPath $initial -PathType Container){$dialog.InitialDirectory=$initial}
        if($dialog.ShowDialog() -ne [Windows.Forms.DialogResult]::OK){throw 'Cancelled'}
        $dialog.FileName
    }finally{$dialog.Dispose()}
}
# User can use the installed runtime only as a read-only dependency for this test.
$fgs='E:\EnCoder\FilmGrain_Studio'
$runtime=Join-Path $fgs '_OpenSVPFlow'
if(!(Test-Path -LiteralPath (Join-Path $runtime '.venv\Scripts\vspipe.exe'))){
    $choose=New-Object Windows.Forms.FolderBrowserDialog
    try{
        $choose.Description='Select your existing FGS folder with VapourSynth runtime (only read, never overwritten).'
        if($choose.ShowDialog() -ne [Windows.Forms.DialogResult]::OK){throw 'Cancelled'}
        $fgs=$choose.SelectedPath;$runtime=Join-Path $fgs '_OpenSVPFlow'
    }finally{$choose.Dispose()}
}
$pipe=Join-Path $runtime '.venv\Scripts\vspipe.exe'
$profile=Join-Path $runtime '_UserConfig'
if(!(Test-Path -LiteralPath $pipe -PathType Leaf) -or !(Test-Path -LiteralPath (Join-Path $profile 'vapoursynth\vapoursynth.toml') -PathType Leaf)){
    throw 'Qualified FGS VapourSynth private runtime is required; install it in an existing test FGS first.'
}
$ff='E:\EnCoder\FFMpeg\x64\bin\ffmpeg.exe'
if(!(Test-Path -LiteralPath $ff -PathType Leaf)){
    $ff=Select-File 'Select the FFmpeg used by FGS' 'ffmpeg.exe|ffmpeg.exe' $fgs
}
$probe=Join-Path (Split-Path -Parent $ff) 'ffprobe.exe'
if(!(Test-Path -LiteralPath $probe -PathType Leaf)){throw 'ffprobe.exe must be beside ffmpeg.exe'}
$proof=Get-Content -LiteralPath (Join-Path $root 'CI_PROOF.txt') -Raw
$exeNames=@(Get-ChildItem -LiteralPath $app -Filter 'FilmGrain_Studio_*.exe' -File)
$exe=@($exeNames | Where-Object {$_.Name -notlike '*Compact*'})
if($exe.Count -ne 1){throw 'Candidate Classic EXE not uniquely identified'}
$exe=$exe[0].FullName
$report=Join-Path $root ('Report_'+(Get-Date -Format 'yyyyMMdd-HHmmss')+'_'+[Guid]::NewGuid().ToString('N').Substring(0,8))
[void][IO.Directory]::CreateDirectory($report)
$logs=Join-Path $report 'Evidence';[void][IO.Directory]::CreateDirectory($logs)
[IO.File]::WriteAllText((Join-Path $logs 'CI_PROOF.txt'),$proof)
$oldAppdata=$env:APPDATA
try{
    $env:APPDATA=$profile
    $oldError=$ErrorActionPreference;$ErrorActionPreference='Continue'
    try{& $pipe --arg ('plugin_path='+(Join-Path $app '_MVUtensils\Plugins\mvutensils.dll')) (Join-Path $app '_MVUtensils\Check_MVUtensils.vpy') -- 2>&1 | Out-File -LiteralPath (Join-Path $logs 'runtime.log') -Encoding utf8;$runtimeCode=$LASTEXITCODE}
    finally{$ErrorActionPreference=$oldError}
    if($runtimeCode -ne 0){throw 'Native CPU runtime self-test failed; see runtime.log'}
}finally{$env:APPDATA=$oldAppdata}
# Synthetic 640x360 two-second CFR fixture tests actual NVIDIA encoders without
# touching the user's material. Optional short SDR video for subjective review.
$fixture=Join-Path $report 'fixture.mkv'
& $ff -hide_banner -loglevel error -y -f lavfi -i 'testsrc2=size=640x360:rate=24000/1001:duration=2' -f lavfi -i 'sine=frequency=440:sample_rate=48000:duration=2' -c:v libx264 -pix_fmt yuv420p -color_range tv -colorspace bt709 -color_trc bt709 -color_primaries bt709 -c:a aac -shortest $fixture
if($LASTEXITCODE -ne 0){throw 'Fixture creation failed'}
Add-Type -Path @((Join-Path $PSScriptRoot 'MediaCompatibilityAudit.cs'),(Join-Path $PSScriptRoot 'MvuProductionAudit.cs'))
function Run-Case([string]$name,[string]$mode,[string]$file,[string]$options,[int]$mult){
    $case=Join-Path $report $name;[void][IO.Directory]::CreateDirectory($case)
    $inputFile=Join-Path $case ([IO.Path]::GetFileName($file));Copy-Item -LiteralPath $file -Destination $inputFile
    $before=Hash $inputFile
    [void](New-Item -ItemType Junction -Path (Join-Path $case '_OpenSVPFlow') -Target $runtime)
    [void](New-Item -ItemType Junction -Path (Join-Path $case '_MVUtensils') -Target (Join-Path $app '_MVUtensils'))
    $log=Join-Path $logs ($name+'.log')
    $writer=[IO.StreamWriter]::new($log,$false,[Text.UTF8Encoding]::new($false))
    $original=[Console]::Out
    try{
        $writer.AutoFlush=$true
        [Console]::SetOut([IO.TextWriter]::Synchronized($writer))
        [MvuProductionAudit]::Run($exe,$case,$inputFile,$ff,$mode,$options,$false)
    }catch{[Console]::WriteLine($_.ToString())}
    finally{
        [Console]::SetOut($original);$writer.Dispose()
        foreach($link in @('_OpenSVPFlow','_MVUtensils')){[IO.Directory]::Delete((Join-Path $case $link),$false)}
    }
    if((Hash $inputFile) -ine $before){throw 'Source copy changed'}
    $text=[IO.File]::ReadAllText($log)
    if($text -match '(?m)^NOT_RUN='){Write-Host "$name NOT_RUN";Add-Content -LiteralPath (Join-Path $logs 'Summary.txt') -Value "$name NOT_RUN";return $null}
    if($text -notmatch '(?m)^RESULT=0\|False\|'){Write-Host "$name FAIL";Add-Content -LiteralPath (Join-Path $logs 'Summary.txt') -Value "$name FAIL production";return $null}
    $m=[regex]::Match($text,'(?m)^OUTPUT=(.+)\r?$')
    if(!$m.Success){throw 'Missing output path'}
    $out=$m.Groups[1].Value.Trim()
    if(!(Test-Path -LiteralPath $out -PathType Leaf)){throw 'Missing encoded output'}
    $sourceRaw=& $probe -v error -select_streams v:0 -count_frames -show_streams -of json $inputFile
    if($LASTEXITCODE -ne 0){throw 'Source probe failed'}
    $resultRaw=& $probe -v error -select_streams v:0 -count_frames -show_streams -of json $out
    if($LASTEXITCODE -ne 0){throw 'Output probe failed'}
    $sourceRaw | Set-Content -LiteralPath (Join-Path $logs ($name+'_source.json')) -Encoding utf8
    $resultRaw | Set-Content -LiteralPath (Join-Path $logs ($name+'_output.json')) -Encoding utf8
    $sc=[long](($sourceRaw | Out-String | ConvertFrom-Json).streams[0].nb_read_frames)
    $dc=[long](($resultRaw | Out-String | ConvertFrom-Json).streams[0].nb_read_frames)
    if($dc -ne $sc*$mult){Write-Host "$name FAIL frame count $sc -> $dc";Add-Content -LiteralPath (Join-Path $logs 'Summary.txt') -Value "$name FAIL frame count $sc -> $dc";return $null}
    foreach($kind in @('source','output')){
        $media=if($kind -eq 'source'){$inputFile}else{$out}
        $raw=& $probe -v error -select_streams a:0 -show_packets -show_data_hash sha256 -of json $media
        if($LASTEXITCODE -ne 0){throw 'Audio packet probe failed'}
        $raw | Set-Content -LiteralPath (Join-Path $logs ($name+'_'+$kind+'_audio.json')) -Encoding utf8
        $audio=($raw | Out-String | ConvertFrom-Json)
        $packets=if($audio.PSObject.Properties['packets']){@($audio.packets | ForEach-Object {$_.data_hash})}else{@()}
        if($kind -eq 'source'){$sourceAudio=@($packets)}else{$outputAudio=@($packets)}
    }
    if([string]::Join('|',$sourceAudio) -cne [string]::Join('|',$outputAudio)){Write-Host "$name FAIL copied audio hash";Add-Content -LiteralPath (Join-Path $logs 'Summary.txt') -Value "$name FAIL copied audio hash";return $null}
    (Hash $out)+'  '+$out | Add-Content -LiteralPath (Join-Path $logs 'OutputsSHA256.txt')
    Write-Host "$name PASS $sc -> $dc"
    Add-Content -LiteralPath (Join-Path $logs 'Summary.txt') -Value "$name PASS $sc -> $dc; audio hashes match"
    return $out
}
$cases=@()
try{
    $first=Run-Case 'HEVC_2x' 'HEVC' $fixture '{}' 2
    if($first){
        $cases+=@($first)
        $p=Run-Case 'AV1_2x' 'AV1' $fixture '{"method":"flowinter"}' 2
        if($p){$cases+=@($p)}
        $p=Run-Case 'H264_restore' 'H264' $fixture '{"interpolate":"false","denoise_radius":"1","stabilize":"vectors","blur":"30","refine":"true"}' 1
        if($p){$cases+=@($p)}
        if([Windows.Forms.MessageBox]::Show('Optional: select a short progressive CFR SDR clip to visually compare motion and restoration?','MVUtensils',[Windows.Forms.MessageBoxButtons]::YesNo) -eq [Windows.Forms.DialogResult]::Yes){
            $clip=Select-File 'Choose a short CFR SDR video (up to 10 seconds)' 'Video files|*.mkv;*.mp4;*.mov;*.avi;*.ts;*.m2ts|All files|*.*' $fgs
            $d=& $probe -v error -show_entries format=duration -of default=noprint_wrappers=1:nokey=1 $clip
            $seconds=[double]::Parse(($d | Out-String).Trim(),[Globalization.CultureInfo]::InvariantCulture)
            if($seconds -gt 10 -or $seconds -le 0){throw 'Choose a short source of 10 seconds or less to bound physical-test runtime'}
            $p=Run-Case 'Visual_2x' 'HEVC' $clip '{}' 2
            if($p){
                Start-Process -FilePath $p
                $answer=[Windows.Forms.MessageBox]::Show('After watching the output: interpolation, color, audio sync acceptable?','MVUtensils visual acceptance',[Windows.Forms.MessageBoxButtons]::YesNo)
                [IO.File]::WriteAllText((Join-Path $logs 'Visual.txt'),[string]$answer)
            }
            $p=Run-Case 'Visual_restore' 'HEVC' $clip '{"interpolate":"false","denoise_radius":"2","stabilize":"vectors","blur":"30","refine":"true"}' 1
            if($p){
                Start-Process -FilePath $p
                $answer=[Windows.Forms.MessageBox]::Show('After watching the output: restoration, color, audio sync acceptable?','MVUtensils visual acceptance',[Windows.Forms.MessageBoxButtons]::YesNo)
                [IO.File]::AppendAllText((Join-Path $logs 'Visual.txt'),[Environment]::NewLine+[string]$answer)
            }
        }
    }
    if([Windows.Forms.MessageBox]::Show('Open the isolated candidate UI to check the MVUtensils advanced settings?','MVUtensils',[Windows.Forms.MessageBoxButtons]::YesNo) -eq [Windows.Forms.DialogResult]::Yes){
        $shared=Join-Path $app '_OpenSVPFlow';[void][IO.Directory]::CreateDirectory($shared)
        $link=Join-Path $shared '.venv'
        if(Test-Path -LiteralPath $link){throw 'Candidate runtime already exists; not overwritten'}
        [void](New-Item -ItemType Junction -Path $link -Target (Join-Path $runtime '.venv'))
        try{
            $private=Join-Path $shared '_UserConfig'
            if(!(Test-Path -LiteralPath $private)){Copy-Item -LiteralPath $profile -Destination $private -Recurse}
            $ini=Join-Path $app 'FilmGrain_Config.ini'
            if(!(Test-Path -LiteralPath $ini)){
                [IO.File]::WriteAllText($ini,('FFMPEG_DIR='+(Split-Path -Parent $ff)+[Environment]::NewLine+'SETUP_VERSION=2'+[Environment]::NewLine),[Text.UTF8Encoding]::new($false))
            }
            $compact=@($exeNames | Where-Object {$_.Name -like '*Compact*'})
            $launch=$exe
            if($compact.Count -eq 1 -and [Windows.Forms.MessageBox]::Show('Use Compact? Choose No for Classic.','MVUtensils',[Windows.Forms.MessageBoxButtons]::YesNo) -eq [Windows.Forms.DialogResult]::Yes){$launch=$compact[0].FullName}
            Write-Host 'Candidate UI: select MVUtensils, open its gear, check tabs and normal encode settings; do not run unrelated runtime maintenance.'
            $proc=Start-Process -FilePath $launch -WorkingDirectory $app -PassThru
            $proc.WaitForExit()
            $answer=[Windows.Forms.MessageBox]::Show('MVUtensils UI and settings controls acceptable?','MVUtensils visual acceptance',[Windows.Forms.MessageBoxButtons]::YesNo)
            [IO.File]::WriteAllText((Join-Path $logs 'UI.txt'),[string]$answer)
        }finally{[IO.Directory]::Delete($link,$false)}
    }
}finally{
    # Archive evidence only; keep encoded video in the local report folder.
    $zip=$report+'.zip';$pending=$zip+'.tmp'
    [IO.Compression.ZipFile]::CreateFromDirectory($logs,$pending)
    $archive=[IO.Compression.ZipFile]::OpenRead($pending)
    try{if($archive.Entries.Count -lt 1){throw 'Empty evidence ZIP'};foreach($entry in $archive.Entries){$stream=$entry.Open();try{$stream.CopyTo([IO.Stream]::Null)}finally{$stream.Dispose()}}}finally{$archive.Dispose()}
    [IO.File]::Move($pending,$zip)
    Write-Host "Report ZIP: $zip"
    Start-Process explorer.exe -ArgumentList ('/select,"'+$zip+'"')
}
