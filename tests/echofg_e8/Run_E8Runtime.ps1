param(
    [Parameter(Mandatory=$true)][string]$Exe,
    [switch]$SelfTest,
    [string]$Root,[string]$InputFile,[string]$Ffmpeg,[string]$SvpRoot,
    [ValidateSet('hwd','upstream')][string]$Variant
)
$ErrorActionPreference='Stop'
$source=Join-Path $PSScriptRoot 'RouteRuntimeAdapter.cs'
if(-not (Test-Path -LiteralPath $source)){$source=Join-Path $PSScriptRoot '..\route_liberation\RouteRuntimeAdapter.cs'}
$code=[IO.File]::ReadAllText($source)
$helper=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'E8Runtime.cs.txt'))
$anchor='    public static void Run(string exe,string root,string input,string ffmpeg,string plate,string lut,string expectRoute){'
if(([regex]::Matches($code,[regex]::Escape($anchor))).Count -ne 1){throw 'Production adapter source changed'}
Add-Type -TypeDefinition ($code.Replace($anchor,$helper+[Environment]::NewLine+$anchor))
$resolved=(Resolve-Path -LiteralPath $Exe).Path
if($SelfTest){[RouteRuntimeAdapter]::E8SelfTest($resolved);exit 0}
$link=$null
try{
    $target=(Resolve-Path -LiteralPath $SvpRoot).Path
    $link=Join-Path $Root '_OpenSVPFlow'
    if(Test-Path -LiteralPath $link){throw 'Fresh isolated SVP junction required'}
    [void](New-Item -ItemType Junction -Path $link -Target $target -ErrorAction Stop)
    Remove-Item Env:FGS_RL_R07_HWD_PRODUCTION -ErrorAction SilentlyContinue
    Remove-Item Env:FGS_RL_R07_HWD_DIAGNOSTIC -ErrorAction SilentlyContinue
    [RouteRuntimeAdapter]::E8Run($resolved,$Root,$InputFile,$Ffmpeg,$Variant)
}finally{
    if($link -and (Test-Path -LiteralPath $link)){
        $item=Get-Item -LiteralPath $link -Force
        if(($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0){[IO.Directory]::Delete($link,$false)}
    }
}
