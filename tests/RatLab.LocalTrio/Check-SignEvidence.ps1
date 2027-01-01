#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][ValidatePattern('^trio17_[a-f0-9]{32}$')][string]$Token
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/SeatEvidence.ps1" -Scenario Sign
$peers = Read-SeatPeers 'sign( |[A-Z])|OK sign objects retired|OK (loose|ring) second use' '^itemRequest '
$server = $peers[0].hand

function Read-SignStep([string]$Key, [string]$Trace, $Sign, $Ring, $Loose) {
    $links = @()
    $hands = @{ Magician='-'; None='-' }
    $index = 0
    foreach ($holder in $Sign,$Ring,$Loose) {
        if ($holder) {
            $hands[$holder.job] = $items[$index]
            $links += "$($holder.actor)/$($holder.client)"
        } else { $links += '-/0' }
        $index++
    }
    foreach ($call in $Trace.Split(',')) {
        $before = Read-SeatRecord $server ("itemRequest r=$r call=$([regex]::Escape($call)) " +
            'held=(?<by>\d*) hand=(?<hand>\d*)') "host request $Key"
        if ($Key -ceq 'race' -and $call -ceq "S+$($loser.actor)" -and
            ($before.by -cne $winner.actor -or $before.hand)) { throw 'First pickup missing before second request' }
        if ($Key -cin 'loose','ring' -and !$call.StartsWith('S+')) {
            $other = if ($Ring) { $Ring.actor } else { '' }
            if ($before.hand -cne $items[0] -or $before.by -cne $other) { throw "Unconfirmed sign before $Key" }
        }
    }
    foreach ($peer in $peers) {
        $null = Read-SeatRecord $peer ("signStep r=$r key=$Key calls=$([regex]::Escape($Trace)) " +
            "sign=$($links[0]) ring=$($links[1]) loose=$($links[2]) hands=$($hands.Magician)/$($hands.None) control=True") "ownership $Key"
    }
}

function Read-SignWalk([string]$Key, $Holder) {
    foreach ($peer in $peers) {
        $walk = Read-SeatRecord $peer ("signWalk r=$r key=$Key magicianMm=(?<m>\d+) partnerMm=(?<p>\d+) " +
            "input=$($peer.job -cne 'Chef') holder=$($Holder.actor) owner=$($Holder.client)") "walk $Key"
        if ([int]$walk.m -lt 80 -or [int]$walk.p -lt 80 -or
            ($peer.job -ceq 'Magician' -and [int]$walk.m -lt 180) -or ($peer.job -ceq 'None' -and [int]$walk.p -lt 180)) {
            throw "$($peer.role) no replicated movement $Key"
        }
    }
}

foreach ($r in 1,2) {
    $seats = Read-SeatRoster $r Listen Magician
    $previous = $seats.epoch
    $m,$p = $seats.jobs.Magician,$seats.jobs.None
    foreach ($peer in $peers) {
        $row = Read-SeatRecord $peer "signItems r=$r sign=(?<s>$id) ring=(?<r>$id) loose=(?<l>$id)" 'stock item IDs'
        if ($peer.hostSide) {
            $items = $row.s,$row.r,$row.l
            foreach ($item in $items) {
                if (!$seats.actors.Add($item)) { throw 'Reused item ID' }
            }
        }
        if (($items -join '/') -cne ($row.s,$row.r,$row.l -join '/')) { throw 'Mismatched stock items' }
    }

    $winner,$loser = if ($server.queue.Peek() -cmatch " call=S\+$($m.actor) ") { $m,$p } else { $p,$m }
    Read-SignStep race "S+$($winner.actor),S+$($loser.actor)" $winner
    Read-SignStep foreign "S-$($loser.actor)" $winner
    Read-SignWalk race $winner
    if ($winner.job -ceq 'None') {
        Read-SignStep pass "S-$($p.actor)"
        Read-SignStep take "S+$($m.actor)" $m
    }
    $null = Read-SeatRecord $m "signF r=$r actor=$($m.actor) count=1 control=True" 'magician input'
    Read-SignStep exchange "S-$($m.actor)"
    foreach ($peer in $peers) {
        $swap = Read-SeatRecord $peer ("signSwap r=$r distanceMm=(?<d>\d+) driftMm=(?<s>\d+) " +
            'magicianErrorMm=(?<m>\d+) partnerErrorMm=(?<p>\d+)') 'exchange'
        if ([int]$swap.d -le 400 -or [int]$swap.s * 2 -ge [int]$swap.d -or [int]$swap.m -ge 160 -or [int]$swap.p -ge 160) {
            throw 'Incorrect landing or sign followed the swap'
        }
    }
    Read-SignStep retake "S+$($p.actor)" $p
    Read-SignStep stale "S-$($m.actor)" $p
    Read-SignWalk stale $p
    Read-SignStep release "S-$($p.actor)"

    $guest,$mate = if ($m.hostSide) { $p,$m } else { $m,$p }
    $g = $guest.actor
    $held = $null
    foreach ($key in 'loose','ring') {
        $second = 'L+'
        if ($key -ceq 'ring') {
            $held = $mate
            $second = 'R-'
            Read-SignStep carry "R+$($mate.actor)" $null $mate
        }
        $null = Read-SeatRecord $guest "OK $key second use precedes pickup acknowledgement" "guest timing $key"
        Read-SignStep $key "S+$g,$second$g" $guest $held
        Read-SignWalk $key $guest
        Read-SignStep "$key-drop" "S-$g" $null $held
        Read-SignStep "$key-resume" "L+$g" $null $held $guest
        Read-SignStep "$key-clear" "L-$g" $null $held
    }
    Read-SignStep done "R-$($mate.actor)"
    foreach ($peer in $peers) {
        $null = Read-SeatRecord $peer 'OK lobby retires match' 'round retirement'
        $null = Read-SeatRecord $peer 'OK sign objects retired' 'items retired'
        $null = Read-SeatRecord $peer "signLobby r=$r epoch=0 clear=True" 'sign cleanup'
    }
}
Complete-SeatEvidence 2
