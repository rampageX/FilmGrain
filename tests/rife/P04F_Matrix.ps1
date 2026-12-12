# No GPU operation here. Keep cases grouped, not a Cartesian product.
function New-Case {
    param([string]$Id,[string]$Mode,[string[]]$Inputs,[hashtable]$Extra=@{},[string]$Channel='',[string[]]$Tokens=@(),[string]$Reject='',
        [switch]$Visual,[switch]$Rife,[switch]$Queue,[int]$CancelMs=0,[string]$Layout='Classic',[string]$Table='',[string]$Depends='',[string]$Signal='',[switch]$Preview,[string]$Skip='')
    $st=@{}
    if($Rife){$st['FG_SVP_INTERPOLATE']='1';$st['FG_INTERPOLATION_ENGINE']='RIFE';$st['FG_INTERPOLATION_TARGET_FPS']='AUTO_TEST'}
    foreach($k in $Extra.Keys){$st[$k]=[string]$Extra[$k]}
    [ordered]@{Id=$Id;Mode=$Mode;Inputs=@($Inputs);Settings=$st;Channel=$Channel;Tokens=@($Tokens);Reject=$Reject;Visual=[bool]$Visual;Rife=[bool]$Rife;Queue=[bool]$Queue;CancelMs=$CancelMs;Layout=$Layout;Table=$Table;Depends=$Depends;Signal=$Signal;Preview=[bool]$Preview;Skip=$Skip}
}
function Get-Matrix([bool]$rtx,[string]$sdr,[string]$pq,[string]$hlg,[string]$field,[string]$plate,[string]$table,[string]$hdrLut,[string]$sdrLut,[string]$stable,[string]$work) {
    # Preserve the existing HDR code-domain LUT and Digital Grain algorithm. GPU normalized LUT is an SDR regression below.
    $lut=@{FG_LUT_PATH=$hdrLut;FG_LUT_STRENGTH='75';FG_LUT_PROCESSING_MODE='CPU';FG_RESIZE_MODE='1080';FG_RESIZE_ALGORITHM='LANCZOS'}
    $grain=@{FG_GRAIN_ENABLED='1';FG_GRAIN_ENGINE='PROCEDURAL';FG_PROC_STRENGTH='55'}
    $combined=$lut.Clone();foreach($k in $grain.Keys){$combined[$k]=$grain[$k]}
    $combined.FG_FILM_BORDER_MODE='CLASSIC_WEAVE';$combined.FG_FILM_BORDER_EXPAND_PX='48'
    $plateState=@{FG_GPU_DECODE='1';FG_GRAIN_ENABLED='1';FG_GRAIN_ENGINE='NATIVE';FG_HEVC_GRAIN_PATH=$plate;FG_HEVC_GRAIN_TAG='P04F';FG_HEVC_STRENGTH_SEL='2';FG_GRAIN_PLATE_STRENGTH='80'}
    $plateSkip=if(!$plate){'No existing Grain Plate supplied'}else{''}
    if($rtx){
        New-Case F01 HEVC @($pq) $combined Special @('rife_gpu=fps=','lut3d=','noise=','overlay_vulkan=') -Rife -Visual -Signal HDR
        New-Case F01-BASE HEVC @($pq) $lut Special @('rife_gpu=fps=','lut3d=') -Rife -Visual -Signal HDR
        $hSkip=if(!$hlg){'HLG source unavailable'}else{''}
        New-Case F02 HEVC @($hlg) @{FG_DEINTERLACE='AUTO';FG_DEINT_METHOD='BWDIF_VULKAN';FG_RESIZE_MODE='1080';FG_RESIZE_ALGORITHM='LANCZOS'} Special @('rife_gpu=fps=') -Rife -Visual -Depends F01 -Signal HLG -Skip $hSkip
        $f=if($field){$field}elseif($hlg){$hlg}else{$pq}
        New-Case F03 H264 @($f) @{FG_HDR_POLICY='SDR';FG_DEINTERLACE='AUTO';FG_DEINT_METHOD='BWDIF_CUDA';FG_TONEMAP_ALGO='hable'} Special @('rife_gpu=fps=','libplacebo=') -Rife -Visual -Depends F01 -Signal SDR
        New-Case F04 AV1 @($sdr) @{} Main @('[RIFE Workshop] FGS reference-slot IVF metadata writer','output_mode=GpuInput','full effective displayed grain model/seed verified') -Rife -Visual -Table $table -Skip $(if(!$table){'No grain table available'}else{''})
        New-Case F04-FILTERED AV1 @($sdr) @{FG_RESIZE_MODE='720';FG_RESIZE_ALGORITHM='LANCZOS'} Special @('rife_gpu=fps=','[RIFE Workshop] FGS reference-slot IVF metadata writer','full effective displayed grain model/seed verified') -Rife -Visual -Depends F04 -Table $table -Skip $(if(!$table){'No grain table available'}else{''})
        New-Case F05 AV1 @($pq) @{FG_LUT_PATH=$hdrLut;FG_LUT_STRENGTH='75';FG_LUT_PROCESSING_MODE='CPU';FG_RESIZE_MODE='1080';FG_RESIZE_ALGORITHM='LANCZOS';FG_CONTAINER='MP4'} Special @('rife_gpu=fps=','lut3d=') -Rife -Visual -Depends F01 -Signal HDR
        New-Case F06-PREVIEW HEVC @($sdr) @{FG_ENCODE_PREVIEW='1';FG_PREVIEW_START='00:00:02';FG_PREVIEW_SECONDS='5'} Main @('keyframe stream copy','actual_clip_seconds=') -Rife -Visual -Preview
        New-Case F06-QUEUE HEVC @($sdr,$pq) @{} Main @('RETRY_AFTER_CANCELLATION','[Queue] item 2/2') -Rife -Queue -CancelMs 1500 -Layout Compact
    }
    New-Case F07-HEVC HEVC @($sdr) @{} Main -Signal SDR
    if($rtx){New-Case F07-AV1 AV1 @($sdr) @{} Main -Signal SDR}
    else{New-Case F07-H264 H264 @($sdr) @{} Main -Signal SDR}
    # Active CC uses the qualified composed-grade + Plate GPU path (not the
    # standalone CPU grade path); explicit GPU decode disqualifies that route.
    $lutcc=$plateState.Clone();$lutcc.FG_GPU_DECODE='0'
    $lutcc.FG_LUT_PATH=$sdrLut;$lutcc.FG_LUT_STRENGTH='75';$lutcc.FG_COLOR_ENABLED='1'
    $lutcc.FG_COLOR_GRADE='4,0,0,0,0,0,0,0,0,0,0,0'
    New-Case F07-LUTCC HEVC @($sdr) $lutcc Special @('libplacebo=','[G04c] LUT=GPU Normalized','hwupload=derive_device=cuda') -Signal SDR -Skip $plateSkip
    $digital=$grain.Clone();$digital.FG_GPU_DECODE='1'
    New-Case F07-DIGITAL HEVC @($sdr) $digital Special @('[G05d] Digital Grain=GPU') -Signal SDR
    New-Case F07-PLATE HEVC @($sdr) $plateState '' @('blend_vulkan=') -Signal SDR -Skip $plateSkip
    New-Case F07-HDRSDR HEVC @($pq) @{FG_GPU_DECODE='1';FG_HDR_POLICY='SDR';FG_TONEMAP_ALGO='hable'} '' @('libplacebo=') -Signal SDR -Skip $(if(!$pq){'PQ source unavailable'}else{''})
    $fruc=$plateState.Clone();$fruc.FG_SVP_INTERPOLATE='1';$fruc.FG_INTERPOLATION_ENGINE='FRUC';$fruc.FG_INTERPOLATION_TARGET_FPS='2x';$fruc.FG_FPS_MODE='AUTO'
    New-Case F07-FRUCPLATE HEVC @($sdr) $fruc '' @('fruc_vulkan','blend_vulkan=') -Signal SDR -Skip $plateSkip
    # Exercise the previously intended direct tails with their actual
    # qualified settings. The existing GPU-decode routes above remain valid
    # and can be revalidated from their prior committed outputs.
    $directPlate=$plateState.Clone();$directPlate.FG_GPU_DECODE='0'
    New-Case F07-PLATE-DIRECT HEVC @($sdr) $directPlate Special @('blend_vulkan=','hwupload=derive_device=cuda') -Signal SDR -Skip $plateSkip
    New-Case F07-HDRSDR-DIRECT HEVC @($pq) @{FG_GPU_DECODE='0';FG_HDR_POLICY='SDR';FG_TONEMAP_ALGO='hable'} Special @('libplacebo=','hwupload=derive_device=cuda') -Signal SDR -Skip $(if(!$pq){'PQ source unavailable'}else{''})
    $directFruc=$fruc.Clone();$directFruc.FG_GPU_DECODE='0'
    New-Case F07-FRUCPLATE-DIRECT HEVC @($sdr) $directFruc Special @('fruc_vulkan','blend_vulkan=','hwupload=derive_device=cuda') -Signal SDR -Skip $plateSkip
    # Plain SDR no-grain Overlay is a known CPU route; use the qualified Plate or HDR GPU route.
    $overlay=if($plate){$plateState.Clone()}else{@{FG_GPU_DECODE='1'}}
    $overlay.FG_FILM_BORDER_MODE='CLASSIC_STATIC';$overlay.FG_FILM_BORDER_EXPAND_PX='0'
    $overlaySource=if($plate){$sdr}else{$pq}
    $overlaySignal=if($plate){'SDR'}else{'HDR'}
    New-Case F08-OVERLAY HEVC @($overlaySource) $overlay Special @('libplacebo=inputs=2:','hwupload=derive_device=cuda') -Signal $overlaySignal -Visual -Skip $(if(!$overlaySource){'No qualified Plate or HDR Overlay source'}else{''})
    New-Case F08-EXPAND-STATIC HEVC @($sdr) @{FG_GPU_DECODE='1';FG_FILM_BORDER_MODE='CLASSIC_STATIC';FG_FILM_BORDER_EXPAND_PX='48'} Special @('overlay_vulkan=') -Signal SDR
    New-Case F08-EXPAND-DYNAMIC HEVC @($sdr) @{FG_GPU_DECODE='1';FG_FILM_BORDER_MODE='CLASSIC_WEAVE';FG_FILM_BORDER_EXPAND_PX='48'} Special @('overlay_vulkan=') -Signal SDR -Visual -Depends F08-EXPAND-STATIC
    if($rtx){New-Case F09 SVT @($pq) @{FG_CPU_SVT_PRESET='12';FG_CPU_SVT_TUNING='FGS';FG_NVENC_CQ='30'} Special @('SVT-AV1-HDR','hbd-mds=1') -Signal HDR}
    New-Case F10-MISSING-SPECIAL HEVC @($sdr) @{FG_RESIZE_MODE='720';FG_FRUC_FFMPEG_PATH=(Join-Path $work 'missing\ffmpeg.exe')} -Reject 'Special FFmpeg required' -Rife
    New-Case F10-WRONG-SPECIAL HEVC @($sdr) @{FG_RESIZE_MODE='720';FG_FRUC_FFMPEG_PATH=$stable} -Reject 'lacks the independent rife_gpu' -Rife
    New-Case F10-MISSING-WORKER HEVC @($sdr) @{FG_RIFE_WORKER_DIR=(Join-Path $work 'missing-worker')} -Reject 'dependency missing' -Rife
    if($rtx){New-Case F10-MISSING-TRT HEVC @($sdr) @{FG_RIFE_TRT_DIR=(Join-Path $work 'missing-trt')} -Reject 'dependency missing' -Rife}
    New-Case F10-BAD-CODEC X264 @($sdr) @{} -Reject 'requires hardware' -Rife
    New-Case F10-BAD-FPS HEVC @($sdr) @{FG_INTERPOLATION_TARGET_FPS='1'} -Reject 'must exceed' -Rife
    if(!$rtx){New-Case F10-AV1 AV1 @($sdr) @{} -Reject 'hardware capability' -Rife}
}
