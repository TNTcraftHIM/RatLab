#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][ValidatePattern('^trio17_[a-f0-9]{32}$')][string]$Token,
    [switch]$RescueTiming
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/SeatEvidence.ps1" -Scenario Care
$peers = Read-SeatPeers 'care( |[A-Z])|OK only the chef saw|OK the disarm is|OK two distinct cues|OK care state retired'
$seats = Read-SeatRoster 1 Listen Tarot
$patient = $seats.jobs.Tarot
$helper = $seats.jobs.None

function Test-CareTone($Peer, [string]$Stage) {
    $tone = Read-SeatRecord $Peer ("careTone stage=$Stage actor=$($Peer.actor) lead=(?<ms>\d+) " +
        'event=AlertSound atCamera=True') "local warning $Stage"
    if ([int]$tone.ms -notin 1..350) { throw "Invalid warning lead $Stage" }
}

function Test-CareKey([string]$Stage) {
    $key = Read-SeatRecord $helper ("careKey stage=$Stage held=E tap=(?<key>\w+) ms=(?<ms>\d+) " +
        "before=(?<a>$number) after=(?<b>$number)") "input $Stage"
    $a = Read-SeatNumber $key.a
    $b = Read-SeatNumber $key.b
    if ($key.key -in 'E','Q','None' -or [int]$key.ms -ge 750 -or $a -lt .4 -or $a -ge $b -or $b -ge 1) {
        throw "Invalid early tap or lost progress $Stage"
    }
}

$null = Read-SeatRecord $patient "careSudoku actor=$($patient.actor) key=E cell=[0-8],[0-8] value=0/1 heldClear=True" 'native Sudoku'
$slip = Read-SeatRecord $patient "careSlip actor=$($patient.actor) key=E fill=(?<fill>$number) released=True" 'slip cancellation'
$fill = Read-SeatNumber $slip.fill
if ($fill -lt .5 -or $fill -ge 1) { throw 'Expected a partial slip before the rescue' }
foreach ($action in 1,3) {
    $null = Read-SeatRecord $peers[0] ("careWire epoch=$($seats.epoch) sender=$($patient.client) actor=$($patient.actor) " +
        "bytes=$($RatLabWire.Slip) slip=$action") "slip action $action"
}
Test-CareTone $helper cage
Test-CareKey cage
foreach ($peer in $peers) {
    $null = Read-SeatRecord $peer 'OK only the chef saw the cage alert' 'chef-only alert'
    $door = Read-SeatRecord $peer ("careCage door=(?<door>$id) helper=$($helper.actor) " +
        "reports=$([int]$peer.hostSide) alert=$($peer.hostSide) saved=1") 'scored rescue'
    $hit = Read-SeatRecord $peer ("careTrap trap=(?<trap>$id) target=$($patient.actor) " +
        "injury=(?<start>$number) stunned=True caught=True") 'native contact'
    if ($peer.hostSide) {
        $doorId = $door.door
        $trapId = $hit.trap
        $stamp = $hit.start
        if (!$seats.actors.Add($doorId) -or !$seats.actors.Add($trapId)) { throw 'Reused care object' }
    }
    if ($door.door -cne $doorId -or $hit.trap -cne $trapId -or $hit.start -cne $stamp) {
        throw "Inconsistent rescue or injury at $($peer.role)"
    }
}
Test-CareTone $helper untrap
Test-CareKey untrap
foreach ($peer in $peers) {
    $null = Read-SeatRecord $peer 'OK the disarm is independent of healing' 'disarm confirmation'
    $null = Read-SeatRecord $peer ("careFree target=$($patient.actor) injury=$([regex]::Escape($stamp)) " +
        'caught=False cries=1 progress=0') 'disarm without care'
}
Test-CareTone $patient self
$self = Read-SeatRecord $patient "careSelf actor=$($patient.actor) held=Q progress=(?<p>$number)" 'self treatment'
$selfProgress = Read-SeatNumber $self.p
foreach ($peer in $peers[0],$patient) {
    $pause = Read-SeatRecord $peer "carePause target=$($patient.actor) progress=(?<p>$number)" 'saved treatment'
    if ($peer.hostSide) { $saved = Read-SeatNumber $pause.p }
    if ($selfProgress -lt .4 -or $saved -lt $selfProgress -or $saved -ge .5 -or (Read-SeatNumber $pause.p) -ne $saved) {
        throw 'Unconfirmed Q progress'
    }
}
$resume = Read-SeatRecord $helper ("careResume helper=$($helper.actor) progress=(?<p>$number) " +
    "delay=(?<delay>$number)") 'E handoff'
