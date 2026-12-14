# Independent physical-test oracle. Production does not call this decoder probe.
function Get-Field($object,[string]$key){
    if($null -eq $object){return $null}
    $property=$object.PSObject.Properties[$key]
    if($null -ne $property){return $property.Value}
}
function IntValue($value,[string]$label){
    $n=0L
    if(![long]::TryParse([string]$value,[Globalization.NumberStyles]::AllowLeadingSign,[Globalization.CultureInfo]::InvariantCulture,[ref]$n)){throw "Invalid integer clock: $label ($value)"}
    return $n
}
function Rational([string]$s){
    $p=$s.Split('/')
    if($p.Length -ne 2){throw "Invalid rational: $s"}
    $n=IntValue $p[0] $s;$d=IntValue $p[1] $s
    if($n -le 0 -or $d -le 0){throw "Nonpositive rational: $s"}
    return @{N=$n;D=$d}
}
function FrameClock($stream,[object[]]$frames,[string]$target){
    $tb=Rational $stream.time_base;$rate=Rational $target
    if(!$frames.Count){throw 'No decoded display frames.'}
    $pts=[System.Collections.Generic.List[long]]::new()
    foreach($frame in $frames){
        $stamp=IntValue (Get-Field $frame 'pts') 'decoded frame PTS'
        if($pts.Count -and $stamp -le $pts[$pts.Count-1]){throw 'Non-increasing decoded display clock.'}
        $pts.Add($stamp)
    }
    $last=$frames[$frames.Count-1];$tail=0L
    $value=Get-Field $last 'duration'
    if($null -eq $value){$value=Get-Field $last 'pkt_duration'}
    if($null -ne $value -and $value -ne 'N/A'){$tail=IntValue $value 'last duration'}
    $policy='duration'
    if($tail -lt 0){throw 'Negative final frame duration.'}
    $span=[decimal]$pts[$pts.Count-1]-$pts[0]
    $seconds=($span+$tail)*$tb.N/$tb.D
    if($tail -eq 0){
        if($pts.Count -gt 1){$tail=$pts[$pts.Count-1]-$pts[$pts.Count-2];$seconds=($span+$tail)*$tb.N/$tb.D;$policy='previous-interval'}
        else{$nominal=Rational $stream.r_frame_rate;$seconds=[decimal]$nominal.D/$nominal.N;$policy='single-nominal'}
    }
    # Decimal is sufficient for physical clips, and count uses the unrounded
    # integer-rational product rather than the rounded seconds above.
    if($policy -eq 'single-nominal'){$expected=[decimal]::Ceiling(([decimal]$nominal.D*$rate.N)/([decimal]$nominal.N*$rate.D))}
    else{$expected=[decimal]::Ceiling((($span+$tail)*$tb.N*$rate.N)/([decimal]$tb.D*$rate.D))}
    $gaps=[System.Collections.Generic.HashSet[long]]::new()
    for($j=1;$j -lt $pts.Count;$j++){$null=$gaps.Add($pts[$j]-$pts[$j-1])}
    return @{PTS=$pts.ToArray();Count=$pts.Count;First=([decimal]$pts[0]*$tb.N/$tb.D);Last=([decimal]$pts[$pts.Count-1]*$tb.N/$tb.D);Tick=([decimal]$tb.N/$tb.D);Duration=$seconds;Expected=[long]$expected;Policy=$policy;Intervals=$gaps.Count;Timebase=$stream.time_base}
}
function CheckGrid($clock,[string]$target,[long]$expected){
    $rate=Rational $target;$tb=Rational $clock.Timebase
    if($expected -gt 0 -and $clock.Count -ne $expected){throw "Expected $expected displayed frames; got $($clock.Count)."}
    $maxError=[decimal]0
    for($j=0;$j -lt $clock.Count;$j++){
        $error=[Math]::Abs((([decimal]$clock.PTS[$j]-$clock.PTS[0])*$tb.N*$rate.N)-([decimal]$j*$rate.D*$tb.D))
        if($error -gt ([decimal]$tb.N*$rate.N)){throw "Final CFR lattice mismatch at displayed frame $j."}
        $ms=$error*1000/([decimal]$tb.D*$rate.N)
        if($ms -gt $maxError){$maxError=$ms}
    }
    return $maxError
}
function CheckTrack($source,$output,[decimal]$sourceVideo,[decimal]$outputVideo,[decimal]$tolerance){
    if($source.Codec -ne $output.Codec -or $source.Count -ne $output.Count){throw 'Copied audio/subtitle codec or packet count changed.'}
    if($source.Count -eq 0){return}
    $start=[Math]::Abs(($source.First-$sourceVideo)-($output.First-$outputVideo))
    $end=[Math]::Abs(($source.Last-$sourceVideo)-($output.Last-$outputVideo))
    if($start -gt $tolerance -or $end -gt $tolerance){throw "A/V or subtitle PTS offset mismatch: first=$start last=$end tolerance=$tolerance seconds"}
    return @{FirstErrorSeconds=$start;LastErrorSeconds=$end;Packets=$source.Count}
}
function RequireHdr10Signal($stream,[string]$label){
    if((Get-Field $stream 'pix_fmt') -ne 'yuv420p10le' -or
       (Get-Field $stream 'color_transfer') -ne 'smpte2084' -or
       (Get-Field $stream 'color_primaries') -ne 'bt2020' -or
       (Get-Field $stream 'color_space') -ne 'bt2020nc' -or
       (Get-Field $stream 'color_range') -ne 'tv'){throw "$label is not proven limited-range 10-bit BT.2020 PQ."}
}
function RequireSdr709Signal($stream,[string]$label){
    if((Get-Field $stream 'pix_fmt') -ne 'yuv420p' -or
       (Get-Field $stream 'color_transfer') -ne 'bt709' -or
       (Get-Field $stream 'color_primaries') -ne 'bt709' -or
       (Get-Field $stream 'color_space') -ne 'bt709' -or
       (Get-Field $stream 'color_range') -ne 'tv'){throw "$label is not proven limited-range 8-bit BT.709."}
}
function Test-Oracle{
    $hdr=[pscustomobject]@{pix_fmt='yuv420p10le';color_transfer='smpte2084';color_primaries='bt2020';color_space='bt2020nc';color_range='tv'}
    RequireHdr10Signal $hdr 'Synthetic valid PQ'
    $hdr.color_transfer='bt709';$reject=$false;try{RequireHdr10Signal $hdr '10-bit SDR'}catch{$reject=$true}
    if(!$reject){throw '10-bit SDR passed HDR qualification.'}
    $sdr=[pscustomobject]@{pix_fmt='yuv420p';color_transfer='bt709';color_primaries='bt709';color_space='bt709';color_range='tv'}
    RequireSdr709Signal $sdr 'Synthetic valid SDR'
    $sdr.color_range='pc';$reject=$false;try{RequireSdr709Signal $sdr 'Wrong range'}catch{$reject=$true}
    if(!$reject){throw 'Wrong SDR range accepted.'}
    $s=[pscustomobject]@{time_base='1/1000';r_frame_rate='60/1'}
    $frames=@([pscustomobject]@{pts=-20;duration=17},[pscustomobject]@{pts=0;duration=17},[pscustomobject]@{pts=21;duration=17},[pscustomobject]@{pts=80;duration=12})
    $c=FrameClock $s $frames '60/1'
    if($c.Expected -ne 7 -or $c.Intervals -ne 3){throw 'Independent VFR count oracle failed.'}
    $frames[3].duration=0;$c=FrameClock $s $frames '60/1'
    if($c.Expected -ne 10){throw 'Missing final duration oracle failed.'}
    $o=FrameClock $s @(@(100,117,133,150,167,183) | ForEach-Object {[pscustomobject]@{pts=$_;duration=17}}) '60/1'
    $null=CheckGrid $o '60/1' 6
    $o.PTS[4]=169;$reject=$false;try{$null=CheckGrid $o '60/1' 6}catch{$reject=$true}
    if(!$reject){throw 'Displaced CFR PTS accepted.'}
    $a=@{Codec='aac';Count=100;First=[decimal]0;Last=[decimal]2}
    $b=@{Codec='aac';Count=100;First=[decimal]10;Last=[decimal]12}
    $null=CheckTrack $a $b ([decimal]0.25) ([decimal]10.25) ([decimal]0.002)
    $reject=$false;try{$null=CheckTrack $a $b ([decimal]0.25) ([decimal]10.30) ([decimal]0.002)}catch{$reject=$true}
    if(!$reject){throw 'A/V displacement accepted.'}
    Write-Host 'PASS independent VFR count, output lattice and A/V offset oracle; GPU NOT_RUN'
}
