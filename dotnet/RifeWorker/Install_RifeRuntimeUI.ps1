[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
Set-StrictMode -Version 2.0
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
$kit=$PSScriptRoot
$root=Split-Path -Parent $kit
$dest=Join-Path $root '_RifeWorker'
$mode=$env:FGS_RIFE_UI_MODE
$cancel=$env:FGS_RIFE_UI_CANCEL
$lock=Get-Content -LiteralPath (Join-Path $kit 'rife-distribution-lock.json') -Raw | ConvertFrom-Json
# The accepted lock remains intact. A separately staged internal candidate
# selects its own validated worker hashes; the normal installer is unchanged.
$marker=Join-Path (Split-Path -Parent $kit) 'FGS_VFR_CANDIDATE.txt'
if(Test-Path -LiteralPath $marker -PathType Leaf){
    $lock=Get-Content -LiteralPath (Join-Path $kit 'rife-vfr-candidate-lock.json') -Raw | ConvertFrom-Json
    if($lock.schema -ne 1 -or $lock.gpuQualification -ne 'NOT_RUN' -or (Get-Content -LiteralPath $marker -Raw).Trim() -ne $lock.engineCommit){throw 'VFR candidate kit identity mismatch.'}
}
$runtime=Get-Content -LiteralPath (Join-Path $kit 'rife-lock.json') -Raw | ConvertFrom-Json
$worker=Join-Path $kit 'WorkerBinaries'
$work=Join-Path $root ('__FGS_RIFE_UI_'+[guid]::NewGuid().ToString('N'))
function Progress([int]$percent,[string]$stage){[Console]::WriteLine(('FGS_RIFE_PROGRESS:{0}:{1}' -f $percent,$stage))}
function CheckCancel {
    if($cancel -and (Test-Path -LiteralPath $cancel)){throw [OperationCanceledException]::new('Installation cancelled.')}
}
function RequireHash([string]$file,[string]$hash){
    CheckCancel
    if(!(Test-Path -LiteralPath $file -PathType Leaf) -or (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ine $hash){throw "RIFE SHA256 mismatch or missing: $file"}
}
function GetCapability {
    $smi=Get-Command nvidia-smi.exe -ErrorAction SilentlyContinue
    if(!$smi){throw 'NVIDIA compute capability detection unavailable (nvidia-smi.exe).'}
    $values=@(& $smi.Source --query-gpu=compute_cap --format=csv,noheader,nounits)
    if($LASTEXITCODE -ne 0 -or $values.Count -ne 1){throw 'RIFE requires exactly one detected NVIDIA GPU.'}
    $cap=$values[0].Trim().Replace('.','')
    if($cap -notin @('75','89')){throw "RIFE GPU architecture SM$cap is not admitted by this candidate."}
    return $cap
}
function TensorHashes([string]$cap){
    $hashes=[ordered]@{}
    foreach($p in $runtime.upstream.tensorRTExpectedSha256.PSObject.Properties){
        if($p.Name -notlike 'nvinfer_builder_resource*'){$hashes[$p.Name]=$p.Value}
    }
    if($cap -eq '75'){$hashes['nvinfer_builder_resource_sm75_10.dll']=$runtime.upstream.tensorRTSM75Sha256}
    elseif($cap -eq '89'){$hashes['nvinfer_builder_resource_sm89_10.dll']=$runtime.upstream.tensorRTExpectedSha256.'nvinfer_builder_resource_sm89_10.dll'}
    else{throw 'Unsupported RIFE compute capability.'}
    return $hashes
}
function VerifyRuntime([string]$dir){
    foreach($p in $lock.workerSHA256.PSObject.Properties){RequireHash (Join-Path $dir $p.Name) $p.Value}
    RequireHash (Join-Path $dir 'InterpolatIt.Core.dll') $runtime.upstream.coreSha256
    foreach($p in $runtime.upstream.fp16Models.PSObject.Properties){RequireHash (Join-Path (Join-Path $dir 'models') $p.Name) $p.Value}
    foreach($p in $tensorHashes.GetEnumerator()){RequireHash (Join-Path (Join-Path $dir 'TensorRT') $p.Key) $p.Value}
    $manifest=Join-Path $dir 'InstalledSHA256.txt'
    if(!(Test-Path -LiteralPath $manifest -PathType Leaf)){throw 'Installed runtime manifest is missing.'}
    $prefix=[IO.Path]::GetFullPath($dir).TrimEnd('\')+'\'
    $count=0
    foreach($line in Get-Content -LiteralPath $manifest){
        if($line -notmatch '^([A-Fa-f0-9]{64})  (.+)$'){throw 'Invalid installed runtime manifest.'}
        $hash=$Matches[1];$relative=$Matches[2]
        $file=[IO.Path]::GetFullPath((Join-Path $dir $relative))
        if([IO.Path]::IsPathRooted($relative) -or !$file.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase)){throw 'Invalid installed runtime manifest path.'}
        RequireHash $file $hash
        $count++
    }
    if($count -lt 10 -or !(Test-Path -LiteralPath (Join-Path $dir 'AIVideoFrameGeneration.Capture.exe') -PathType Leaf)){throw 'Installed runtime manifest is incomplete.'}
}
function NewRequest([string]$url){
    $request=[Net.HttpWebRequest][Net.WebRequest]::Create($url)
    $request.Timeout=30000;$request.ReadWriteTimeout=30000
    $request.UserAgent='FilmGrainStudio-RIFE'
    if($env:FGS_PROXY_MODE -eq 'DIRECT'){$request.Proxy=$null}
    elseif($env:FGS_SETUP_PROXY){$request.Proxy=[Net.WebProxy]::new($env:FGS_SETUP_PROXY)}
    return $request
}
function DownloadPortable([string]$file){
    $request=NewRequest $runtime.upstream.portableUrl
    $response=$null;$stream=$null;$output=$null
    try{
        $response=$request.GetResponse()
        if($response.ContentLength -ge 0 -and $response.ContentLength -ne 182745334){throw 'Unexpected upstream portable length.'}
        $stream=$response.GetResponseStream()
        $output=[IO.File]::Create($file)
        $buffer=New-Object byte[] 1048576
        $done=0L;$last=-1
        while(($read=$stream.Read($buffer,0,$buffer.Length)) -gt 0){
            CheckCancel
            $output.Write($buffer,0,$read);$done+=$read
            if($done -gt 182745334){throw 'Unexpected portable download size.'}
            $pct=[int][Math]::Floor(5+30*$done/182745334)
            if($pct -ne $last){Progress $pct 'PORTABLE';$last=$pct}
        }
        if($done -ne 182745334){throw 'Portable download ended early.'}
    }finally{
        if($output){$output.Dispose()};if($stream){$stream.Dispose()};if($response){$response.Dispose()}
    }
    RequireHash $file $runtime.upstream.portableSha256
}
function DownloadTensorRT([string]$directory){
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Net;
using System.Globalization;
public sealed class FgsRifeRangeStream : Stream {
    readonly Uri uri; readonly long length; readonly string cancel; readonly IWebProxy proxy;
    HttpWebResponse response; Stream body; long position, bodyPosition;
    public FgsRifeRangeStream(string url, long size, string marker, IWebProxy p) { uri=new Uri(url);length=size;cancel=marker;proxy=p; }
    void Check() { if(!String.IsNullOrEmpty(cancel)&&File.Exists(cancel))throw new OperationCanceledException(); }
    void CloseBody(){if(body!=null){body.Dispose();body=null;}if(response!=null){response.Dispose();response=null;}}
    public override int Read(byte[] b,int o,int n){
        Check();if(n==0||position>=length)return 0;
        if(body==null||bodyPosition!=position){
            CloseBody();
            var req=(HttpWebRequest)WebRequest.Create(uri);req.Proxy=proxy;req.Timeout=30000;req.ReadWriteTimeout=30000;
            req.UserAgent="FilmGrainStudio-RIFE";req.AddRange(position);
            response=(HttpWebResponse)req.GetResponse();
            string prefix="bytes "+position.ToString(CultureInfo.InvariantCulture)+"-";
            string range=response.Headers[HttpResponseHeader.ContentRange]??"";
            if(response.StatusCode!=HttpStatusCode.PartialContent||!range.StartsWith(prefix,StringComparison.Ordinal)||!range.EndsWith("/"+length.ToString(CultureInfo.InvariantCulture),StringComparison.Ordinal)){CloseBody();throw new IOException("NVIDIA package range response is invalid.");}
            body=response.GetResponseStream();bodyPosition=position;
        }
        int read=body.Read(b,o,(int)Math.Min(n,length-position));
        if(read<=0)throw new EndOfStreamException("NVIDIA package ended early.");
        position+=read;bodyPosition=position;Check();return read;
    }
    public override long Seek(long off,SeekOrigin origin){
        long next=origin==SeekOrigin.Begin?off:origin==SeekOrigin.Current?checked(position+off):checked(length+off);
        if(next<0||next>length)throw new IOException("Invalid package seek.");return position=next;
    }
    protected override void Dispose(bool disposing){if(disposing)CloseBody();base.Dispose(disposing);}
    public override bool CanRead{get{return true;}} public override bool CanSeek{get{return true;}} public override bool CanWrite{get{return false;}}
    public override long Length{get{return length;}} public override long Position{get{return position;}set{Seek(value,SeekOrigin.Begin);}}
    public override void Flush(){} public override void SetLength(long value){throw new NotSupportedException();}
    public override void Write(byte[] b,int o,int n){throw new NotSupportedException();}
}
'@
    $url='https://pypi.nvidia.com/tensorrt-cu12-libs/tensorrt_cu12_libs-10.14.1.48-py2.py3-none-win_amd64.whl'
    $request=NewRequest $url;$request.Method='HEAD'
    $response=$request.GetResponse()
    try{$length=$response.ContentLength}finally{$response.Dispose()}
    if($length -le 0){throw 'NVIDIA package size unavailable.'}
    $remote=[FgsRifeRangeStream]::new($url,$length,$cancel,$request.Proxy)
    $archive=$null
    try{
        $archive=[IO.Compression.ZipArchive]::new($remote,[IO.Compression.ZipArchiveMode]::Read,$true)
        $null=[IO.Directory]::CreateDirectory($directory)
        $done=0L;$last=-1
        $sizes=@{'LICENSE.txt'=47141;'nvonnxparser_10.dll'=3069040;'nvinfer_10.dll'=432108144;'nvinfer_builder_resource_sm89_10.dll'=254356592;'nvinfer_builder_resource_sm75_10.dll'=157635696}
        $total=0L;foreach($key in $tensorHashes.Keys){$total+=$sizes[$key]}
        $buffer=New-Object byte[] 1048576
        foreach($p in $tensorHashes.GetEnumerator()){
            CheckCancel
            $entryName=if($p.Key -eq 'LICENSE.txt'){'tensorrt_cu12_libs-10.14.1.48.dist-info/LICENSE.txt'}else{'tensorrt_libs/'+$p.Key}
            $entry=$archive.GetEntry($entryName)
            if(!$entry -or $entry.Length -ne $sizes[$p.Key]){throw "Invalid NVIDIA package entry: $entryName"}
            $target=Join-Path $directory $p.Key
            $existing=Join-Path (Join-Path $dest 'TensorRT') $p.Key
            if(Test-Path -LiteralPath $existing -PathType Leaf){
                if((Get-FileHash -LiteralPath $existing -Algorithm SHA256).Hash -ieq $p.Value){Copy-Item -LiteralPath $existing -Destination $target;$done+=$sizes[$p.Key];continue}
            }
            $inputStream=$entry.Open();$output=$null
            try{
                $output=[IO.File]::Create($target)
                while(($read=$inputStream.Read($buffer,0,$buffer.Length)) -gt 0){
                    CheckCancel;$output.Write($buffer,0,$read);$done+=$read
                    $pct=[int][Math]::Floor(35+40*$done/$total)
                    if($pct -ne $last){Progress $pct 'TENSORRT';$last=$pct}
                }
            }finally{if($output){$output.Dispose()};$inputStream.Dispose()}
            RequireHash $target $p.Value
        }
    }finally{if($archive){$archive.Dispose()};$remote.Dispose()}
}
$mutex=$null;$held=$false;$oldTemp=$env:TEMP;$oldTmp=$env:TMP
try{
    if($mode -notin @('ONLINE','OFFLINE','VERIFY')){throw 'Invalid RIFE installer action.'}
    $key=[BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash([Text.Encoding]::UTF8.GetBytes($root.ToUpperInvariant()))).Replace('-','')
    $mutex=[Threading.Mutex]::new($false,('Local\FGS_RifeInstall_'+$key))
    try{$held=$mutex.WaitOne(0)}catch [Threading.AbandonedMutexException]{$held=$true}
    if(!$held){throw 'Another RIFE installation is in progress.'}
    Progress 1 'VERIFY'
    if($mode -eq 'VERIFY' -and !(Test-Path -LiteralPath $dest)){throw 'RIFE runtime is not installed.'}
    $cap=GetCapability;$tensorHashes=TensorHashes $cap
    [Console]::WriteLine("RIFE TensorRT target: SM$cap")
    if(Test-Path -LiteralPath $dest){
        try{VerifyRuntime $dest;Progress 100 'READY';exit 0}catch [OperationCanceledException]{throw}catch{if($mode -eq 'VERIFY'){throw};[Console]::WriteLine($_.Exception.Message)}
    }elseif($mode -eq 'VERIFY'){throw 'RIFE runtime is not installed.'}
    CheckCancel
    if($mode -eq 'VERIFY'){throw 'RIFE runtime verification failed.'}
    if((Test-Path -LiteralPath $dest) -and $env:FGS_RIFE_UI_REPAIR -ne '1'){throw 'Repair requires explicit confirmation.'}
    foreach($p in $lock.workerSHA256.PSObject.Properties){RequireHash (Join-Path $worker $p.Name) $p.Value}
    $drive=[IO.DriveInfo]::new([IO.Path]::GetPathRoot($root))
    if($drive.DriveType -ne [IO.DriveType]::Fixed -or $drive.Name -ieq 'Z:\'){throw 'Use a fixed physical disk.'}
    if($drive.AvailableFreeSpace -lt 3GB){throw 'At least 3 GB of free disk space is required for staging.'}
    $null=[IO.Directory]::CreateDirectory($work)
    $env:TEMP=$work;$env:TMP=$work
    [Net.ServicePointManager]::SecurityProtocol=[Net.SecurityProtocolType]::Tls12
    if($mode -eq 'ONLINE'){
        $zip=Join-Path $work 'portable.zip';$trt=Join-Path $work 'TensorRT'
        DownloadPortable $zip
        DownloadTensorRT $trt
    }else{
        $zip=$env:FGS_RIFE_UI_PORTABLE;$trt=$env:FGS_RIFE_UI_TRT
        RequireHash $zip $runtime.upstream.portableSha256
        foreach($p in $tensorHashes.GetEnumerator()){RequireHash (Join-Path $trt $p.Key) $p.Value}
    }
    CheckCancel
    Progress 76 'INSTALL'
    $staged=Join-Path $work '_RifeWorker'
    & (Join-Path $kit 'Install_RifeWorker.ps1') -PortableZip $zip -WorkerBinaries $worker -TensorRTDirectory $trt -Destination $staged -ComputeCapability $cap
    Progress 93 'VERIFY'
    VerifyRuntime $staged
    CheckCancel
    $backup=$null
    if(Test-Path -LiteralPath $dest){
        if($env:FGS_RIFE_UI_REPAIR -ne '1'){throw 'Existing runtime appeared; repair not authorized.'}
        if(@(Get-Process -Name 'FGS_RifeSupervisor' -ErrorAction SilentlyContinue).Count -gt 0){throw 'Close other active RIFE tasks before repair.'}
        if(@(Get-Process -Name 'FilmGrain_Studio','FilmGrain_Studio_Compact' -ErrorAction SilentlyContinue | Where-Object {$_.Id -ne [int]$env:FGS_RIFE_UI_OWNER}).Count -gt 0){throw 'Close other FGS instances before repair.'}
        $backup=Join-Path $root ('_RifeWorker.backup_'+[guid]::NewGuid().ToString('N').Substring(0,8))
        [IO.Directory]::Move($dest,$backup)
    }
    try{[IO.Directory]::Move($staged,$dest)}catch{if($backup -and !(Test-Path -LiteralPath $dest)){[IO.Directory]::Move($backup,$dest)};throw}
    if($backup){[Console]::WriteLine("Previous runtime retained: $backup")}
    Progress 100 'READY'
    exit 0
}catch [OperationCanceledException]{[Console]::WriteLine('RIFE installation cancelled.');exit 2}
catch{[Console]::Error.WriteLine($_.ToString());exit 1}
finally{
    $env:TEMP=$oldTemp;$env:TMP=$oldTmp
    if(Test-Path -LiteralPath $work){Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue}
    if($held){$mutex.ReleaseMutex()};if($mutex){$mutex.Dispose()}
}
