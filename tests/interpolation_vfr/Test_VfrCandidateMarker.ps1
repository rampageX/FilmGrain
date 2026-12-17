param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference='Stop'
Set-StrictMode -Version 2.0
# No ambient development opt-in: the staged marker alone must enable the host.
Remove-Item Env:\FGS_VFR_CANDIDATE -ErrorAction SilentlyContinue
$a=[Reflection.Assembly]::LoadFrom((Get-Item -LiteralPath $Exe).FullName)
$t=$a.GetType('FilmGrainStudioPreview.VfrCandidateHostCore',$true)
if(!$t.GetProperty('Enabled',[Reflection.BindingFlags]'Static,NonPublic').GetValue($null,$null)){throw 'Candidate marker inactive'}
Write-Host "PASS isolated candidate marker: $Exe"
