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
$pilot = $Seats[$target].actor
$mole = $Seats[$reporter].actor
$sender = $Seats[$reporter].local
$balance = 'before=(?<before>[0-9A-F]{8}) after=(?<after>[0-9A-F]{8})'
$key = Get-RatLabRoleKey Shepherd
$eyeKey = Get-RatLabRoleKey Mole
$requests = if ($reportCount -eq 2) { 3 } else { 1 }
function Read-Mark([string]$Role, [string]$Pattern) {
    $hits = @($Records[$Role] -cmatch " $Pattern$suffix$")
    if ($hits.Count -ne 1) { throw "$Role invalid mark evidence for $Pattern$suffix" }
    return $hits[0].Substring(0, $hits[0].Length - $suffix.Length)
}
function Read-Hunger([string]$Bits) {
    $value = [BitConverter]::Int32BitsToSingle([Convert]::ToInt32($Bits,16))
    if (!($value -ge 0 -and $value -le 1)) { throw 'Invalid hunger measurement.' }
    [double]$value
}
function Test-Cheese([string]$Stage) {
    foreach ($role in 'host','one','two') {
        $meal = Read-Mark $role "mark-$Stage mole=$mole $balance eatSounds=1"
        if ($meal -cnotmatch $balance) { throw "$role missing native $Stage." }
        $beforeMeal = Read-Hunger $Matches.before
        $afterMeal = Read-Hunger $Matches.after
        if ($beforeMeal -ge .5 -or $afterMeal -le .5 -or [math]::Abs($afterMeal - $beforeMeal - .5) -gt .02) {
            throw "$role missing native $Stage."
        }
    }
}
function Read-Position([string]$Bits) {
    foreach ($offset in 0,8,16) {
        $value = [BitConverter]::Int32BitsToSingle([Convert]::ToInt32($Bits.Substring($offset,8),16))
        if (![single]::IsFinite($value)) { throw 'Nonfinite jump position.' }
        [double]$value
    }
}
$suffix = ''
foreach ($role in 'host','one','two') {
    $null = Read-Mark $role "mark-profile=$Profile"
    $sent = if ($role -ceq 'host') { $reportCount } else { 0 }
    $got = if ($role -ceq $reporter) { $reportCount } else { 0 }
    $taunts = if ($role -ceq $reporter) { $requests } elseif ($role -ceq $target) { 1 } else { 0 }
    $reports = if ($role -ceq 'host') { $requests } else { 0 }
    $null = Read-Mark $role "mark-count sentEcho=$sent sentMark=$sent received=$got reports=$reports taunts=$taunts leaks=0"

    $order = @('profile')
    foreach ($phase in 1..$reportCount) {
        $events = if ($role -ceq 'host') { 'paid send send eyes cue look fixed ready arrived smoke landed motion jump restored' }
            elseif ($role -ceq $reporter) { 'rx eyes pin look fixed ready smoke motion expired restored' }
            else { 'eyes look ready smoke motion restored' }
        if ($phase -eq 2) {
            $events = if ($role -ceq 'host') { "denied snack $events" }
                elseif ($role -ceq $reporter) { "refused snack view $events" }
                else { "snack $events" }
        }
        if ($phase -eq $reportCount) {
            $events += ' meal'
            if ($role -cne $target) { $events += ' cooldown' }
        }
        $order += @($events.Split(' ') | ForEach-Object { "$_/$phase" })
    }
    $order += 'count'
    $actual = foreach ($line in $Records[$role]) {
        if ($line -cnotmatch ' mark-([a-z]+)[ =]') { throw "$role invalid mark evidence." }
        $event = $Matches[1]
        if ($line -cmatch ' phase=(\d+)$') { "$event/$($Matches[1])" } else { $event }
    }
    if (($actual -join ' ') -cne ($order -join ' ')) { throw "$role wrong report order or private data leak." }
}

