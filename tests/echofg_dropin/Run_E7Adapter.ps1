param(
    [Parameter(Mandatory=$true)][string]$Exe,
    [switch]$SelfTest,
    [string]$Root,[string]$InputFile,[string]$Ffmpeg,[string]$SvpRoot,
    [string]$Producer,[string]$Plate='', [string]$Lut='',
    [ValidateSet('r12-mixed-svp','r19-hdr-svp-plate')][string]$ExpectRoute
)
$ErrorActionPreference='Stop'
$source=Join-Path $PSScriptRoot 'RouteRuntimeAdapter.cs'
if(-not (Test-Path -LiteralPath $source)){
    $source=Join-Path $PSScriptRoot '..\route_liberation\RouteRuntimeAdapter.cs'
}
$code=[IO.File]::ReadAllText($source)
$helper=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'E7Observer.cs.txt'))
$anchor='    public static void Run(string exe,string root,string input,string ffmpeg,string plate,string lut,string expectRoute){'
if(([regex]::Matches($code,[regex]::Escape($anchor))).Count -ne 1){throw 'Production adapter source changed'}
$code=$code.Replace($anchor,$helper+[Environment]::NewLine+$anchor)
$target='            // This is a test-only request, no live preview UI.'
if(([regex]::Matches($code,[regex]::Escape($target))).Count -ne 1){throw 'Production adapter hook changed'}
$code=$code.Replace($target,'            E7Attach(req,media,input,ffmpeg,expectRoute);'+[Environment]::NewLine+$target)
Add-Type -TypeDefinition $code
$resolved=(Resolve-Path -LiteralPath $Exe).Path
if($SelfTest){[RouteRuntimeAdapter]::E7SelfTest($resolved);exit 0}
$link=$null
try{
    $target=(Resolve-Path -LiteralPath $SvpRoot).Path
    $link=Join-Path $Root '_OpenSVPFlow'
    if(Test-Path -LiteralPath $link){throw 'Fresh isolated SVP junction required'}
    [void](New-Item -ItemType Junction -Path $link -Target $target -ErrorAction Stop)
    $env:FGS_E7_PRODUCER=(Resolve-Path -LiteralPath $Producer).Path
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
