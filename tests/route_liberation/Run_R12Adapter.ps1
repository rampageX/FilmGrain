param(
    [Parameter(Mandatory=$true)][string]$Exe,
    [string]$Root,
    [string]$InputFile,
    [string]$Ffmpeg,
    [string]$SvpRoot='',
    [string]$NvencDirectory='',
    [ValidateSet('r12-bob-cuda','r12-bob-vulkan','r12-bob-w3fdif','r12-svp','r12-ai')][string]$ExpectRoute
)
$ErrorActionPreference='Stop'
$source=Join-Path $PSScriptRoot 'RouteRuntimeAdapter.cs'
Add-Type -TypeDefinition ([IO.File]::ReadAllText($source))
$resolved=(Resolve-Path -LiteralPath $Exe).Path
$link=$null
try{
    if($ExpectRoute -eq 'r12-svp'){
        $target=(Resolve-Path -LiteralPath $SvpRoot).Path
        $link=Join-Path $Root '_OpenSVPFlow'
        if(Test-Path -LiteralPath $link){throw 'Fresh isolated SVP junction required'}
        [void](New-Item -ItemType Junction -Path $link -Target $target -ErrorAction Stop)
    }
    $env:FGS_RL_R12_NVENC_DIR=$NvencDirectory
    $env:FGS_S4_GPU_BORDER='1'
    Remove-Item Env:FGS_S4_GPU_FFMPEG -ErrorAction SilentlyContinue
    Remove-Item Env:FGS_RL_R07_HWD_PRODUCTION -ErrorAction SilentlyContinue
    Remove-Item Env:FGS_RL_R07_HWD_DIAGNOSTIC -ErrorAction SilentlyContinue
    [RouteRuntimeAdapter]::Run($resolved,$Root,$InputFile,$Ffmpeg,'','',$ExpectRoute)
}finally{
    if($link -and (Test-Path -LiteralPath $link)){
        $item=Get-Item -LiteralPath $link -Force
        if(($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0){[IO.Directory]::Delete($link,$false)}
    }
}
