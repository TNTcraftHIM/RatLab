#Requires -Version 7.0
# Synthetic records only. No game, loader or local Steam installation required.
$ErrorActionPreference = 'Stop'
$tests = Join-Path $PSScriptRoot '../tests'
$temp = [IO.Path]::GetTempPath()
& "$tests/RatLab.LocalPair/Test-Release.ps1"
& "$tests/RatLab.LocalPair/Test-PairEvidence.ps1"
& "$tests/RatLab.LobbyPair/Test-LobbyEvidence.ps1" -Destination $temp
$rooms = Join-Path $tests 'RatLab.RoomsPair'
foreach ($group in 'Rooms', 'Combo', 'Drawings', 'Remix', 'Interrupt', 'Reorder') {
    & "$rooms/Test-$($group)Evidence.ps1" -Destination $temp
}
& "$rooms/Test-RemixEvidence.ps1" -Destination $temp -CaptureOnly
