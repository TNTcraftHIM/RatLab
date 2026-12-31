#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][ValidatePattern('^trio17_[a-f0-9]{32}$')][string]$Token
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/SeatEvidence.ps1" -Scenario Spirit
$peers = Read-SeatPeers ('spirit( |[A-Z])|ritual |cageDrain |OK native drain |OK one real prisoner |OK native rescue permitted |' +
    'OK only the dead player|OK only a first ghost |OK owner-controlled F |OK spent passive |OK one new body |' +
    'OK only one afterlife |OK spirit state retired ')
$seats = Read-SeatRoster 1 Listen Medium
$epoch = $seats.epoch
$medium = $seats.jobs.Medium
$ordinary = $seats.jobs.None
$active = $seats.actors

# A public observation must identify the same native objects at all three seats.
function Read-SpiritShared([string]$Pattern, [string]$Stage) {
    foreach ($peer in $peers) {
        $record = Read-SeatRecord $peer $Pattern $Stage
        if ($peer.hostSide) { $hostRecord = $record }
        if ($hostRecord[0] -cne $record[0]) { throw "$($peer.role) inconsistent $Stage" }
    }
    return $hostRecord
}
function Add-SpiritObject([uint64]$ObjectId, [string]$Stage) {
    if (!$active.Add($ObjectId)) { throw "Reused active object $ObjectId in $Stage" }
}
function Test-SpiritCage([string]$Step, $Prisoner, $Helper, [int]$Score) {
    $drain = Read-SeatRecord $peers[0] "cageDrain step=$Step measured=(?<ratio>\d+[.,]\d{3})" "measured drain $Step"
    # The host checks the unrounded ratio. A valid sample may round to 1.975 or 2.025 in the log.
    $ratio = Read-SeatNumber $drain.ratio
    if ($ratio -lt 1.975 -or $ratio -gt 2.025) { throw "Wrong native drain $Step" }
    $null = Read-SeatRecord $peers[0] "OK native drain twice the free rat $Step" "host drain $Step"
    foreach ($peer in $peers) {
        $rate = if ($peer.client -ceq $Prisoner.client) { 2 } else { 0 }
        $null = Read-SeatRecord $peer "OK one real prisoner and no second tier $Step" "one prisoner $Step"
        $null = Read-SeatRecord $peer ("spiritCage step=$Step actor=$($Prisoner.actor) owner=$($Prisoner.client) " +
            "score=$Score rate=$rate") "capture $Step"
    }
    $null = Read-SeatRecord $Helper "OK native rescue permitted $Step" "rescue $Step"
}
function Read-SpiritDeath([string]$Step, $Seat, [string]$Job) {
    $null = Read-SpiritShared "OK only the dead player's ghost has control $Step" "ghost control $Step"
    $death = Read-SpiritShared ("spiritDeath step=$Step actor=$($Seat.actor) owner=$($Seat.client) " +
        "ghost=(?<ghost>$id) job=$Job") "death $Step"
    Add-SpiritObject $death.ghost "death $Step"
    return $death.ghost
}
function Test-SpiritAim([string]$Step, [string]$Ghost, [string]$Corpse) {
    $null = Read-SpiritShared "OK only a first ghost can use a teammate corpse $Step" "aim guard $Step"
    $null = Read-SpiritShared "spiritAim step=$Step ghost=$Ghost donor=$Corpse ready=$($Step -ceq 'rise')" "aim $Step"
    if ($Step -ceq 'seek') { return }
    $null = Read-SeatRecord $medium "OK owner-controlled F on ghost $Step" "F control $Step"
    $null = Read-SeatRecord $medium "spiritF step=$Step ghost=$Ghost" "F press $Step"
    if ($Step -ceq 'rise') {
        $null = Read-SeatRecord $peers[0] ("spiritWire message=Press role=$(Get-RatLabRoleKey 'Medium') " +
            "epoch=$epoch sender=$($medium.client) bytes=$($RatLabWire.Press)") 'afterlife request'
    } else {
        $null = Read-SpiritShared 'OK spent passive leaves second ghost and valid corpse intact' 'second request denied'
    }
}
function Test-SpiritLife([string]$Step, $Seat, [string]$Ghost, [int]$Uses, [string]$Donor = '-') {
    if ($Uses) {
        $keys = "altar=$altar ghost=$Ghost owner=$($Seat.client) lit=5"
        $null = Read-SpiritShared "ritual step=$Step stage=before $keys uses=$Uses" "altar before $Step"
        $revived = Read-SpiritShared ("ritual step=$Step stage=after $keys uses=$($Uses-1) " +
            "rat=(?<rat>$id) released=True") "altar after $Step"
    }
    $null = Read-SpiritShared "OK one new body without stealing its donor's owner $Step" "body control $Step"
    $life = Read-SpiritShared ("spiritLife step=$Step owner=$($Seat.client) ghost=$Ghost body=(?<body>$id) " +
        "old=$($Seat.actor) donor=$Donor job=$($Seat.job)") "new body $Step"
    if ($Uses -and $revived.rat -cne $life.body) { throw "Wrong altar body $Step" }
    # Ghost and consumed donor may be recycled only in a later transition. Other corpses persist.
    Add-SpiritObject $life.body "new body $Step"
    $null = $active.Remove($Ghost)
    if ($Donor -cne '-' -and !$active.Remove($Donor)) { throw "Missing donor $Step" }
    $Seat.actor = $life.body
}

