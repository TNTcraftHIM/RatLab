#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][ValidatePattern('^trio17_[a-f0-9]{32}$')][string]$Token
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/SeatEvidence.ps1" -Scenario Door
$peers = Read-SeatPeers ('door|OK door and ghost retired|OK (straight|swing|carry)-walk-|' +
    'OK stock interaction |OK only the host received |OK no role input |OK straight |OK chef still at ')
$server = $peers[0]

# Use the real closed leaf and capsule. A chef standing short of the door or
# still walking into it would exercise a different rule.
function Read-DoorContact {
    foreach ($peer in $peers) {
        $null = Read-SeatRecord $peer 'OK straight closed door contact at rest' 'closed contact'
    }
    $hit = Read-SeatRecord $cook ("doorContact r=$r door=$door depth=(?<depth>\d+) across=(?<side>-?\d+) " +
        'radius=(?<radius>[1-9]\d*) skin=(?<skin>[1-9]\d*) face=(?<face>[1-9]\d*) gap=(?<gap>-?\d+) push=(?<push>[1-9]\d*) ' +
        'moved=(?<moved>\d+) min=(?<min>[1-9]\d*) sync=(?<sync>[1-9]\d*) still=True') 'closed contact'
    $gap = [int]$hit.depth - [int]$hit.radius - [int]$hit.face
    if ($gap -ne [int]$hit.gap -or [Math]::Abs($gap) -gt [int]$hit.skin + [int]$hit.min -or
        [int]$hit.moved -gt [int]$hit.min -or [int]$hit.push -lt [int]$hit.min) { throw "Wrong contact $r" }
    return $hit
}

# DoorMoves records millimetres from the sill. Keep the same start and exit sides
# for the three snapshots and for the host at the instant each request arrived.
function Assert-DoorDepth([int]$Depth) {
    if ($key -ceq 'straight' -and $n -in 3,4,10) {
        if ($Depth -le [int]$contact.radius -or [Math]::Abs($Depth - [int]$contact.depth) -gt [int]$contact.sync) {
            throw "Wrong depth $key $n"
        }
        return
    }
    $from = if ($held) { -$Depth } else { $Depth }
    if (($n -le 4 -and $from -lt 750) -or ($n -eq 5 -and $from -le 0) -or
        ($n -in 6,7 -and [Math]::Abs($Depth) -gt 150) -or ($n -eq 8 -and $from -ge -$clearance)) {
        throw "Wrong depth $key $n"
    }
}

function Read-DoorPosition([int]$N) {
    if ($n -ne 1) {
        $leg = if ($n -eq 6) { 'in' } else { 'out' }
        $null = Read-SeatRecord $cook "OK $key-walk-$leg continuous native movement" "chef walk $key $leg"
    }
    foreach ($peer in $peers) {
        $at = Read-SeatRecord $peer "doorAt $stage door=$door depth=(?<depth>-?\d+) across=(?<side>-?\d+) held=$held" "position $key $n"
        Assert-DoorDepth $at.depth
        $side = [int]$at.side
        if ($n -eq 1) { $peer.start = $side }
        if (($n -eq 1 -and ($held ? $side -lt 300 : [Math]::Abs($side) -gt 200)) -or
            ($n -ne 1 -and [Math]::Abs($side) -gt 240) -or ($n -eq 6 -and $held -and $peer.start - $side -lt 150)) {
            throw "$($peer.role) wrong path $key $n"
        }
    }
}

# The west hinge sits half a door width south of the sill centre. The chef
# has crossed the sill but the closing leaf could still hit the capsule.
function Read-DoorExit($Request) {
    $out = -[int]$Request.depth
    $fromHinge = [int]$Request.side + [int]$Request.half
    if ($out -le [int]$Request.radius -or $out -gt 2 * [int]$Request.half -or [int]$Request.dx -ge 0 -or
        [Math]::Abs([int]$Request.side) -gt [int]$Request.half -or
        $out * $out + $fromHinge * $fromHinge -ge $clearance * $clearance) { throw "Wrong swing exit $r" }
    $walk = Read-SeatRecord $cook ("doorSwingWalk r=$r steps=(?<steps>\d+) zone=(?<zone>[1-9]\d*) " +
        'stopped=0 reverseMm=0 peakMm=(?<peak>[1-9]\d*)') "swing walk $r"
    if ([int]$walk.steps -le 1 -or [int]$walk.zone -gt [int]$walk.steps -or [int]$walk.peak -gt 170) {
        throw "Invalid swing walk $r"
    }
    Read-DoorPosition 8
}

# A block while the hinge is still moving or the chef is already on the sill
# cannot demonstrate the velocity-based check in RoomDoor.InDoorway.
function Assert-DoorApproach($Request) {
    $depth = [double]$Request.depth
    if ([Math]::Abs($depth) -le [int]$Request.radius -or $depth * [int]$Request.dx -ge 0 -or
        ($held -and ([int]$Request.side -le 0 -or [int]$Request.dz -ge 0))) { throw "Wrong approach $key" }
    $shift = -$depth * [int]$Request.dz / [int]$Request.dx
    if ([Math]::Abs([int]$Request.side + $shift) -gt [int]$Request.half -or
        $depth * $depth + $shift * $shift -gt [Math]::Pow($Request.reach,2)) { throw "Unreachable approach $key" }
}

