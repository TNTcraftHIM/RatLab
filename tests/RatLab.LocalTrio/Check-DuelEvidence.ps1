#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][ValidatePattern('^trio17_[a-f0-9]{32}$')][string]$Token
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/SeatEvidence.ps1" -Scenario Duel
$peers = Read-SeatPeers ('duel|OK duel |OK independent third seat |OK temporary flash preference|' +
    'OK same gun, target, |OK active personal view |OK loss returned ')
$epochs = [Collections.Generic.HashSet[uint32]]::new()
$previous = $null
# Pin the default in docs/design.md (枪手) even if all three clients agree on the wrong loadout.
$initialAmmo = 4

foreach ($round in 1..4) {
    $seats = Read-SeatRoster $round Gunslinger Scout
    if (!$epochs.Add($seats.epoch)) { throw "Reused duel epoch $round" }
    $previous = $seats.epoch

    # Host and one swap sides. Either mouse may draw Scout, including the spectator.
    $target = $peers[$round % 2]
    $witness = $peers[2]
    $mode = @('hit','hit','empty','timeout')[$round - 1]
    $win = $mode -ceq 'hit'
    $flash = $round % 2 -eq 1
    $phase = if ($win) { 'Won' } else { 'Lost' }
    $shots = @{ hit=1; empty=$initialAmmo; timeout=0 }[$mode]
    $fire = if ($win) { 'hit','refire' } else { @('miss') * $shots }

    foreach ($peer in $peers) {
        $cook = $peer.job -ceq 'Chef'
        $victim = $peer.role -ceq $target.role
        $null = Read-SeatRecord $peer 'OK independent third seat and updated wire' "duel protocol $round"
        $null = Read-SeatRecord $peer 'OK temporary flash preference' "flash preference $round"
        $ready = Read-SeatRecord $peer ("duelReady r=$round mode=$mode target=$($target.actor)/$($target.client) " +
            "witness=$($witness.actor)/$($witness.client) gun=(?<gun>$id) flash=$flash") "participants $round"
        if ($peer.hostSide) {
            $gun = $ready.gun
            if (!$seats.actors.Add([uint64]$gun)) { throw "Gun reused an actor ID $round" }
        }
        if ($gun -cne $ready.gun) { throw "Different duel gun $round" }
        $null = Read-SeatRecord $peer 'OK same gun, target, spectator and flash preference' "shared setup $round"
        if ($cook) {
            $trigger = Read-SeatRecord $peer "duelInput r=$round action=challenge frame=(?<frame>[1-9]\d*)" "challenge input $round"
            $lastFrame = [int]$trigger.frame
        }

        # A host target gets the effect locally. No other seat may see a packet, hear it or show a red edge.
        $packet = [int]($victim -and !$peer.hostSide)
        $actor = if ($victim) { $target.actor } else { '0' }
        $when = if ($victim) { '[1-9]\d*' } else { '0' }
        $warning = Read-SeatRecord $peer ("duelWarning r=$round packets=$packet sounds=$([int]$victim) " +
            "red=$($victim -and $flash) actor=$actor at=(?<at>$when) due=(?<due>$when)") "private warning $round"
        $null = Read-SeatRecord $peer 'OK duel warning reached only the target' "warning isolation $round"

        $hostTime = if ($peer.hostSide) { '[1-9]\d*' } else { '0' }
        $stage = Read-SeatRecord $peer ("duelStage r=$round lock=(?<lock>$hostTime) pull=(?<pull>$hostTime) " +
            "entered=(?<entered>[1-9]\d*) deadline=(?<deadline>[1-9]\d*) ammo=$initialAmmo") "entry $round"
        if ($peer.hostSide) {
            $locked = [long]$stage.lock
            $pull = [long]$stage.pull
            $deadline = [long]$stage.deadline
            # BeamRules uses 250 ms. The ten-second duel clock starts on actual entry, after the beam.
            $start = $deadline - 10000
            if ([math]::Abs($pull - $locked - 250) -gt 1 -or $start -lt $pull) { throw "Wrong beam timing $round" }
        }
        if ($victim -and ([long]$warning.due -ne $pull -or [long]$warning.at -lt $locked - 100 -or
            [long]$warning.at -gt $pull)) { throw "Wrong warning deadline or playback $round" }
        if ([long]$stage.deadline -ne $deadline -or [math]::Abs([long]$stage.entered - $start) -gt 160) {
            throw "Wrong duel clock $round on $($peer.role)"
        }
        $null = Read-SeatRecord $peer 'OK active personal view identifies both players and gun' "active view $round"

        if ($cook) {
            foreach ($action in $fire) {
                $press = Read-SeatRecord $peer "duelInput r=$round action=$action frame=(?<frame>[1-9]\d*)" "$action input $round"
                if ([int]$press.frame -le $lastFrame) { throw "Repeated or out-of-order shot frame $round" }
                $lastFrame = [int]$press.frame
            }
        }
        $shotCount = if ($peer.hostSide) { $shots } else { 0 }
        $last = if ($shotCount) { '[1-9]\d*' } else { '0' }
        $observation = if ($win) { '[1-9]\d*' } else { '0' }
        $end = Read-SeatRecord $peer ("duelEnd r=$round phase=$phase shots=$shotCount last=(?<last>$last) " +
            "hit=(?<hit>$observation) until=(?<until>$observation) left=(?<left>[1-9]\d*) " +
            "frozen=(?<frozen>$observation) drift=(?<drift>\d+) refire=$($cook -and $win) home=(?<home>\d+) ammo=$($initialAmmo-$shots)") "duel result $round"
        if ($peer.hostSide) {
            $shotAt = [long]$end.last
            if ($shotCount -and ($shotAt -lt $start -or $shotAt -ge $deadline)) { throw "Shot outside duel $round" }
        }
        $left = [long]$end.left
        $homeLimit = if ($cook -or $victim) { 180 } else { 0 }
        $driftLimit = if ($win -and ($cook -or $victim)) { 40 } else { 0 }
        if ($left -le [long]$stage.entered -or [int]$end.home -gt $homeLimit -or [int]$end.drift -gt $driftLimit) {
            throw "Unexpected movement or return $round on $($peer.role)"
        }
        if ($win) {
            # The shared Hit deadline is authoritative. Local observation can start one or more frames later.
            if ($peer.hostSide) {
                $until = [long]$end.until
                if ([math]::Abs($until - $shotAt - 300) -gt 2 -or $left -lt $until) { throw "Wrong 300 ms hold $round" }
            }
            $observed = $left - [long]$end.hit
            if ([long]$end.until -ne $until -or [long]$end.hit -lt [long]$stage.entered -or
                [int]$end.frozen -lt 2 -or $observed -lt 100 -or $observed -gt 550 -or
                [math]::Abs($left - $until) -gt 160) { throw "Invalid hit observation $round on $($peer.role)" }
            $null = Read-SeatRecord $peer 'OK duel held the result and blocked movement and firing' "frozen controls $round"
        } else {
            if ($mode -ceq 'empty') {
                if ([math]::Abs($left - $shotAt) -gt 200) { throw "Delayed empty-gun return $round" }
            } elseif ([math]::Abs($left - $deadline) -gt 180) { throw "Incorrect timeout return $round" }
            $null = Read-SeatRecord $peer 'OK loss returned without the hit pause' "loss without hold $round"
        }
        $null = Read-SeatRecord $peer 'OK duel returned both bodies without an extra shot' "return $round"
        $null = Read-SeatRecord $peer 'OK temporary flash preference' "flash reset $round"
        $null = Read-SeatRecord $peer 'OK lobby retires match' "round retirement $round"
        $null = Read-SeatRecord $peer 'OK duel state retired in lobby' "duel cleanup $round"
        $null = Read-SeatRecord $peer "duelLobby r=$round epoch=0 clear=True" "lobby cleanup $round"
    }
}
Complete-SeatEvidence 4