$light = Read-SpiritShared ("ritual step=light stage=ready altar=(?<altar>$id) lighter=(?<lighter>$id) " +
    "actor=$($medium.actor) owner=$($medium.client) lit=0 uses=3") 'unlit ritual'
$altar = $light.altar
Add-SpiritObject $altar 'altar'
Add-SpiritObject $light.lighter 'lighter'
$null = Read-SpiritShared ("ritual step=light stage=done altar=$altar lighter=$($light.lighter) " +
    "actor=$($medium.actor) owner=$($medium.client) lit=5 uses=3 released=True") 'lit ritual'

$firstCorpse = $ordinary.actor
Test-SpiritCage normal $ordinary $medium 1
$ghost = Read-SpiritDeath normal $ordinary Ghost
Test-SpiritLife normal $ordinary $ghost 3
Test-SpiritCage reset $ordinary $medium 2

Test-SpiritCage medium $medium $ordinary 1
$ghost = Read-SpiritDeath medium $medium Medium
Test-SpiritAim seek $ghost '-'
Test-SpiritAim rise $ghost $firstCorpse
Test-SpiritLife rise $medium $ghost 0 $firstCorpse
Test-SpiritCage rise $medium $ordinary 2

$secondCorpse = $ordinary.actor
$ghost = Read-SpiritDeath donor $ordinary Ghost
Test-SpiritLife donor $ordinary $ghost 2
$ghost = Read-SpiritDeath spent $medium Ghost
Test-SpiritAim spent $ghost $secondCorpse
Test-SpiritLife spent $medium $ghost 1

foreach ($peer in $peers) {
    $frames = if ($peer.hostSide) { '0' } else { '[1-9]\d*' }
    $presses = if ($peer.job -ceq 'Medium') { 2 } else { 0 }
    $null = Read-SeatRecord $peer 'OK only one afterlife request and four first-tier captures' 'final state'
    $null = Read-SeatRecord $peer ("spiritEnd epoch=$epoch frames=$frames presses=$presses " +
        "requests=$([int]$peer.hostSide) cages=4 clear=True") 'spirit counters'
    $null = Read-SeatRecord $peer 'OK lobby retires match' 'round retirement'
    $null = Read-SeatRecord $peer 'OK spirit state retired in lobby' 'spirit cleanup'
    $null = Read-SeatRecord $peer 'spiritLobby r=1 epoch=0 clear=True' 'lobby cleanup'
}
Complete-SeatEvidence 1
