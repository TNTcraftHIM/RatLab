#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][ValidatePattern('^trio17_[a-f0-9]{32}$')][string]$Token
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/SeatEvidence.ps1" -Scenario Props
$peers = Read-SeatPeers ('props|wearRequest |BOWL_|retired sight |' +
        'OK fresh props |OK original object and control |OK only the wearer |OK wearing charges |OK escape starts |' +
        'OK bowl phase |OK only the real bowl |OK one native occupied |OK one local bowl |OK visible, separate |OK grounded hexagon |' +
        'OK first F used |OK retry keeps |OK lift clears |OK only the original trickster |OK one original transfer |' +
        'OK trailing packets |OK original props ')

function Test-PropsItem {
    $pilot = $jobs.Puppeteer
    $chef = $jobs.Chef
    $item = $null
    $remaining = 20
    foreach ($stage in 'ready','worn','moving','taken','clear') {
        if ($stage -ceq 'worn') {
            $null = Read-SeatRecord $pilot "propsF r=$round actor=$($pilot.actor) count=1 control=True" "wear input $round"
            if (!$pilot.hostSide) {
                $null = Read-SeatRecord $peers[0] ("wearRequest r=$round message=Press role=$(Get-RatLabRoleKey 'Puppeteer') bytes=$($RatLabWire.Press) " +
                    "sender=$($pilot.client) item=$item epoch=$epoch valid=True") "wear request $round"
            }
            $null = Read-SeatRecord $peers[0] 'OK wearing charges one five-point fee' "wear fee $round"
        } elseif ($stage -ceq 'taken') {
            $null = Read-SeatRecord $pilot 'OK escape starts at the handoff' "handoff boost $round"
        }
        $masked = $stage -cin 'worn','moving'
        $holder = if ($masked) { $pilot } elseif ($stage -ceq 'taken') { $chef }
        $by = if ($holder) { $holder.actor } else { '-' }
        $owner = if ($holder) { $holder.client } else { '0' }
        foreach ($peer in $peers) {
            $record = Read-SeatRecord $peer ("props-item r=$round stage=$stage item=(?<item>$id) by=$by owner=$owner rat=False " +
                "pair=(?<pair>$id/$id) masked=$masked third=$masked wait=(?<wait>$number) boost=(?<boost>$number)") "item $round-$stage"
            if ($null -eq $item) { $item = $record.item }
            $pair = if ($masked) { "$($pilot.actor)/$item" } else { '0/0' }
            if ($record.item -cne $item -or [uint64]$item -in $actors -or $record.pair -cne $pair) {
                throw "$($peer.role) wrong object or disguise $round-$stage"
            }
            $wait = Read-SeatNumber $record.wait
            $boost = Read-SeatNumber $record.boost
            $local = $peer.job -ceq 'Puppeteer'
            if (($wait -gt 0) -ne ($local -and $stage -cne 'ready') -or $wait -gt $remaining -or
                ($boost -gt 0) -ne ($local -and $stage -ceq 'taken')) {
                throw "$($peer.role) wrong cooldown or boost $round-$stage"
            }
            if ($local -and $stage -cne 'ready') { $remaining = $wait }
            $null = Read-SeatRecord $peer "OK original object and control $stage" "object and control $round-$stage"
            $null = Read-SeatRecord $peer "OK only the wearer spends cooldown or escapes $stage" "local effects $round-$stage"
        }
    }
    return $item
}

