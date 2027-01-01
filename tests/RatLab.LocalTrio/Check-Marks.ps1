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
function Test-Expiry([string]$Name, [int]$ExpectedMs) {
    $line = Read-Mark $reporter "mark-expired $Name=\d+"
    $delta = [int]($line.Split('=')[-1]) - $ExpectedMs
    if ($delta -lt -1 -or $delta -ge 300) { throw 'Mark expiry outside timing window.' }
}
function Read-Hunger([string]$Bits) {
    $value = [BitConverter]::Int32BitsToSingle([Convert]::ToInt32($Bits,16))
    if (!($value -ge 0 -and $value -le 1)) { throw 'Invalid hunger measurement.' }
    [double]$value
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
    $order = if ($role -ceq 'host') { 'profile send send fixed ready arrived paid smoke motion jump' }
        elseif ($role -ceq $reporter) { 'profile rx pin fixed ready smoke motion expired' }
        else { 'profile ready smoke motion' }
    if ($reportCount -eq 2 -and $role -ceq 'host') { $order += ' send' }
    if ($reportCount -eq 2 -and $role -ceq $reporter) { $order += ' rx miss expired' }
    $events = foreach ($line in $Records[$role]) {
        if ($line -cnotmatch ' mark-([a-z]+)[ =]') { throw "$role invalid mark evidence." }
        $Matches[1]
    }
    if (($events -join ' ') -cne "$order count") { throw "$role wrong report order or private data leak." }
}
$positive = 'until=(?<time>[1-9]\d*) xyz=(?<point>[0-9A-F]{24}) empty=False valid=True'
$echo = Read-Mark host "mark-send kind=8 epoch=$epoch to=0 actor=$actor $positive"
if ($echo -cnotmatch $positive -or $Matches.point -ceq ('0' * 24)) { throw 'Invalid chef marker position.' }
$deadline = $Matches.time
$point = $Matches.point
$same = "actor=$actor until=$deadline xyz=$point empty=False valid=True"
$null = Read-Mark host "mark-send kind=17 epoch=$epoch to=$sender $same"
$null = Read-Mark $reporter "mark-rx kind=17 bytes=$($RatLabWire.Effect) epoch=$epoch from=0 $same"
$null = Read-Mark $reporter "mark-pin target=$actor text=\[Pinged 1\] visible=True"
foreach ($role in 'host',$reporter) {
    $line = Read-Mark $role "mark-fixed actor=$actor xyz=$point movedMm=\d+"
    if ([int]($line.Split('=')[-1]) -lt 60) { throw "$role target never moved away from the marker." }
}
Test-Expiry hitMs 0
$jump = "mark-jump kind=16 epoch=$epoch chef=$chef until=$deadline xyz=([0-9A-F]{24}) yaw=(\S+) radiusMm=(\d+)"
$line = Read-Mark host $jump
if ($line -cnotmatch $jump) { throw 'Missing shepherd landing.' }
$end = $Matches[1]
$landing = Read-Position $end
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

# Local host acknowledgement, payment and broadcast must agree with both independent wire copies.
$key = Get-RatLabRoleKey Shepherd
$arrived = "mark-arrived epoch=$epoch role=$key owner=0 code=1 until=$deadline chef=$chef start=([0-9A-F]{24}) end=([0-9A-F]{24})"
$line = Read-Mark host $arrived
if ($line -cnotmatch $arrived) { throw 'Invalid shepherd receipt.' }
$start = $Matches[1]
$origin = Read-Position $start
$body = Read-Position $Matches[2]
# Land compares the moved controller with Unity's Vector3 ==. Transform round-trips can change a low bit.
# All wire copies below still need to match the approved cast bit for bit.
$landingError2 = 0
foreach ($i in 0..2) { $landingError2 += [math]::Pow($body[$i] - $landing[$i],2) }
if ($landingError2 -ge 1e-10) { throw 'Receipt differs from approved landing.' }
$distance2 = 0
foreach ($i in 0..2) { $distance2 += [math]::Pow($origin[$i] - $landing[$i],2) }
if ($distance2 -lt .45*.45) { throw 'Invalid smoke route.' }
$sounds = if ($distance2 -lt 1) { 1 } else { 2 }
$balance = 'before=(?<before>[0-9A-F]{8}) after=(?<after>[0-9A-F]{8})'
$paid = Read-Mark host "mark-paid epoch=$epoch mole=$mole owner=$sender $balance"
if ($paid -cnotmatch $balance) { throw 'Missing jump payment.' }
$before = Read-Hunger $Matches.before
$after = Read-Hunger $Matches.after
if ($before - $after -ne .75) { throw 'Wrong jump payment.' }
$until = [BitConverter]::Int64BitsToDouble([long]$deadline)
foreach ($role in 'host','one','two') {
    $job = if ($role -ceq $reporter) { 'Mole' } else { $Seats[$role].job }
    $seat = "job=$job actor=$($Seats[$role].actor)"
    $ready = Read-Mark $role "mark-ready $seat chef=$chef start=[0-9A-F]{24}"
    $position = Read-Position ($ready.Split('=')[-1])
    $error2 = 0
    foreach ($i in 0..2) { $error2 += [math]::Pow($origin[$i] - $position[$i],2) }
    if ($error2 -ge .12*.12) { throw "$role wrong smoke origin." }
    # Signal has a 22-byte header followed by two Vector3 positions (docs/protocol.md).
    $direction = if ($role -ceq 'host') { 'tx data=24' } else { 'rx bytes=46 from=0' }
    $smoke = Read-Mark $role "mark-smoke $direction epoch=$epoch role=$key owner=0 code=2 $seat at=[1-9]\d* start=$start end=$end"
    if ($smoke -cnotmatch ' at=(\d+) ') { throw 'Missing smoke time.' }
    $at = [BitConverter]::Int64BitsToDouble([long]$Matches[1])
    if (!($at -gt $until - 3 -and $at -lt $until)) { throw "$role smoke outside jump window." }
    $motion = "mark-motion chef=$chef travelMm=(\d+) mole=$mole driftMm=(\d+) $balance puffs=2 sounds=$sounds"
    $line = Read-Mark $role $motion
    if ($line -cnotmatch $motion -or [int]$Matches[1] -lt 450 -or [int]$Matches[2] -gt 80) {
        throw "$role chef did not move alone."
    }
    # Native hunger may tick on either side of the jump. The snapshots must bracket the exact host debit.
    if ((Read-Hunger $Matches.before) -lt $before -or (Read-Hunger $Matches.after) -gt $after) {
        throw "$role missing replicated jump payment."
    }
}
if ($reportCount -eq 2) {
    $empty = "actor=$mole until=(?<time>[1-9]\d*) xyz=0{24} empty=True valid=True"
    $miss = Read-Mark host "mark-send kind=17 epoch=$epoch to=$sender $empty"
    if ($miss -cnotmatch $empty -or [long]$Matches.time -le [long]$deadline) { throw 'Stale empty report.' }
    $null = Read-Mark $reporter "mark-rx kind=17 bytes=$($RatLabWire.Effect) epoch=$epoch from=0 actor=$mole until=$($Matches.time) xyz=0{24} empty=True valid=True"
    $null = Read-Mark $reporter "mark-miss actor=$mole text=\[No rats in sight\] visible=True wait=0"
    Test-Expiry missMs 1400
}
Write-Output "Verified $Profile marks, reporter=$reporter target=$target epoch=$epoch"
