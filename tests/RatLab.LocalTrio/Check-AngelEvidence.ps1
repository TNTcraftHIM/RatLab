#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][ValidatePattern('^trio17_[a-f0-9]{32}$')][string]$Token
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/SeatEvidence.ps1" -Scenario Angel
$peers = Read-SeatPeers ('angel|ritual |retired sight |OK angel score |OK angel state retired |' +
    'OK same pre-draw original scores |OK (ghost|mouse) (has native owner controls|retains native ownership)')

# A shared identity cannot be invented independently by the observer or borrowed from a live object.
function Add-AngelObject([string]$Value, [string]$Stage) {
    if (!$actors.Add([uint64]$Value)) { throw "Reused $Stage object in round $round" }
}

$previous = $null
foreach ($round in 1,2) {
    $seats = Read-SeatRoster $round Listen Tarot
    $epoch,$actors,$jobs = $seats.epoch,$seats.actors,$seats.jobs
    $caster,$partner,$chef = $jobs.Tarot,$jobs.None,$jobs.Chef
    $old,$owner = $partner.actor,$partner.client
    $altar = $ghost = $body = $deadline = $null
    $revive = $round -eq 2
    $card = if ($revive) { 15 } else { 1 }
    foreach ($peer in $peers) {
        $start = Read-SeatRecord $peer "angelStart r=$round altar=(?<altar>$id) uses=3 stars=(?<stars>[1-9]\d*) clean=True" "initial snapshot $round"
        if ($peer.hostSide) {
            $altar = $start.altar
            $stars = [int]$start.stars
            Add-AngelObject $altar 'altar'
        }
        if ($start.altar -cne $altar) { throw "Different altar $round" }
        if ($start.stars -cne [string]$stars) { throw "Different initial rating $round" }
        if ($revive) {
            if ($peer.job -ceq 'None') {
                $null = Read-SeatRecord $peer 'OK ghost has native owner controls' 'ghost owner controls'
            }
            $null = Read-SeatRecord $peer 'OK ghost retains native ownership' 'replicated ghost movement'
            $death = Read-SeatRecord $peer ("angelGhost r=2 old=$old ghost=(?<ghost>$id) owner=$owner parked=999 " +
                'splitMm=(?<split>\d+) altarMm=(?<gap>\d+) movedMm=(?<move>\d+) control=True') 'controlled death ghost'
            if ($peer.hostSide) {
                $ghost = $death.ghost
                Add-AngelObject $ghost 'ghost'
            }
            if ($death.ghost -cne $ghost -or [int]$death.split -lt 1000 -or [int]$death.gap -lt 1000 -or
                [int]$death.move -lt 80) { throw "$($peer.role) wrong ghost or position" }
        } else {
            $ghost = '-'
        }
    }

    # Both opening tickets must select Angel. In the first round only, 94 tickets remain
    # after excluding the failed Angel and Fool. Sun occupies indices 6 through 11.
    $self = "actor=$($caster.actor)"
    $null = Read-SeatRecord $caster "angelAim r=$round $self target=$($caster.actor) empty=True" "self aim $round"
    foreach ($peer in $peers) {
        $null = Read-SeatRecord $peer 'OK same pre-draw original scores on all peers' "pre-draw snapshot $round"
    }
    $null = Read-SeatRecord $caster "angelF r=$round $self count=1 control=True" "caster F $round"
    if (!$revive) {
        $retry = Read-SeatRecord $peers[0] ('angelRedraw r=1 ticket=(?:[6-9]|1[01]) excluded=32896 ' +
            "before=(?<before>$number) after=(?<after>$number) mateBefore=(?<mateBefore>$number) mateAfter=(?<mateAfter>$number)") 'weighted Sun redraw'
        $before = Read-SeatNumber $retry.before
        $mate = Read-SeatNumber $retry.mateBefore
        if ($before -le 0 -or $before -ge .99 -or (Read-SeatNumber $retry.after) -ne 1 -or
            $mate -gt 1 -or $mate -ne (Read-SeatNumber $retry.mateAfter)) { throw 'Wrong Sun fullness change' }
    }
    $draw = Read-SeatRecord $peers[0] ("angelDraw r=$round ticket=[89] caster=$($caster.actor) target=$($caster.actor) " +
        "card=$card reveal=$card sent=2 revived=$([int]$revive) partner=(?<partner>$id) picks=$(3-$round)") "Angel draw $round"

    foreach ($peer in $peers) {
        $life = Read-SeatRecord $peer ("angelLife r=$round owner=$owner old=$old ghost=$ghost body=(?<body>$id) " +
            "actor=$owner live=1 corpse=$revive gone=True errorMm=(?<error>\d+)") "control and custody $round"
        if ($peer.hostSide) {
            $body = $life.body
            if ($revive) { Add-AngelObject $body 'new rat' }
        }
        if ($life.body -cne $body -or (!$revive -and ($body -cne $old -or [int]$life.error -ne 0)) -or
            [int]$life.error -gt 300) { throw "$($peer.role) wrong body or landing $round" }

        # Use the identity observed through native revival as the independent reference. A body ID can be zero.
        $linked = if ($revive) { $body } else { '0' }
        if ($draw.partner -cne $linked) { throw "Wrong Angel partner $round" }
        $actor = if ($peer.job -ceq 'None') { $body } else { $peer.actor }
        $prefix = "angelCard r=$round actor=$actor "
        if ($peer.job -ceq 'Chef') {
            $null = Read-SeatRecord $peer ($prefix + 'seen=0 wire=0 card=0 reveal=0 until=0 face=0 flashed=False view=none partner=0') "chef privacy $round"
        } else {
            # The reader draws for themselves. After a real revival the card names the revived mouse and then the reader.
            $title = if ($revive) { '天使' } else { '太阳' }
            $effect = if ($revive) { '复活了' } else { '饱食度回满了' }
            $shown = if ($revive) { $partner } else { $caster }
            $heading = if ($peer.role -ceq $shown.role) { '你' } else { $shown.role }
            $by = if (!$revive) { '-' } elseif ($peer.role -ceq $caster.role) { '由你抽的' } else { "由 $($caster.role) 抽的" }
            $canvas = Read-SeatRecord $peer ("angelCanvas r=$round viewer=$actor caster=$($caster.actor) " +
                "target=$($caster.actor) revived=$linked heading=$heading " +
                "title=$title effect=$effect by=$by vertices=(?<vertices>\d+)") "named Angel canvas $round"
            if ([int]$canvas.vertices -lt 4) { throw "$($peer.role) incomplete card mesh $round" }
            $receipt = Read-SeatRecord $peer ($prefix + "seen=1 wire=$([int](!$peer.hostSide)) card=$card reveal=$card " +
                "until=(?<until>$number) face=$card flashed=False view=rat partner=$linked") "mouse result $round"
            if ($null -eq $deadline) { $deadline = $receipt.until }
            if ((Read-SeatNumber $receipt.until) -le 0 -or $receipt.until -cne $deadline) { throw "Wrong card deadline $round" }
        }
        if ($peer.job -ceq 'None') {
            $null = Read-SeatRecord $peer 'OK mouse has native owner controls' "mouse owner controls $round"
        }
        $null = Read-SeatRecord $peer 'OK mouse retains native ownership' "replicated mouse movement $round"
        $move = Read-SeatRecord $peer ("angelMove r=$round body=$body owner=$owner movedMm=(?<move>\d+) " +
            "input=$($peer.job -ceq 'None')") "owner input $round"
        if ([int]$move.move -lt 80) { throw "$($peer.role) unconfirmed movement $round" }
        $frames = if ($peer.hostSide) { '0' } else { '[1-9]\d*' }
        $requests = [int]($peer.hostSide -and !$caster.hostSide)
        $null = Read-SeatRecord $peer 'OK angel score and altar unchanged' "score check $round"
        $null = Read-SeatRecord $peer ("angelEnd r=$round epoch=$epoch frames=$frames taunts=$([int]($peer.job -ceq 'Tarot')) " +
            "requests=$requests altar=$altar uses=3 stars=$stars scores=True clear=True") "final snapshot $round"
        if ($peer.hostSide -and $revive) {
            while ($peer.queue.Count -and $peer.queue.Peek().StartsWith('retired sight ')) {
                $null = Read-SeatRecord $peer ("retired sight epoch=$epoch sender=$($chef.client) " +
                    "chef=$($chef.actor) rat=($($caster.actor)|$body) valid=True") 'retired sight'
            }
        }
        $null = Read-SeatRecord $peer 'OK lobby retires match' "lobby $round"
        $null = Read-SeatRecord $peer 'OK angel state retired in lobby' "view teardown $round"
        $null = Read-SeatRecord $peer "angelLobby r=$round epoch=0 clear=True" "clean lobby $round"
    }
    $previous = $epoch
}

Complete-SeatEvidence 2