function Test-PropsBowls {
    $rat = $jobs.Trickster
    $bowl = $null
    foreach ($step in 'ARM','SIX','CLEAR','GRAB','END') {
        if ($step -cin 'SIX','CLEAR') {
            $count = if ($step -ceq 'SIX') { 1 } else { 2 }
            $null = Read-SeatRecord $rat "propsF r=$round actor=$($rat.actor) count=$count control=True" "bowl input $round-$step"
        }
        $suffix = switch ($step) {
            ARM { 'entered=True real=1 groups=0 casts=0' }
            SIX { 'entered=True real=1 groups=1 meshes=5 interactive=0 casts=1' }
            CLEAR { 'entered=False cause=Lift meshes=0 casts=1 elapsedMs=(?<elapsed>\d+)' }
            GRAB { 'held=True meshes=0 casts=1' }
            END { 'empty=True meshes=0 casts=1' }
        }
        foreach ($peer in $peers) {
            if ($step -cin 'SIX','CLEAR') {
                $null = Read-SeatRecord $peer 'OK one native occupied bowl, same real rat and original set of containers' "stock bowl $round-$step"
                $null = Read-SeatRecord $peer 'OK one local bowl effect without pickups, colliders, players or network identities' "local copies $round-$step"
                foreach ($i in 0..4) {
                    $null = Read-SeatRecord $peer "OK visible, separate source mesh and materials for bowl $i" "replica $i at $round-$step"
                    $null = Read-SeatRecord $peer "OK grounded hexagon anchor, alternating scale and rendered chord for bowl $i" "geometry $i at $round-$step"
                }
            }
            $check = switch ($step) {
                ARM { 'only the real bowl covers the original body before F' }
                SIX { 'first F used the real bowl and started one cooldown' }
                CLEAR {
                    $null = Read-SeatRecord $peer 'OK retry keeps all five original replicas and the covered body' "retry $round"
                    'lift clears the effect before natural expiry without catching the rat'
                }
                GRAB { 'only the original trickster was caught' }
                END { 'bowl phase leaves three free players and no copies' }
            }
            $null = Read-SeatRecord $peer "OK $check" "bowl confirmation $round-$step"
            $record = Read-SeatRecord $peer ("BOWL_$step r=$round epoch=$epoch rat=$($rat.actor) " +
                "bowl=(?<bowl>$id) chef=$($jobs.Chef.actor) $suffix") "bowl $round-$step"
            if ($null -eq $bowl) { $bowl = $record.bowl }
            if ($record.bowl -cne $bowl -or [uint64]$bowl -in $actors -or $bowl -ceq $item) {
                throw "$($peer.role) inconsistent real bowl $round-$step"
            }
            if ($step -ceq 'CLEAR' -and [int]$record.elapsed -ge 3000) { throw "$($peer.role) late lift in round $round" }
        }
    }
    return $bowl
}

$previous = $null
foreach ($round in 1,2) {
    $seats = Read-SeatRoster $round Listen Puppeteer Trickster
    $epoch,$actors,$jobs = $seats.epoch,$seats.actors,$seats.jobs
    foreach ($peer in $peers) {
        $null = Read-SeatRecord $peer 'OK fresh props session with no stale shells' "clean round $round"
    }
    $item = Test-PropsItem
    foreach ($peer in $peers) {
        $null = Read-SeatRecord $peer 'OK bowl phase starts with empty hands and no previous doubles' "bowl setup $round"
    }
    $bowl = Test-PropsBowls
    $start = $null
    foreach ($peer in $peers) {
        $frames = if ($peer.hostSide) { '0' } else { '[1-9]\d*' }
        $taunts = @{ Chef=0; Puppeteer=1; Trickster=2 }[$peer.job]
        $requests = [int]($peer.hostSide -and !$jobs.Puppeteer.hostSide)
        $yaw = 2 * [int]($peer.hostSide -and !$jobs.Trickster.hostSide)
        $wireCount = [int](!$peer.hostSide)
        $null = Read-SeatRecord $peer 'OK one original transfer and a single bowl cast' "round $round transfer and cast"
        $end = Read-SeatRecord $peer ("propsEnd r=$round epoch=$epoch frames=$frames taunts=$taunts requests=$requests " +
            "yaw=$yaw casts=1 wire=$wireCount bowl=$bowl start=(?<start>$number) clear=True") "round $round counters"
        if ($null -eq $start) { $start = $end.start }
        if ($end.start -cne $start -or (Read-SeatNumber $start) -le 0) { throw "Different bowl cast start $round" }
        if ($peer.hostSide -and $round -eq 2) {
            while ($peer.queue.Count -and $peer.queue.Peek().StartsWith('retired sight ')) {
                $null = Read-SeatRecord $peer ("retired sight epoch=$epoch sender=$($jobs.Chef.client) " +
                    "chef=$($jobs.Chef.actor) rat=($($jobs.Puppeteer.actor)|$($jobs.Trickster.actor)) valid=True") 'retired sight'
            }
        }
        $null = Read-SeatRecord $peer 'OK lobby retires match' "round $round retirement"
        $null = Read-SeatRecord $peer 'OK original props and bowls cleared in lobby' "round $round prop cleanup"
        $null = Read-SeatRecord $peer 'OK trailing packets match retired round' "retired packets $round"
        $null = Read-SeatRecord $peer "propsLobby r=$round epoch=0 clear=True" "round $round lobby cleanup"
    }
    $previous = $epoch
}
Complete-SeatEvidence 2