if ((Read-SeatNumber $resume.p) -lt $saved -or (Read-SeatNumber $resume.p) -ge .75 -or
    (Read-SeatNumber $resume.delay) -gt 1) { throw 'E did not inherit Q progress' }
Test-CareKey treat
foreach ($peer in $peers) {
    $null = Read-SeatRecord $peer 'OK two distinct cues, one wound, no extra cry or retained input' 'treatment completion'
    $frames = if ($peer.hostSide) { '0' } else { '[1-9]\d*' }
    $pulse = if ($peer.hostSide) { '1/[1-9]\d*/1' } else { '0/0/0' }
    $count = [int]$peer.hostSide
    $tones = if ($peer.hostSide) { 0 } elseif ($peer.job -ceq 'Tarot') { 1 } else { 2 }
    $null = Read-SeatRecord $peer ("careEnd epoch=$($seats.epoch) frames=$frames q=$pulse untrap=$count treat=$count " +
        "cries=2 received=$([int](!$peer.hostSide)*2) tones=$tones healed=True free=True") 'care counters'
    $null = Read-SeatRecord $peer 'OK lobby retires match' 'round retirement'
    $null = Read-SeatRecord $peer 'OK care state retired in lobby' 'care cleanup'
    $null = Read-SeatRecord $peer 'careLobby r=1 epoch=0 clear=True' 'lobby cleanup'
}
if (!$RescueTiming) {
    Complete-SeatEvidence 1
    return
}

$previous = $seats.epoch
$seats = Read-SeatRoster 2 Listen Tarot
foreach ($helper in $peers[0],$peers[2]) {
    Test-CareTone $helper cage
    $timing = Read-SeatRecord $helper ("careTiming helper=$($helper.actor) fill=(?<fill>$number) " +
        'green=(?<wait>\d+)/(?<green>\d+) timeout=(?<last>\d+)/(?<end>\d+) local=(?<enter>\d+)/(?<leave>\d+) held=E') 'green window'
    $fill = Read-SeatNumber $timing.fill
    if ($fill -lt .4 -or $fill -ge 1 -or [int]$timing.wait -ge 850 -or [int]$timing.green -lt 850 -or
        [int]$timing.green -gt [int]$timing.last -or [int]$timing.last -ge 1150 -or [int]$timing.end -lt 1150 -or
        [int]$timing.enter -ge [int]$timing.leave -or
        (!$helper.hostSide -and ($timing.enter -cne $timing.green -or $timing.leave -cne $timing.end))) {
        throw "Wrong green window at $($helper.role)"
    }
    foreach ($peer in $peers) {
        $reports = [int]($peer.hostSide -and !$helper.hostSide)
        $duration = if ($peer.hostSide) { '3[.,]75' } else { '5' }
        $event = Read-SeatRecord $peer ("careRescue helper=$($helper.actor) spare=(?<spare>$id) base=5 duration=$duration " +
            "reports=$reports alert=$($peer.job -ceq 'Chef') saved=2") 'two rat rescue'
        if ($helper.hostSide -and $peer.hostSide) {
            $spare = $event.spare
            if (!$seats.actors.Add($spare)) { throw 'Extra rat shares a player body' }
        }
        if ($event.spare -cne $spare) { throw "Inconsistent extra rat at $($peer.role)" }
    }
}
foreach ($peer in $peers) {
    $null = Read-SeatRecord $peer 'OK lobby retires match' 'round retirement'
    $null = Read-SeatRecord $peer 'OK care state retired in lobby' 'care cleanup'
    $null = Read-SeatRecord $peer 'careLobby r=2 epoch=0 clear=True' 'lobby cleanup'
}
Complete-SeatEvidence 2
