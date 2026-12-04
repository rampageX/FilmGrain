param(
    [Parameter(Mandatory=$true)][string]$Exe,
    [Parameter(Mandatory=$true)][string]$Root,
    [Parameter(Mandatory=$true)][string]$InputFile,
    [Parameter(Mandatory=$true)][string]$Ffmpeg,
    [Parameter(Mandatory=$true)][string]$Plate,
    [string]$Lut='',
    [string]$SvpRoot='',
    [string]$EchoRoot='',
    [string]$BorderRoot='',
    [string]$NvencRoot='',
    [string]$AdapterSource=(Join-Path $PSScriptRoot 'RouteRuntimeAdapter.cs'),
    [Parameter(Mandatory=$true)][ValidatePattern('^r18-av1-plate-lib-')][string]$ExpectRoute
)
$ErrorActionPreference='Stop'
Add-Type -TypeDefinition ([IO.File]::ReadAllText((Resolve-Path -LiteralPath $AdapterSource).Path))
$links=New-Object 'System.Collections.Generic.List[string]'
try{
    $pairs=@{}
    if($SvpRoot){$pairs['_OpenSVPFlow']=$SvpRoot}
    if($EchoRoot){$pairs['_EchoFG']=$EchoRoot}
    if($BorderRoot){
        [void][IO.Directory]::CreateDirectory((Join-Path $Root 'Utils'))
        $pairs['Utils\_FilmBorders']=$BorderRoot
    }
    foreach($key in $pairs.Keys){
        $link=Join-Path $Root $key
        $target=(Resolve-Path -LiteralPath $pairs[$key]).Path
        if(Test-Path -LiteralPath $link){throw 'Fresh isolated junction required'}
        [void](New-Item -ItemType Junction -Path $link -Target $target -ErrorAction Stop)
        $links.Add($link)
    }
    $env:FGS_RL_R12_NVENC_DIR=$NvencRoot
    Remove-Item Env:FGS_S4_GPU_FFMPEG -ErrorAction SilentlyContinue
    Remove-Item Env:FGS_RL_R07_HWD_PRODUCTION -ErrorAction SilentlyContinue
    Remove-Item Env:FGS_RL_R07_HWD_DIAGNOSTIC -ErrorAction SilentlyContinue
    [RouteRuntimeAdapter]::Run((Resolve-Path -LiteralPath $Exe).Path,$Root,$InputFile,$Ffmpeg,$Plate,$Lut,$ExpectRoute)
}finally{
    foreach($link in $links){
        if(Test-Path -LiteralPath $link){
            $item=Get-Item -LiteralPath $link -Force
            if(($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0){[IO.Directory]::Delete($link,$false)}
        }
    }
}