# Keep sends, receives and snapshots in the same queue. A door staying open without a
# request, or a repeated request after the chef has moved, must not count as a block.
foreach ($r in 1,2) {
    $seats = Read-SeatRoster $r Listen Magician
    $previous = $seats.epoch
    $cook,$pilot,$live = $seats.jobs.Chef,$seats.jobs.Magician,$seats.jobs.None
    foreach ($peer in $peers) {
        $row = Read-SeatRecord $peer ("doorGhost r=$r old=$($pilot.actor) ghost=(?<ghost>$id) owner=$($pilot.client) " +
            "live=$($live.actor) door=(?<door>(?<object>$id)/$id) small=(?<small>[1-9]\d*) full=(?<full>[1-9]\d*)") "dead rat $r"
        if ($peer.hostSide) {
            $fixture = $row
            if (!$seats.actors.Add($row.ghost) -or !$seats.actors.Add($row.object)) { throw "Reused ghost or door ID $r" }
            if ([int]$row.small -ge [int]$row.full) { throw "No distinct small opening $r" }
        }
        if ($fixture[0] -cne $row[0]) { throw "Inconsistent ghost or door $r" }
    }
    $door = $fixture.door
    foreach ($key in 'straight','swing','carry') {
        $held = $key -ceq 'carry'
        $swing = $key -ceq 'swing'
        $stage = "r=$r key=$key"
        # Carry repeats the ghost's small opening (0) so the chef pushes from a gap.
        $actions = if ($held) { 1,2,0,3,4,5,6,7,8 } elseif ($swing) { 3,9,8 } else { 1,2,3,4,10,5,6,7,8 }
        $target = 0
        Read-DoorPosition 1
        foreach ($n in $actions) {
            if ($key -ceq 'straight' -and $n -eq 3) { $contact = Read-DoorContact }
            if ($n -eq 10) {
                foreach ($peer in $peers) {
                    $null = Read-SeatRecord $peer "OK chef still at the closed leaf's contact position" 'stationary chef'
                }
            }
            if (!$swing -and $n -in 6,8) { Read-DoorPosition $n }
            $action = "$stage n=$n door=$door"
            $sender,$actor = if ($n -eq 3) { $cook,$cook.actor } else { $pilot,$fixture.ghost }
            $null = Read-SeatRecord $sender "OK stock interaction $n on the controlled body" "stock $key $n"
            $null = Read-SeatRecord $sender "doorSend $action actor=$actor" "send $key $n"
            $motion = if ($n -in 5,9,10) {
                ' side=(?<side>-?\d+) dx=(?<dx>-?\d+) dz=(?<dz>-?\d+) radius=(?<radius>[1-9]\d*) reach=(?<reach>[1-9]\d*) half=(?<half>[1-9]\d*)'
            }
            $ran = $n -in 0,1,2,3,8
            $request = Read-SeatRecord $server ("doorRecv $action sender=$($sender.client) ran=$ran before=$target " +
                "after=(?<after>-?\d+) error=(?<error>\d+) depth=(?<depth>-?\d+) held=$held$motion") "receive $key $n"
            if (([int]$request.error -ge 1000) -ne ($n -eq 4)) { throw "Wrong door swing $key $n" }
            # At the exit the entire capsule, including its trailing edge, must clear the leaf.
            if ($motion) { $clearance = 2 * [int]$request.half + [int]$request.radius }
            Assert-DoorDepth $request.depth
            if ($n -eq 5) { Assert-DoorApproach $request }
            if ($n -eq 10 -and ($request.dx -cne '0' -or $request.dz -cne '0' -or $request.radius -cne $contact.radius -or
                [Math]::Abs([int]$request.side) -gt [int]$request.half -or
                [Math]::Abs([int]$request.side - [int]$contact.side) -gt [int]$contact.sync)) { throw "Expected stationary chef $r" }
            $after = [int]$request.after
            $expected = if ($n -in 0,1) { $fixture.small } elseif ($n -in 2,8) { 0 } else { $fixture.full }
            if ([Math]::Abs($after) -ne $expected -or (!$ran -and $after -ne $target) -or (!$held -and $n -eq 3 -and $after -gt 0)) {
                throw "Wrong target $key $n"
            }
            $target = $after
            if ($n -eq 9) { Read-DoorExit $request }
            if ($n -in 0,1,2,4,7,9,10) {
                foreach ($peer in $peers) {
                    $null = Read-SeatRecord $peer "doorSeen $action angle=$target error=\d{1,3}" "replication $key $n"
                    if ($n -eq 10) { $null = Read-SeatRecord $peer 'OK straight stepped back at rest' 'retreat' }
                }
            }
        }
        foreach ($peer in $peers) {
            $null = Read-SeatRecord $peer "doorClosed $stage door=$door angle=0 error=\d{1,3} held=$held" "closed $key"
            $null = Read-SeatRecord $peer 'OK only the host received the complete sequence' "request count $key"
        }
    }
    foreach ($peer in $peers) {
        $null = Read-SeatRecord $peer 'OK no role input during door interactions' 'role input'
        $null = Read-SeatRecord $peer 'OK lobby retires match' 'round retirement'
        $null = Read-SeatRecord $peer 'OK door and ghost retired' 'objects retired'
        $null = Read-SeatRecord $peer "doorLobby r=$r epoch=0 clear=True" 'door cleanup'
    }
}
Complete-SeatEvidence 2