$firstCue = ''
foreach ($phase in 1..$reportCount) {
    $suffix = " phase=$phase"
    $empty = $phase -eq 2
    $actor = if ($empty) { $mole } else { $pilot }
    $positive = 'until=(?<time>[1-9]\d*) xyz=(?<point>[0-9A-F]{24})' + " empty=$empty valid=True"
    $echo = Read-Mark host "mark-send kind=8 epoch=$epoch to=0 actor=$actor $positive"
    if ($echo -cnotmatch $positive -or $Matches.point -ceq ('0' * 24)) { throw 'Invalid chef marker position.' }
    $deadline = $Matches.time
    $point = $Matches.point
    $until = [BitConverter]::Int64BitsToDouble([long]$deadline)
    $same = "actor=$actor until=$deadline xyz=$point empty=$empty valid=True"
    $null = Read-Mark host "mark-send kind=17 epoch=$epoch to=$sender $same"
    $null = Read-Mark $reporter "mark-rx kind=17 bytes=$($RatLabWire.Effect) epoch=$epoch from=0 $same"
    $text = if ($empty) { 'Pinged your location\.' } else { 'Pinged 1' }
    $pin = Read-Mark $reporter "mark-pin target=$actor text=\[$text\] visible=True cooldown=45 waitMs=\d+"
    $wait = [int]($pin.Split('=')[-1])
    if ($wait -lt 42000 -or $wait -gt 45000) { throw 'Wrong report cooldown.' }
    $cue = Read-Mark host "mark-cue target=$actor text=\[按 .+ 传送\] visible=True tones=1"
    if ($cue -cnotmatch ' text=\[(.+)\] visible=True') { throw 'Missing chef prompt.' }
    if (!$empty) {
        $firstCue = $Matches[1]
        $firstUntil = $until
    } else {
        if ($Matches[1] -cne $firstCue) { throw 'Chef prompt disclosed the miss.' }
        if ($until -lt $firstUntil + 45) { throw 'Early second report.' }
        $denied = Read-Mark host "mark-denied epoch=$epoch mole=$mole $balance"
        if ($denied -cnotmatch $balance -or $Matches.before -cne $Matches.after -or (Read-Hunger $Matches.before) -ge .5) {
            throw 'Wrong hungry refusal.'
        }
        $null = Read-Mark $reporter "mark-refused epoch=$epoch from=0 role=$eyeKey key=mole\.hungry"
        $view = Read-Mark $reporter "mark-view target=$pilot behind=True mole=$mole xyz=[0-9A-F]{24}"
        $own = Read-Position ($view.Split('=')[-1])
        $mark = Read-Position $point
        $offset2 = 0
        foreach ($i in 0..2) { $offset2 += [math]::Pow($mark[$i] - $own[$i],2) }
        if ($offset2 -ge .12*.12) { throw 'Empty ping missed the reporting rat.' }
        Test-Cheese snack
    }
    foreach ($role in 'host',$reporter) {
        $line = Read-Mark $role "mark-fixed actor=$actor xyz=$point movedMm=\d+"
        if ([int]($line.Split('=')[-1]) -lt 60) { throw "$role target never moved away from the marker." }
    }
    $expired = Read-Mark $reporter 'mark-expired lateMs=\d+'
    if ([int]($expired.Split('=')[-1]) -ge 300) { throw 'Mark expiry outside timing window.' }
    if ($phase -eq $reportCount) {
        Test-Cheese meal
        foreach ($role in 'host',$reporter) {
            $stamp = 'mark-cooldown now=([1-9]\d*) waitMs=([1-9]\d*)'
            $cooldown = Read-Mark $role $stamp
            if ($cooldown -cnotmatch $stamp) { throw 'Missing post-meal cooldown.' }
            $now = [BitConverter]::Int64BitsToDouble([long]$Matches[1])
            $tolerance = if ($role -ceq 'host') { .0015 } else { .501 }
            if (!($now -ge $until - .001 -and [math]::Abs($now + [int]$Matches[2] / 1000.0 - ($until - 3 + 45)) -lt $tolerance)) {
                throw "$role meal changed report deadline."
            }
        }
    }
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

    # Local host acknowledgement and broadcast must agree with both independent wire copies.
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
    $paid = Read-Mark host "mark-paid epoch=$epoch mole=$mole owner=$sender $balance"
    if ($paid -cnotmatch $balance) { throw 'Missing report payment.' }
    $before = Read-Hunger $Matches.before
    $after = Read-Hunger $Matches.after
    if ($before - $after -ne .5) { throw 'Wrong report payment.' }
    $landed = Read-Mark host "mark-landed epoch=$epoch mole=$mole $balance"
    if ($landed -cnotmatch $balance -or $Matches.before -cne $Matches.after -or
        (Read-Hunger $Matches.before) -gt $after) { throw 'Landing changed fullness.' }

    foreach ($role in 'host','one','two') {
        $direction = if ($role -ceq 'host') { 'tx data=8' } else { 'rx bytes=30 from=0' }
        $null = Read-Mark $role "mark-eyes $direction epoch=$epoch role=$eyeKey owner=$sender code=1 until=$deadline"
        $visible = if ($role -ceq $target) { 'True' } else { '(?:True|False)' }
        $null = Read-Mark $role "mark-look mole=$mole red=True visible=$visible"
        $null = Read-Mark $role "mark-restored mole=$mole until=$deadline"
        $job = if ($role -ceq $reporter) { 'Mole' } else { $Seats[$role].job }
        $seat = "job=$job actor=$($Seats[$role].actor)"
        $ready = Read-Mark $role "mark-ready $seat chef=$chef $balance start=[0-9A-F]{24}"
        if ($ready -cnotmatch $balance) { throw "$role missing ready balance." }
        # The native hunger tick continues. Bracket the exact host debit before the jump is armed.
        $jumpBalance = Read-Hunger $Matches.after
        if ((Read-Hunger $Matches.before) -lt $before -or $jumpBalance -gt $after -or $jumpBalance -ge .5) {
            throw "$role missing replicated report payment."
        }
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
        $motion = "mark-motion chef=$chef travelMm=(\d+) mole=$mole driftMm=(\d+) $balance puffs=2 sounds=$sounds red=True"
        $line = Read-Mark $role $motion
        if ($line -cnotmatch $motion -or [int]$Matches[1] -lt 450 -or [int]$Matches[2] -gt 80) {
            throw "$role chef did not move alone."
        }
        # A native tick is 1/280 per second in this fixture. Even the whole 3s window costs under two points.
        $remaining = Read-Hunger $Matches.after
        if ((Read-Hunger $Matches.before) -ne $jumpBalance -or $remaining -gt $jumpBalance -or $after - $remaining -gt .02) {
            throw "$role wrong balance across jump."
        }
    }
}
Write-Output "Verified $Profile marks, reporter=$reporter target=$target epoch=$epoch"
