param(
    [string]$PrototypeZip, # Optional legacy archive verification; never used as compilation input.
    [Parameter(Mandatory=$true)][string]$PortableZip,
    [Parameter(Mandatory=$true)][string]$DotnetExe,
    [string]$GxxExe,
    [string]$AcceptedNativeDirectory,
    [string]$WorkRoot,
    [switch]$StartupProbe,
    [switch]$FrozenPrototype
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
Set-StrictMode -Version 2.0
$root = $PSScriptRoot
$drive = [IO.Path]::GetPathRoot($root)
if ($drive -ieq 'Z:\' -or ([IO.DriveInfo]::new($drive)).DriveType -ne [IO.DriveType]::Fixed) { throw 'Use a fixed physical disk, not Z: or a network share.' }
$lock = Get-Content -LiteralPath ([IO.Path]::Combine($root,'rife-lock.json')) -Raw | ConvertFrom-Json
function ExistingFile([string]$path) {
    $f = Get-Item -LiteralPath $path -ErrorAction Stop
    if ($f.PSIsContainer) { throw "Expected file: $path" }
    return $f.FullName
}
function RequireHash([string]$path,[string]$expected) {
    $actual = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
    if ($actual -ine $expected) { throw "SHA256 mismatch: $path (actual $actual)" }
}
if (-not [string]::IsNullOrWhiteSpace($PrototypeZip)) {
    $PrototypeZip = ExistingFile $PrototypeZip
    RequireHash $PrototypeZip $lock.prototype.sha256
}
$PortableZip = ExistingFile $PortableZip
$DotnetExe = ExistingFile $DotnetExe
if(!$AcceptedNativeDirectory){$GxxExe = ExistingFile $GxxExe}elseif($FrozenPrototype){throw "Managed-only build requires production source."}
RequireHash $PortableZip $lock.upstream.portableSha256
if ([string]::IsNullOrWhiteSpace($WorkRoot)) { $WorkRoot = [IO.Path]::Combine($root,'.work') }
$workRoot = [IO.Path]::GetFullPath($WorkRoot)
$workDrive = [IO.Path]::GetPathRoot($workRoot)
if ($workDrive -ieq 'Z:\' -or ([IO.DriveInfo]::new($workDrive)).DriveType -ne [IO.DriveType]::Fixed) { throw 'Build work directory must be on a fixed physical disk.' }
$work = [IO.Path]::Combine($workRoot,('build-'+[guid]::NewGuid().ToString('N').Substring(0,12)))
$null = [IO.Directory]::CreateDirectory($work)
$envNames = @('TEMP','TMP','DOTNET_CLI_HOME','DOTNET_CLI_TELEMETRY_OPTOUT','DOTNET_NOLOGO','DOTNET_SKIP_FIRST_TIME_EXPERIENCE','PATH','AFG_OUTPUT','AFG_STARTUP_PROBE')
$old = @{}
foreach($n in $envNames) { $old[$n] = [Environment]::GetEnvironmentVariable($n,'Process') }
try {
    $tmp = [IO.Path]::Combine($work,'temp')
    $null = [IO.Directory]::CreateDirectory($tmp)
    $env:TEMP = $tmp
    $env:TMP = $tmp
    $env:DOTNET_CLI_HOME = [IO.Path]::Combine($work,'dotnet-home')
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    $env:DOTNET_NOLOGO = '1'
    $env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
    if(!$AcceptedNativeDirectory){$env:PATH = [IO.Path]::GetDirectoryName($GxxExe)+';'+$old['PATH']
    $machine = & $GxxExe -dumpmachine
    if ($LASTEXITCODE -ne 0 -or ($machine -join '') -ne 'x86_64-w64-mingw32') { throw 'Expected x64 MinGW-w64 UCRT64 compiler.' }}
    # Resolve the pinned SDK from the actual host location, not a console-decoded path.
    $sdkRoot = [IO.Path]::Combine([IO.Path]::GetDirectoryName($DotnetExe),'sdk',$lock.toolchain.dotnetSdk)
    $csc = [IO.Path]::Combine($sdkRoot,'Roslyn','bincore','csc.dll')
    @("dotnet=$DotnetExe","sdk=$sdkRoot","csc=$csc","csc_exists=$([IO.File]::Exists($csc))") |
        Set-Content -LiteralPath ([IO.Path]::Combine($work,'SdkProbe.txt')) -Encoding UTF8
    if (-not [IO.File]::Exists($csc)) { throw "Pinned SDK compiler missing: $csc" }
    Write-Host "Compiler: $csc"
    $pref = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        & $DotnetExe $csc -version 2>&1 | Tee-Object -FilePath ([IO.Path]::Combine($work,'SdkCompilerVersion.log'))
        if ($LASTEXITCODE -ne 0) { throw "Pinned SDK compiler failed to start (exit $LASTEXITCODE)." }
    } finally { $ErrorActionPreference = $pref }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $src = [IO.Path]::Combine($work,'source')
    $portable = [IO.Path]::Combine($work,'portable')
    # Compile only the committed frozen source. Restore LF in a private copy
    # if the Windows checkout applied CRLF; preserve every other byte.
    $sourceRoot = [IO.Path]::Combine($root,'Source')
    $latin1 = [Text.Encoding]::GetEncoding(28591)
    $sourceEvidence = @()
    foreach ($entry in $lock.prototype.sourceFiles.PSObject.Properties) {
        $relative = $entry.Name.Replace('/','\')
        $from = ExistingFile ([IO.Path]::Combine($sourceRoot,$relative))
        $to = [IO.Path]::Combine($src,$relative)
        $null = [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($to))
        [byte[]]$bytes = [IO.File]::ReadAllBytes($from)
        $mode = 'raw'
        if ((Get-FileHash -LiteralPath $from -Algorithm SHA256).Hash -ine $entry.Value) {
            $bytes = $latin1.GetBytes($latin1.GetString($bytes).Replace("`r`n","`n"))
            $mode = 'checkout-crlf-normalized'
        }
        [IO.File]::WriteAllBytes($to,$bytes)
        RequireHash $to $entry.Value
        $sourceEvidence += [pscustomobject]@{Path=$entry.Name; SHA256=$entry.Value; Mode=$mode}
    }
    $sourceEvidence | ConvertTo-Json -Depth 3 | Set-Content -LiteralPath ([IO.Path]::Combine($work,'FrozenSourceHashes.json')) -Encoding UTF8
    Copy-Item -LiteralPath ([IO.Path]::Combine($sourceRoot,'native','README.md')) -Destination ([IO.Path]::Combine($src,'native','README.md'))
    if (-not $FrozenPrototype) {
        $productionRoot = [IO.Path]::Combine($root,'Production')
        $productionEvidence = @()
        foreach ($relative in @('EncoderOptions.cs','SignalOptions.cs','GpuIpcSession.cs','VideoGpuIpc.cs','RifeGpuClock.cs','RifePacketClock.cs','GpuDecodeSource.cs','GpuNvencOutput.cs','VideoPrototype.cs','native\EncoderConfig.h','native\nvEncodeAPI.h','native\IvfWriter.h','native\NvencBridge.cpp','native\NvdecBridge.cpp','native\RifePictureIdentity.h','native\TsWriter.h','native\EncoderConfigTests.cpp','native\RifeGpuBridge.cpp','native\RifeGpuBridgeAbi.h','native\RifePeerIdentity.h','native\RifePeerIdentityTests.cpp')) {
            $from = ExistingFile ([IO.Path]::Combine($productionRoot,$relative))
            $to = [IO.Path]::Combine($src,$relative)
            [byte[]]$bytes = $latin1.GetBytes($latin1.GetString([IO.File]::ReadAllBytes($from)).Replace("`r`n","`n"))
            [IO.File]::WriteAllBytes($to,$bytes)
            $productionEvidence += [pscustomobject]@{Path=$relative; SHA256=(Get-FileHash -LiteralPath $to -Algorithm SHA256).Hash}
        }
        $productionEvidence | ConvertTo-Json -Depth 3 | Set-Content -LiteralPath ([IO.Path]::Combine($work,'ProductionSourceHashes.json')) -Encoding UTF8
    }
    [IO.Compression.ZipFile]::ExtractToDirectory($PortableZip,$portable)
    $name = 'AIVideoFrameGeneration.Capture'
    $hosts = @(Get-ChildItem -LiteralPath $portable -Filter ($name+'.exe') -File -Recurse | Where-Object {$_.Directory.Name -eq 'FrameGeneration' -and $_.Directory.Parent.Name -eq 'runtime'})
    if ($hosts.Count -ne 1) { throw 'Portable runtime layout mismatch.' }
    $runtime = $hosts[0].Directory.FullName
    RequireHash ([IO.Path]::Combine($runtime,'InterpolatIt.Core.dll')) $lock.upstream.coreSha256
    foreach($p in $lock.upstream.fp16Models.PSObject.Properties){RequireHash (Join-Path (Join-Path $runtime 'models') $p.Name) $p.Value}
    $clone = [IO.Path]::Combine($work,'worker')
    $null = [IO.Directory]::CreateDirectory($clone)
    foreach ($entry in Get-ChildItem -LiteralPath $runtime -Force) {
        Copy-Item -LiteralPath $entry.FullName -Destination $clone -Recurse -Force
    }
    $refs = @()
    foreach ($dll in Get-ChildItem -LiteralPath $runtime -Filter '*.dll' -File) {
        if ($dll.Name -eq ($name+'.dll')) { continue }
        try { $null = [Reflection.AssemblyName]::GetAssemblyName($dll.FullName); $refs += $dll.FullName }
        catch [System.BadImageFormatException] {}
        catch [System.IO.FileLoadException] {}
    }
    if ($refs.Count -lt 10) { throw 'Managed runtime reference discovery failed.' }
    $target = [IO.Path]::Combine($clone,$name+'.dll')
    $rsp = [IO.Path]::Combine($work,'compile.rsp')
    $argsList = @('/nostdlib+','/target:exe','/unsafe+','/optimize+','/nullable:enable','/langversion:latest',('/out:"'+$target+'"'))
    foreach ($r in $refs) { $argsList += ('/reference:"'+$r+'"') }
    foreach ($file in @('VideoPrototype.cs','GpuNvencOutput.cs','FramePrefetch.cs','GpuDecodeSource.cs')) { $argsList += ('"'+[IO.Path]::Combine($src,$file)+'"') }
    if (-not $FrozenPrototype) { foreach ($file in @('EncoderOptions.cs','SignalOptions.cs','GpuIpcSession.cs','VideoGpuIpc.cs','RifeGpuClock.cs','RifePacketClock.cs')) { $argsList += ('"'+[IO.Path]::Combine($src,$file)+'"') } }
    [IO.File]::WriteAllLines($rsp,[string[]]$argsList,(New-Object Text.UTF8Encoding($true)))
    & $DotnetExe $csc /noconfig ('@'+$rsp) 2>&1 | Tee-Object -FilePath ([IO.Path]::Combine($work,'Compile.log'))
    if ($LASTEXITCODE -ne 0 -or -not [IO.File]::Exists($target)) { throw 'Managed compilation failed.' }
    $exe = [IO.Path]::Combine($clone,$name+'.exe')
    $pe = [IO.File]::ReadAllBytes($exe)
    $offset = [BitConverter]::ToInt32($pe,60)+24+68
    if ([BitConverter]::ToUInt16($pe,$offset) -notin @(2,3)) { throw 'Unexpected apphost subsystem.' }
    $pe[$offset]=3; $pe[$offset+1]=0
    [IO.File]::WriteAllBytes($exe,$pe)
    if($AcceptedNativeDirectory){
        $accepted=Get-Content -LiteralPath (Join-Path $root 'rife-distribution-lock.json') -Raw | ConvertFrom-Json
        foreach($p in $accepted.workerSHA256.PSObject.Properties){
            if($p.Name -eq 'AIVideoFrameGeneration.Capture.dll'){continue}
            $from=Join-Path $AcceptedNativeDirectory $p.Name
            RequireHash $from $p.Value
            Copy-Item -LiteralPath $from -Destination $clone
        }
    }else{
    $native = [IO.Path]::Combine($src,'native')
    & $GxxExe --version | Set-Content -LiteralPath ([IO.Path]::Combine($work,'NativeCompiler.txt')) -Encoding UTF8
    $common = @('-std=c++17','-O2','-DNOMINMAX','-DWIN32_LEAN_AND_MEAN','-Wall','-Wextra','-static-libgcc','-static-libstdc++','-static','-pthread')
    # Tee-Object may not create a log when a native compiler emits no output.
    foreach ($name in @('SupervisorCompile.log','NvencCompile.log','NvdecCompile.log')) {
        [IO.File]::WriteAllText([IO.Path]::Combine($work,$name),'')
    }
    Push-Location -LiteralPath $native
    try {
        $pref = $ErrorActionPreference
        $ErrorActionPreference='Continue'
        try {
            & $GxxExe @common '-D_WIN32_WINNT=0x0A00' '-municode' '-mconsole' 'ProcessSupervisor.cpp' '-o' 'FGS_RifeSupervisor.exe' 2>&1 | Tee-Object -FilePath ([IO.Path]::Combine($work,'SupervisorCompile.log'))
            if ($LASTEXITCODE -ne 0) { throw 'Supervisor compilation failed.' }
            if (-not $FrozenPrototype) {
                & $GxxExe @common 'EncoderConfigTests.cpp' '-o' 'EncoderConfigTests.exe' 2>&1 | Tee-Object -FilePath ([IO.Path]::Combine($work,'EncoderConfigTestsCompile.log'))
                if ($LASTEXITCODE -ne 0) { throw 'Production encoder contract compilation failed.' }
                & ([IO.Path]::Combine($native,'EncoderConfigTests.exe')) 2>&1 | Tee-Object -FilePath ([IO.Path]::Combine($work,'EncoderConfigTests.log'))
                if ($LASTEXITCODE -ne 0) { throw 'Production encoder contract failed.' }
            }
            if (-not $FrozenPrototype) {
                & $GxxExe @common '-D_WIN32_WINNT=0x0A00' '-Wno-cast-function-type' '-shared' 'RifeGpuBridge.cpp' '-o' 'FGS_RifeGpuBridge.dll' '-ld3d11' '-ldxgi' '-lole32' '-luuid' 2>&1 | Tee-Object -FilePath ([IO.Path]::Combine($work,'GpuBridgeCompile.log'))
                if ($LASTEXITCODE -ne 0) { throw 'RIFE GPU bridge compilation failed.' }
            }
            foreach ($kind in @('Nvenc','Nvdec')) {
                & $GxxExe @common '-D_WIN32_WINNT=0x0602' '-Wno-cast-function-type' '-shared' ($kind+'Bridge.cpp') '-o' ('FGS_Rife'+$kind+'.dll') 2>&1 | Tee-Object -FilePath ([IO.Path]::Combine($work,($kind+'Compile.log')))
                if ($LASTEXITCODE -ne 0) { throw "$kind compilation failed." }
            }
        } finally { $ErrorActionPreference=$pref }
    } finally { Pop-Location }
    foreach ($file in @('FGS_RifeSupervisor.exe','FGS_RifeNvenc.dll','FGS_RifeNvdec.dll')) {
        Copy-Item -LiteralPath ([IO.Path]::Combine($native,$file)) -Destination $clone
    }
    if (-not $FrozenPrototype) { Copy-Item -LiteralPath ([IO.Path]::Combine($native,'FGS_RifeGpuBridge.dll')) -Destination $clone }
    }
    if ($StartupProbe) {
        $report = [IO.Path]::Combine($work,'StartupProbe')
        $null = [IO.Directory]::CreateDirectory($report)
        $env:AFG_OUTPUT = $report
        $env:AFG_STARTUP_PROBE = if ($FrozenPrototype) { '1' } else { '2' }
        $supervisor = [IO.Path]::Combine($clone,'FGS_RifeSupervisor.exe')
        Push-Location -LiteralPath $clone
        try { & $supervisor $exe $clone $report ([string]$PID) '-'; $probeCode=$LASTEXITCODE } finally { Pop-Location }
        if ($probeCode -ne 0) { throw 'Supervised startup probe failed.' }
        if (-not (Select-String -LiteralPath ([IO.Path]::Combine($report,'Stage.log')) -Pattern 'startup-probe-success-no-gpu' -Quiet)) { throw 'Startup marker missing.' }
        if (-not $FrozenPrototype -and -not (Select-String -LiteralPath ([IO.Path]::Combine($report,'Stage.log')) -Pattern 'color-shader-contract-success-no-gpu' -Quiet)) { throw 'Color shader compile contract marker missing.' }
    }
    Get-ChildItem -LiteralPath $clone -File | ForEach-Object { Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256 } | Select-Object Path,Hash | ConvertTo-Json -Depth 3 | Set-Content -LiteralPath ([IO.Path]::Combine($work,'WorkerHashes.json')) -Encoding UTF8
    if ($FrozenPrototype) { Write-Host "Frozen-source prototype built: $clone" } else { Write-Host "Production development worker built: $clone" }
    Write-Host 'Not a production or release package; no GPU test has been run.'
} finally {
    foreach ($n in $envNames) { [Environment]::SetEnvironmentVariable($n,$old[$n],'Process') }
    Write-Host "Build evidence: $work"
}
