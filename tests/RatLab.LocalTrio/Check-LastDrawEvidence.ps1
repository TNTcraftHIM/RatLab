#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][ValidatePattern('^trio17_[a-f0-9]{32}$')][string]$Token
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/SeatEvidence.ps1" -Scenario LastDraw
$sample = Test-Path -LiteralPath "$dest/SYNTHETIC.txt" -PathType Leaf
if ($sample -ne ($manifest.sha256 -ieq ('a' * 64))) { throw 'LastDraw sample marker and package digest disagree' }
$peers = Read-SeatPeers 'last|retired sight |OK last draw '

function Add-LastDrawObject([string]$Value, [string]$Kind) {
    if (!$actors.Add([uint64]$Value)) { throw "Reused $Kind object in round $round" }
}

function Read-LastShared([string]$Pattern, [string]$Stage) {
    foreach ($peer in $peers) {
        $entry = Read-SeatRecord $peer $Pattern "$Stage $round"
        if ($peer.hostSide) { $shared = $entry }
        if ($shared[0] -cne $entry[0]) { throw "$($peer.role) inconsistent $Stage $round" }
    }
    return $shared
}

function Test-LastRequest([string]$Stage, $Sender) {
    $bytes = if ($Sender.hostSide) { 0 } else { $RatLabWire.Press }
    $null = Read-SeatRecord $peers[0] ("lastRequest r=$round stage=$Stage sender=$($Sender.client) " +
        "message=Press role=$(Get-RatLabRoleKey 'Tarot') bytes=$bytes") "$Stage request $round"
}

