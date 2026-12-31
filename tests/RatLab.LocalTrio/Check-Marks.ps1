#Requires -Version 7.0
# Called after Check-TrioEvidence verifies the original case, seat identities and report senders.
param(
    [Parameter(Mandatory)][hashtable]$Records,
    [Parameter(Mandatory)][hashtable]$Seats,
    [Parameter(Mandatory)][ValidateSet('hit','hit-miss')][string]$Profile
)
$ErrorActionPreference = 'Stop'
$target = @('one','two' | Where-Object { $Seats[$_].job -ceq 'Puppeteer' })[0]
$reporter = @('one','two' | Where-Object { $Seats[$_].job -ceq 'None' })[0]
$reportCount = if ($Profile -ceq 'hit-miss') { 2 } else { 1 }
$epoch = $Seats.host.epoch
$chef = $Seats.host.actor
$actor = $Seats[$target].actor
$mole = $Seats[$reporter].actor
$sender = $Seats[$reporter].local
function Read-Mark([string]$Role, [string]$Pattern) {
    $hits = @($Records[$Role] -cmatch " $Pattern$")
    if ($hits.Count -ne 1) { throw "$Role invalid mark evidence for $Pattern" }
    return $hits[0]
}
function Test-Expiry([string]$Name) {
    $line = Read-Mark $reporter "mark-expired $Name=\d+"
    if ([int]($line.Split('=')[-1]) -ge 300) { throw 'Mark expiry outside timing window.' }
}
function Read-Position([string]$Bits) {
    foreach ($offset in 0,8,16) {
        $value = [BitConverter]::Int32BitsToSingle([Convert]::ToInt32($Bits.Substring($offset,8),16))
        if (![single]::IsFinite($value)) { throw 'Nonfinite jump position.' }
        [double]$value
    }
}
foreach ($role in 'host','one','two') {
    $null = Read-Mark $role "mark-profile=$Profile"
    $sentEcho = [int]($role -ceq 'host')
    $sent = $reportCount * $sentEcho
    $got = if ($role -ceq $reporter) { $reportCount } else { 0 }
    $taunts = if ($role -ceq $reporter) { $reportCount } elseif ($role -ceq $target) { 1 } else { 0 }
    $null = Read-Mark $role "mark-count sentEcho=$sentEcho sentMark=$sent received=$got reports=$sent taunts=$taunts leaks=0"
    $counts = @{ host = 7 + ($reportCount - 1); $target = 3; $reporter = 7 + 3 * ($reportCount - 1) }
    if ($Records[$role].Count -ne $counts[$role]) { throw "$role unexpected report record count or private data leak." }
    $motion = "mark-motion chef=$chef travelMm=(\d+) mole=$mole driftMm=(\d+)"
    $line = Read-Mark $role $motion
    if ($line -cnotmatch $motion -or [int]$Matches[1] -lt 450 -or [int]$Matches[2] -gt 80) {
        throw "$role chef did not move alone."
    }
}
$positive = 'until=(?<time>[1-9]\d*) xyz=(?<point>[0-9A-F]{24}) empty=False valid=True'
$echo = Read-Mark host "mark-send kind=8 epoch=$epoch to=0 actor=$actor $positive"
if ($echo -cnotmatch $positive -or $Matches.point -ceq ('0' * 24)) { throw 'Invalid chef marker position.' }
$deadline = $Matches.time
$point = $Matches.point
$same = "actor=$actor until=$deadline xyz=$point empty=False valid=True"
$null = Read-Mark host "mark-send kind=17 epoch=$epoch to=$sender $same"
$null = Read-Mark $reporter "mark-rx kind=17 bytes=$($RatLabWire.Effect) epoch=$epoch from=0 $same"
$null = Read-Mark $reporter "mark-caption target=$actor name=$target text=\[Marked $target\] visible=True"
foreach ($role in 'host',$reporter) {
    $line = Read-Mark $role "mark-fixed actor=$actor xyz=$point movedMm=\d+"
    if ([int]($line.Split('=')[-1]) -lt 60) { throw "$role target never moved away from the marker." }
}
Test-Expiry hitMs
$jump = "mark-jump kind=16 epoch=$epoch chef=$chef until=$deadline xyz=([0-9A-F]{24}) yaw=(\S+) radiusMm=(\d+)"
$line = Read-Mark host $jump
if ($line -cnotmatch $jump) { throw 'Missing shepherd landing.' }
$landing = Read-Position $Matches[1]
$yaw = [double]::Parse($Matches[2], [Globalization.CultureInfo]::InvariantCulture)
$radius = [int]$Matches[3] / 1000.0
if (!($yaw -ge 0 -and $yaw -lt 360) -or $radius -lt 2.25) { throw 'Invalid jump heading or radius.' }
$ping = Read-Position $point
$dx = $ping[0] - $landing[0]
$dz = $ping[2] - $landing[2]
$gap = [math]::Sqrt($dx*$dx + $dz*$dz) - $radius
$errorDegrees = [math]::Abs((([math]::Atan2($dx,$dz) * 180 / [math]::PI + 360) % 360) - $yaw)
if ([math]::Min([math]::Abs($gap), [math]::Abs($gap - .5)) -gt .021 -or
    [math]::Min($errorDegrees, 360 - $errorDegrees) -gt .1) { throw 'Jump does not face the recorded ping from a valid ring.' }
if ($reportCount -eq 2) {
    $empty = "actor=$mole until=(?<time>[1-9]\d*) xyz=0{24} empty=True valid=True"
    $miss = Read-Mark host "mark-send kind=17 epoch=$epoch to=$sender $empty"
    if ($miss -cnotmatch $empty -or [long]$Matches.time -le [long]$deadline) { throw 'Stale empty report.' }
    $null = Read-Mark $reporter "mark-rx kind=17 bytes=$($RatLabWire.Effect) epoch=$epoch from=0 actor=$mole until=$($Matches.time) xyz=0{24} empty=True valid=True"
    $null = Read-Mark $reporter "mark-miss actor=$mole text=\[No rats in sight\] visible=True"
    Test-Expiry missMs
}
Write-Output "Verified $Profile marks, reporter=$reporter target=$target epoch=$epoch"
