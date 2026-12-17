param([Parameter(Mandatory=$true)][string]$PrototypeZip)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 2.0
$root = $PSScriptRoot
$drive = [IO.Path]::GetPathRoot($root)
if ($drive -ieq 'Z:\' -or ([IO.DriveInfo]::new($drive)).DriveType -ne [IO.DriveType]::Fixed) { throw 'Use a fixed physical disk.' }
$lock = Get-Content -LiteralPath ([IO.Path]::Combine($root,'rife-lock.json')) -Raw | ConvertFrom-Json
$zip = Get-Item -LiteralPath $PrototypeZip
if ($zip.PSIsContainer -or (Get-FileHash -LiteralPath $zip.FullName -Algorithm SHA256).Hash -ine $lock.prototype.sha256) { throw 'Wrong prototype archive.' }
$dest = [IO.Path]::Combine($root,'Source')
if (Test-Path -LiteralPath $dest) { throw 'Source already exists; never overwrite the working source.' }
$workRoot = [IO.Path]::Combine($root,'.work')
$stage = [IO.Path]::Combine($workRoot,('import-'+[guid]::NewGuid().ToString('N')))
$null = [IO.Directory]::CreateDirectory($stage)
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::ExtractToDirectory($zip.FullName,[IO.Path]::Combine($stage,'archive'))
$archive = [IO.Path]::Combine($stage,'archive')
$b1 = [IO.Path]::Combine($archive,$lock.prototype.embeddedB1.Replace('/','\'))
if ((Get-FileHash -LiteralPath $b1 -Algorithm SHA256).Hash -ine $lock.prototype.embeddedB1Sha256) { throw 'Embedded B1 mismatch.' }
$src = [IO.Path]::Combine($stage,'Source')
$null = [IO.Directory]::CreateDirectory($src)
foreach ($entry in $lock.prototype.sourceFiles.PSObject.Properties) {
    $relative = $entry.Name.Replace('/','\')
    $from = [IO.Path]::Combine($archive,$relative)
    if ((Get-FileHash -LiteralPath $from -Algorithm SHA256).Hash -ine $entry.Value) { throw "Frozen file mismatch: $relative" }
    $to = [IO.Path]::Combine($src,$relative)
    $null = [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($to))
    Copy-Item -LiteralPath $from -Destination $to
}
Copy-Item -LiteralPath ([IO.Path]::Combine($archive,'native','README.md')) -Destination ([IO.Path]::Combine($src,'native','README.md'))
Move-Item -LiteralPath $src -Destination $dest
Remove-Item -LiteralPath $stage -Recurse -Force
Write-Host "Frozen source imported: $dest"
Write-Host 'No Git operations performed. Review and commit on the authorized test/rife-integration branch only.'