$previous = $null
foreach ($round in 1,2) {
    $seats = Read-SeatRoster $round Listen Tarot
    $actors,$epoch = $seats.actors,$seats.epoch
    $reader,$other,$chef = $seats.jobs.Tarot,$seats.jobs.None,$seats.jobs.Chef
    $old,$owner = $reader.actor,$reader.client
    $start = Read-LastShared "lastStart r=$round altar=(?<altar>$id) uses=3 stars=(?<stars>[1-9]\d*) clean=True" 'starting altar'
    Add-LastDrawObject $start.altar 'altar'
    $death = Read-LastShared ("lastGhost r=$round old=$old ghost=(?<ghost>$id) owner=$owner " +
        'job=Tarot parked=999 eligible=True') 'first ghost'
    $ghost = $death.ghost
    Add-LastDrawObject $ghost 'first ghost'

    Test-LastRequest wrong $other
    $null = Read-LastShared "lastReject r=$round stage=wrong ghost=$ghost eligible=True deals=0" 'foreign refusal'
    $draws = if ($round -eq 1) { 2 } else { 1 }
    for ($deal = 1; $deal -le $draws; $deal++) {
        $stage = if ($deal -eq 1) { 'draw' } else { 'retry' }
        $win = $deal -eq $draws
        $card = if ($win) { 15 } else { 7 }
        $null = Read-SeatRecord $reader "lastReady r=$round stage=$stage ghost=$ghost wait=0 cooldown=10" "ready to $stage $round"
        $null = Read-SeatRecord $reader "lastKey r=$round stage=$stage ghost=$ghost key=F count=$(2*$deal-1)" "reader F $round"
        Test-LastRequest $stage $reader
        $draw = Read-SeatRecord $peers[0] ("lastRoll r=$round ghost=$ghost chance=5 ticket=$(5-[int]$win) card=$card " +
            "reveal=15 partner=(?<partner>$id) sent=2 revived=$([int]$win)") "host outcome $round"

        # Native ownership after revival determines the receiver, independently of the card's Partner.
        $body = $until = $null
        foreach ($peer in $peers) {
            $life = Read-SeatRecord $peer ("lastLife r=$round old=$old ghost=$ghost owner=$owner body=(?<body>$id) " +
                "job=Tarot alive=$([int]$win) eligible=$(!$win) uses=3 errorMm=(?<gap>\d+) blocked=False") "body and collision $round"
            if ($peer.hostSide) {
                $body = $life.body
                if ($win) { Add-LastDrawObject $body 'revived rat' }
            }
            if ($body -cne $life.body -or [int]$life.gap -gt 300 -or (!$win -and ($body -cne $ghost -or [int]$life.gap -ne 0))) {
                throw "$($peer.role) wrong landing $round"
            }
            $partner = if ($win) { $body } else { '0' }
            if ($draw.partner -cne $partner) { throw "Wrong last draw partner $round" }
            $viewer = if ($peer.job -ceq 'Tarot') { $body } else { $peer.actor }
            $prefix = "lastCard r=$round actor=$viewer "
            if ($peer.job -ceq 'Chef') {
                $null = Read-SeatRecord $peer ($prefix + 'seen=0 wire=0 card=0 reveal=0 partner=0 until=0 face=0 flashed=False') "chef privacy $round"
                continue
            }
            $title = if ($win) { '天使' } else { '愚者' }
            $effect = if ($win) { '复活了' } else { '空牌，没有效果' }
            $mine = $peer.role -ceq $reader.role
            $heading = if (!$win) { '-' } elseif ($mine) { '你' } else { $reader.role }
            $by = if ($win) { '-' } elseif ($mine) { '由你抽的' } else { "由 $($reader.role) 抽的" }
            $canvas = Read-SeatRecord $peer ("lastCanvas r=$round viewer=$viewer caster=$ghost target=$ghost " +
                "heading=$heading title=$title effect=$effect by=$by vertices=(?<vertices>\d+)") "named canvas $round"
            if ([int]$canvas.vertices -lt 4) { throw "Missing card artwork $round" }
            $receipt = Read-SeatRecord $peer ($prefix + "seen=1 wire=$([int](!$peer.hostSide)) card=$card reveal=15 " +
                "partner=$partner until=(?<until>$number) face=$card flashed=$(!$win)") "mouse receipt $round"
            if ($null -eq $until) { $until = $receipt.until }
            if ((Read-SeatNumber $receipt.until) -le 0 -or $receipt.until -cne $until) { throw "Different card deadline $round" }
        }
        # Both cards last four seconds. Compare their server deadlines to check the gap between actual rolls.
        if (!$win) {
            $firstUntil = Read-SeatNumber $until
            $null = Read-SeatRecord $reader "lastKey r=$round stage=early ghost=$ghost key=F count=2" "early F $round"
            $null = Read-LastShared "lastReject r=$round stage=early ghost=$ghost eligible=True deals=1" 'early key'
            Test-LastRequest cooldown $reader
            $null = Read-LastShared "lastReject r=$round stage=cooldown ghost=$ghost eligible=True deals=1" 'cooldown refusal'
            $clock = Read-SeatRecord $reader "lastCooldown r=$round ghost=$ghost wait=(?<wait>$number) cooldown=10" 'ghost cooldown'
            $left = Read-SeatNumber $clock.wait
            if ($left -le 0 -or $left -gt 10) { throw "Invalid ghost cooldown $round" }
        } elseif ($deal -gt 1 -and (Read-SeatNumber $until) -lt $firstUntil + 10) {
            throw "Retry before cooldown $round"
        }
    }

    Test-LastRequest replay $reader
    $null = Read-LastShared "lastReject r=$round stage=replay ghost=$ghost eligible=False deals=$draws" 'spent request'
    $second = Read-LastShared ("lastDead r=$round old=$body ghost=(?<ghost>$id) owner=$owner " +
        'job=Ghost parked=999 eligible=False') 'second death'
    $ghost = $second.ghost
    Add-LastDrawObject $ghost 'second ghost'
    $null = Read-SeatRecord $reader "lastKey r=$round stage=spent ghost=$ghost key=F count=$(2*$draws)" "spent F $round"
    $null = Read-LastShared "lastReject r=$round stage=spent ghost=$ghost eligible=False deals=$draws" 'expired eligibility'
    foreach ($peer in $peers) {
        $frames = if ($peer.hostSide) { '0' } else { '[1-9]\d*' }
        $requests = if ($peer.hostSide) { 1 + 2 * $draws } else { 0 }
        $packets = if ($peer.hostSide) { [int](!$other.hostSide) + 2 * $draws * [int](!$reader.hostSide) } else { 0 }
        $keys = if ($peer.job -ceq 'Tarot') { 2 * $draws } else { 0 }
        $null = Read-SeatRecord $peer 'OK last draw score and altar unchanged' "score and altar $round"
        $null = Read-SeatRecord $peer ("lastEnd r=$round epoch=$epoch frames=$frames keys=$keys requests=$requests " +
            "packets=$packets altar=$($start.altar) uses=3 stars=$($start.stars) clear=True") "final snapshot $round"
        if ($peer.hostSide -and $round -eq 2) {
            while ($peer.queue.Count -and $peer.queue.Peek().StartsWith('retired sight ')) {
                $null = Read-SeatRecord $peer ("retired sight epoch=$epoch sender=$($chef.client) chef=$($chef.actor) " +
                    "rat=($old|$($other.actor)|$body) valid=True") 'retired sight'
            }
        }
        $null = Read-SeatRecord $peer 'OK lobby retires match' "lobby $round"
        $null = Read-SeatRecord $peer 'OK last draw state retired in lobby' "state cleanup $round"
        $null = Read-SeatRecord $peer "lastdrawLobby r=$round epoch=0 clear=True" "lobby cleanup $round"
    }
    $previous = $epoch
}
Complete-SeatEvidence 2 | Out-Null
if ($sample) {
    Write-Output "LastDraw SYNTHETIC samples passed for $Token. No gameplay."
} else {
    Write-Output "LastDraw recorded three-peer loopback logs passed for $Token, package $($manifest.sha256)"
}
