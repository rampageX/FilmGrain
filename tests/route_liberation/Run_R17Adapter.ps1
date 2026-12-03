param(
    [Parameter(Mandatory=$true)][string]$Exe,
    [string]$Root,
    [string]$InputFile,
    [string]$Ffmpeg,
    [string]$SvpRoot='',
    [string]$Plate='',
    [string]$Lut='',
    [ValidateSet('r17-classic-cpu','r17-bob-plate','r17-svp-plate','r17-s4-hwd','r19-hdr-svp-plate','r20-ai-plate','r23-hdr-ai-overlay','r23-hdr-ai-expand','r23-hdr-ai-overlay-grade','r23-hdr-sdr-ai-overlay','r24-hdr-sdr-ai-cpu-lut','r25-hdr-sdr-ai-gpu-lut','r26-hdr-sdr-ai-gpu-lut-plate','r27-hdr-sdr-ai-gpu-lut-plate-expand')][string]$ExpectRoute
)
$ErrorActionPreference='Stop'
$source=Join-Path $PSScriptRoot 'RouteRuntimeAdapter.cs'
Add-Type -TypeDefinition ([IO.File]::ReadAllText($source))
$resolved=(Resolve-Path -LiteralPath $Exe).Path
$link=$null
try{
    if($ExpectRoute -in @('r17-svp-plate','r19-hdr-svp-plate')){
        $target=(Resolve-Path -LiteralPath $SvpRoot).Path
        $link=Join-Path $Root '_OpenSVPFlow'
        if(Test-Path -LiteralPath $link){throw 'Fresh isolated SVP junction required'}
        [void](New-Item -ItemType Junction -Path $link -Target $target -ErrorAction Stop)
    }
    $env:FGS_S4_GPU_BORDER='1'
    Remove-Item Env:FGS_S4_GPU_FFMPEG -ErrorAction SilentlyContinue
    Remove-Item Env:FGS_RL_R07_HWD_PRODUCTION -ErrorAction SilentlyContinue
    Remove-Item Env:FGS_RL_R07_HWD_DIAGNOSTIC -ErrorAction SilentlyContinue
    [RouteRuntimeAdapter]::Run($resolved,$Root,$InputFile,$Ffmpeg,$Plate,$Lut,$ExpectRoute)
}finally{
    if($link -and (Test-Path -LiteralPath $link)){
        $item=Get-Item -LiteralPath $link -Force
        if(($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0){[IO.Directory]::Delete($link,$false)}
    }
}
