#Requires -Version 7.0
# Offline regression. Generate only the records consumed by the checker.
$ErrorActionPreference = 'Stop'
$checker = "$PSScriptRoot/Check-PairEvidence.ps1"
$version = ([xml](Get-Content -LiteralPath "$PSScriptRoot/../../Directory.Build.props" -Raw)).Project.PropertyGroup.Version
$token = 'pair17_fixture'
$moduleIds = ('a','b','c','d' | ForEach-Object { $_ * 32 }) -join ','
$gameId = 'e' * 32
function New-PairLog([string]$Role) {
    $isHost = $Role -eq 'host'
    $prefix = "[Pair17] role=$Role"
    "$prefix round=0 t=1 boot token=$token batch=True timeout=240 transport=127.0.0.1:27841"
    "$prefix round=0 t=1 MVID=$moduleIds assemblyCSharp=$gameId channel=ratlab.advanced.v17 payload=236 frame=232 report=32 plugins=$version"
    foreach ($round in 1..3) {
        $line = "$prefix round=$round t=$round"
        $epoch = @(4294967295, 27, 108)[$round - 1]
        $guest = if ($round -eq 3) { 2 } else { 1 }
        $local = if ($isHost) { 0 } else { $guest }
        $api = if ($isHost) { $round } else { 0 }
        $owners = if ($round -eq 2) { "chef=6/0 rat=5/$guest" } else { "chef=6/$guest rat=5/0" }
        if ($round -ne 2) { "$line FMOD=NOSOUND paused=True gfx=Direct3D12" }
        if ($isHost -eq ($round -eq 2)) {
            $actor, $job, $wire, $requests, $visual = 6, 'Chef style=Cloak', '4 style=2', 3, 0
        } else {
            $actor, $job, $wire, $requests, $visual = 5, 'Scout style=Listen', '1 style=0', 0, 15
        }
        if ($isHost) {
            $traffic = "remoteActions=$(3 - $requests) frames=0 wirePhases=0"
        } else {
            $traffic = 'remoteActions=0 frames=16 wirePhases=15'
            "$line first accepted bytes=236 epoch=$epoch sender=0 actor=$actor job=$wire layout=3078 cloak=0 glide=25/45 puppet=7/13/27 strong=9/61 hunt=11/32/14 moleOwnerPlusOne=0 trapMeters=-1"
        }
        "$line match epoch=$epoch api=$api host=$isHost local=$local actor=$actor job=$job $owners layout=3078"
        "$line evidence requests=$requests $traffic wireErrors=0 visual=$visual beats=Entering1,Entering2,Leaving1,Leaving2,Leaving3,Entering1,Entering2 created=7 taskRings=0->0"
        "$line ROUND END epoch=$epoch localErrors=0 peerErrors=0"
        if ($round -ge 2) { "$line OK closed connection drops NGO bindings and previous epoch" }
    }
    "$prefix round=3 t=4 CHECKS count=148 errors=0 exit=completed"
}

function Test-Rejection([string]$Side, [string]$From, [string]$To, [string]$Expected) {
    $original = Get-Content -LiteralPath $Side -Raw
    if (!$original.Contains($From)) { throw "Missing sample: $From" }
    try {
        Set-Content -LiteralPath $Side -Value $original.Replace($From, $To) -NoNewline
        & $checker @logs | Out-Null
    } catch {
        if (!$_.Exception.Message.Contains($Expected)) { throw }
        return
    } finally {
        Set-Content -LiteralPath $Side -Value $original -NoNewline
    }
    throw "Accepted invalid evidence: $From -> $To"
}

