#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$HostLog,
    [Parameter(Mandatory)][string]$GuestLog,
    [ValidateRange(1, 1000)][int]$Rounds = 3
)
$ErrorActionPreference = 'Stop'

function Read-MapNotes([string]$Path) {
    foreach ($line in Get-Content -LiteralPath $Path) {
        if ($line -cmatch '\[MapNotes\] (.*)$') { $Matches[1] }
    }
}

$guest = @(Read-MapNotes $GuestLog)
if ($guest.Count -ne 1 -or $guest[0] -cne 'listening') { throw 'Guest must load the observer and receive no map.' }
$events = @(Read-MapNotes $HostLog)
if ($events.Count -lt 3 -or $events[0] -cne 'listening') { throw 'Missing host observer or map events.' }

$round = 1
$active = $false
foreach ($line in $events | Select-Object -Skip 1) {
    if ($active -and $line -ceq "cleared round=$round empty=True") {
        $round++
        $active = $false
        continue
    }
    $pattern = "^snapshot round=$round current=True scene=.+ level=\w+ cage=(?!None )\w+ " +
        'landmarks=[1-9][0-9]* interactables=[1-9][0-9]* goals=([12]) \[(\w+@\w+(?:,\w+@\w+)?)\]$'
    if ($line -cnotmatch $pattern -or ($Matches[2] -split ',').Count -ne [int]$Matches[1]) {
        throw "Invalid map event in round $round [$line]"
    }
    $active = $true
}
if ($active -or $round -ne $Rounds + 1) { throw "Expected $Rounds completed rounds." }
Write-Output "MapNotes verified $Rounds host rounds with withdrawals and no guest map."
