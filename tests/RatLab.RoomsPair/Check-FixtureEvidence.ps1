#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][ValidatePattern('^rooms17_[a-f0-9]{32}$')][string]$Token,
    [ValidatePattern('^\d+\.\d+\.\d+$')][string]$PluginVersion
)
$ErrorActionPreference = 'Stop'
$target = (Resolve-Path -LiteralPath $Destination).Path
$mode = (Get-Content -LiteralPath "$target/$Token-permit" -Raw).Trim()
$room = @{ reorder=7; 'reorder-16'=16; 'reorder-22'=22 }[$mode]
if (!$room -or (Get-Content -LiteralPath "$target/$Token-inspect" -Raw).Trim() -cne $mode) {
    throw 'Expected an isolated fixture observation for Reorder, Reorder16 or Reorder22.'
}
& "$PSScriptRoot/Check-RoomsEvidence.ps1" @PSBoundParameters
. "$PSScriptRoot/ReorderEvidence.ps1"

foreach ($role in 'host','one') {
    $lines = Get-Content -LiteralPath "$target/$Token-$role.log" -Encoding utf8
    $rows = @($lines -cmatch '^\[Rooms17\] \S+ r=\d+ FIXTURE ')
    if ($rows.Count -ne 1 -or $rows[0] -cnotmatch "^\[Rooms17\] $role r=1 FIXTURE room=$room (.+) peerMatch=True$") {
        throw "$role expected one matching first-round fixture record in room $room. $rows"
    }
    if ($role -ceq 'host') { $sample = $Matches[1] }
    elseif ($Matches[1] -cne $sample) { throw "Different fixture observations in room $room." }

    if ($role -ceq 'host' -and $room -eq 7) {
        $bytes = (Get-Item -LiteralPath "$target/$Token-host-duel.png").Length
        $preview = @($lines -cmatch '^\[Rooms17\] host r=\d+ FIXTURE_PREVIEW ')
        if (!$bytes -or $preview.Count -ne 1 -or $preview[0] -cne "[Rooms17] host r=1 FIXTURE_PREVIEW room=7 size=640x360 bytes=$bytes") {
            throw 'Missing or incomplete duel preview.'
        }
    }
}

# First round uses the normal theme. Positions are in cm, forward vectors scaled by 100.
if ($room -eq 7) {
    if ($sample -cnotmatch '^lights=2/2 fixtures=4/4 poses=([^/]+)/([^;]+);([^/]+)/(.+)$') {
        throw "Expected both active lights and all four fixture meshes in the duel room. $sample"
    }
    Assert-ReorderAnchor $Matches[1] '14,393,103'
    Assert-ReorderAnchor $Matches[2] '0,-100,0'
    Assert-ReorderAnchor $Matches[3] '-12,392,124'
    Assert-ReorderAnchor $Matches[4] '-75,-33,58'
} else {
    if ($sample -cnotmatch '^site=34 index=0 island=(\S+) note=(\S+) face=(\S+) support=True feet=(\S+) footprint=5/5$') {
        throw "Expected support under the note and all five reading stance samples in room $room. $sample"
    }
    Assert-ReorderAnchor $Matches[1] '-200,112,-250'
    Assert-ReorderAnchor $Matches[2] '-236,116,-161'
    Assert-ReorderAnchor $Matches[3] '100,0,0'
    Assert-ReorderAnchor $Matches[4] '-258,114,-161'
}
Write-Host "PASS fixtures $mode $Token. $sample"