$logs = @{ HostLog = (New-TemporaryFile).FullName; GuestLog = (New-TemporaryFile).FullName; Token = $token; PluginVersion = $version }
try {
    New-PairLog 'host' | Set-Content -LiteralPath $logs.HostLog
    New-PairLog 'one' | Set-Content -LiteralPath $logs.GuestLog
    & $checker @logs | Out-Null
    Test-Rejection $logs.HostLog "MVID=$moduleIds" 'MVID=' 'host wrong wire version or missing module IDs'
    Test-Rejection $logs.GuestLog "assemblyCSharp=$gameId" 'assemblyCSharp=e' 'one wrong wire version or missing module IDs'
    Test-Rejection $logs.HostLog 'chef=6/1 rat=5/0' 'chef=5/1 rat=5/0' 'host round 1 chef and rat share an actor'
    $completed = 'CHECKS count=148 errors=0 exit=completed'
    $failed = '[Pair17] role=one round=3 t=5 CHECKS count=149 errors=1 exit=aborted'
    Test-Rejection $logs.GuestLog $completed "$completed`n$failed" 'one missing unique successful completion'
    Test-Rejection $logs.HostLog 'ratlab.advanced.v17' 'ratlab.advanced.v14' 'host wrong wire version'
    Test-Rejection $logs.HostLog 'ratlab.advanced.v17' 'ratlab.advanced.v15' 'host wrong wire version'
    Test-Rejection $logs.HostLog 'ratlab.advanced.v17' 'ratlab.advanced.v16' 'host wrong wire version'
    Test-Rejection $logs.GuestLog 'payload=236 frame=232 report=32' 'payload=185 frame=181' 'one wrong wire version'
    Test-Rejection $logs.GuestLog 'payload=236 frame=232 report=32' 'payload=218 frame=214 report=32' 'one wrong wire version'
    Test-Rejection $logs.HostLog 'report=32' 'report=28' 'host wrong wire version'
    foreach ($size in 185,209,210,217,218,235,237) {
        Test-Rejection $logs.GuestLog 'bytes=236 epoch=27 ' "bytes=$size epoch=27 " 'one round 2 expected one first frame'
    }
    Test-Rejection $logs.HostLog 'layout=3078' 'layout=3079' 'host round 2 invalid shuffled layout'
    Test-Rejection $logs.HostLog 'layout=3078' 'layout=3081' 'host round 2 invalid shuffled layout'
    Test-Rejection $logs.GuestLog 'bytes=236 epoch=27 ' 'bytes=236 epoch=4294967295 ' 'one round 2 expected one first frame'
    Test-Rejection $logs.GuestLog 'glide=25/45 puppet=7/13/27' 'glide=7/13 puppet=25/45/27' 'one round 2 expected one first frame'
    Test-Rejection $logs.GuestLog 'puppet=7/13/27' 'puppet=9/20/42' 'one round 2 expected one first frame'
    Test-Rejection $logs.GuestLog 'puppet=7/13/27' 'puppet=7/13/42' 'one round 2 expected one first frame'
    Test-Rejection $logs.GuestLog 'strong=9/61' 'strong=2/33' 'one round 2 expected one first frame'
    Test-Rejection $logs.GuestLog 'hunt=11/32/14' 'hunt=7/19/3' 'one round 2 expected one first frame'
    Test-Rejection $logs.GuestLog 'trapMeters=-1' 'trapMeters=0' 'one round 2 expected one first frame'
    Test-Rejection $logs.GuestLog 'moleOwnerPlusOne=0' 'moleOwnerPlusOne=1' 'one round 2 expected one first frame'
    Test-Rejection $logs.GuestLog 'frames=16 wirePhases=15' 'frames=4 wirePhases=15' 'one round 2 incomplete input'
    Test-Rejection $logs.HostLog 'frames=0 wirePhases=0' 'frames=1 wirePhases=0' 'host round 2 incomplete input'
    Test-Rejection $logs.GuestLog 'created=7 ' 'created=70 ' 'one round 2 incomplete input'
    Test-Rejection $logs.GuestLog 'ROUND END epoch=27 ' 'ROUND END epoch=99 ' 'one round 2 expected one clean end'
    Test-Rejection $logs.HostLog 'ROUND END epoch=27 ' 'ROUND END epoch=270 ' 'host round 2 expected one clean end'
    Test-Rejection $logs.GuestLog 'epoch=27 ' 'epoch=99 ' 'one round 2 epoch 99 differs from host'
    Test-Rejection $logs.GuestLog 'epoch=27 ' 'epoch=108 ' 'one round 3 reused epoch'
    Test-Rejection $logs.GuestLog 'sender=0 actor=5' 'sender=0 actor=6' 'one round 2 expected one first frame'
    Test-Rejection $logs.GuestLog 'job=Scout' 'job=Chef' 'one round 2 role mismatch'
    Test-Rejection $logs.GuestLog 'chef=6/0' 'chef=9/0' 'one round 2 bodies, owners or layout'
    Test-Rejection $logs.HostLog "plugins=$version" 'plugins=0.0.0' 'host expected plugins'
    Write-Output 'Pair evidence regression passed.'
} finally {
    Remove-Item -LiteralPath $logs.HostLog,$logs.GuestLog
}
