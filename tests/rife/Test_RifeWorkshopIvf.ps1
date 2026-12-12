param([Parameter(Mandatory=$true)][string]$Root,[Parameter(Mandatory=$true)][string[]]$Exes)
$ErrorActionPreference='Stop'
Set-StrictMode -Version 2.0
$null=[IO.Directory]::CreateDirectory($Root)
$zip=Join-Path $Root 'ffmpeg-9.1-full_build.7z'
if(!(Test-Path -LiteralPath $zip)){
    & curl.exe --fail --location --retry 2 --silent --show-error --output $zip 'https://github.com/GyanD/codexffmpeg/releases/download/9.1/ffmpeg-9.1-full_build.7z'
    if($LASTEXITCODE -ne 0){throw 'Fixture FFmpeg download failed'}
}
if((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash -ine '1a86f2c8b51b4990ae9a0b0f8bd4f345f5c79389d293ac3fda128a58ec507b16'){throw 'Fixture FFmpeg digest mismatch'}
$seven=Join-Path $env:ProgramFiles '7-Zip\7z.exe'
if(!(Test-Path -LiteralPath $seven)){$seven=(Get-Command 7z.exe -ErrorAction Stop).Source}
& $seven x -y $zip ('-o'+(Join-Path $Root 'ffmpeg')) | Out-Null
if($LASTEXITCODE -ne 0){throw 'Official Full build extraction failed'}
$ff=@(Get-ChildItem -LiteralPath (Join-Path $Root 'ffmpeg') -Recurse -File -Filter ffmpeg.exe)
if($ff.Count -ne 1){throw 'Expected one official fixture ffmpeg'}
$ff=$ff[0].FullName
if((Get-FileHash -LiteralPath $ff -Algorithm SHA256).Hash -ine '3ab4a9c404504ebff6662d6a48661db952f88ee7fb7d5949a711cad7a763b2cf'){throw 'Full build executable differs from second-round Stable'}
$fixture=Join-Path $Root 'fixture & ( ) ^ % ! 中文';$null=[IO.Directory]::CreateDirectory($fixture)
$report=Join-Path $Root 'WorkshopReferenceTests.txt'
& $ff -version | Set-Content -LiteralPath $report -Encoding UTF8
if($LASTEXITCODE -ne 0){throw 'Fixture FFmpeg startup failed'}
if(-not ('RifeP04BAudit' -as [type])){Add-Type -TypeDefinition ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RifeP04BAudit.cs')))}
$table=Join-Path $PSScriptRoot 'WorkshopReferenceFixture.tbl'
foreach($case in @(
    @{Id='random-access-8';Pix='yuv420p';Range='tv';Lag='25';Alt='1';Gop='96';Hidden=$true},
    @{Id='random-access-10';Pix='yuv420p10le';Range='pc';Lag='25';Alt='1';Gop='96';Hidden=$true},
    @{Id='intra-10';Pix='yuv420p10le';Range='tv';Lag='0';Alt='0';Gop='1';Hidden=$false}
)){
    $src=Join-Path $fixture ($case.Id+'.ivf')
    $a=@('-hide_banner','-v','error','-f','lavfi','-i','testsrc2=s=160x128:r=60000/1001','-frames:v','96','-pix_fmt',$case.Pix,'-color_range',$case.Range,'-c:v','libaom-av1','-threads','2','-cpu-used','4','-lag-in-frames',$case.Lag,'-auto-alt-ref',$case.Alt,'-g',$case.Gop,'-crf','35','-f','ivf',$src)
    & $ff @a
    if($LASTEXITCODE -ne 0){throw 'Real AV1 fixture encode failed'}
    $srcHash=(Get-FileHash -LiteralPath $src).Hash
    $srcMd5=Join-Path $fixture ($case.Id+'.md5')
    & $ff -hide_banner -v error -c:v libdav1d -export_side_data +film_grain -i $src -an -f framemd5 $srcMd5
    if($LASTEXITCODE -ne 0){throw 'Reference pixel decode failed'}
    foreach($exe in $Exes){
        $dst=Join-Path $fixture ($case.Id+'-'+[IO.Path]::GetFileNameWithoutExtension($exe)+'.ivf')
        $result=[RifeP04BAudit]::WorkshopIvf($exe,$ff,$src,$dst,$table)
        if($result -notmatch 'displayed=96 hidden=(\d+) reused=(\d+) full_grain_fields=([1-9]\d*)'){throw 'Incomplete actual reference proof'}
        if($case.Hidden -and ([int]$Matches[1] -lt 1 -or [int]$Matches[2] -lt 1)){throw 'Fixture did not exercise hidden/reused GOP'}
        $md5=$dst+'.md5'
        & $ff -hide_banner -v error -c:v libdav1d -export_side_data +film_grain -i $dst -an -f framemd5 $md5
        if($LASTEXITCODE -ne 0 -or (Get-FileHash -LiteralPath $md5).Hash -ne (Get-FileHash -LiteralPath $srcMd5).Hash){throw 'Grain-off decoded pixels or clock changed'}
        if((Get-FileHash -LiteralPath $src).Hash -ne $srcHash){throw 'Source IVF changed'}
        $proof="$($case.Id) / $([IO.Path]::GetFileName($exe)): $result / grain-off decoded pixel and clock MD5 identical"
        $proof | Tee-Object -FilePath $report -Append
    }
}
