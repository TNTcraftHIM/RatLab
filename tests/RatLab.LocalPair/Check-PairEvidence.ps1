#Requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$HostLog,
    [Parameter(Mandatory)][string]$GuestLog,
    [Parameter(Mandatory)][ValidatePattern('^pair13_[A-Za-z0-9_-]{1,49}$')][string]$Token
)
$ErrorActionPreference = 'Stop'
$bad = [Collections.Generic.List[string]]::new()
function Test-PairCondition([bool]$Passed, [string]$Detail) {
    if (-not $Passed) { $bad.Add($Detail) }
}
$epochs = @{}
$modules = @{}
foreach ($role in 'host','one') {
    $log = if ($role -eq 'host') { $HostLog } else { $GuestLog }
    $all = Get-Content -LiteralPath $log
    $lines = @($all | Where-Object { $_ -match "\[Pair13\] role=$role " })
    $nativeIssues = @($all | Where-Object { $_ -match 'Exception:|\[Error\s*:|\[Fatal\s*:|Send error on connection|Assertion failed|Failed to load plugin' })
    Test-PairCondition ($nativeIssues.Count -eq 0) "$role has native errors. See $($nativeIssues | Select-Object -First 5)"
    Test-PairCondition (@($lines -cmatch "boot token=$Token batch=True timeout=240 transport=127\.0\.0\.1:27841").Count -eq 1) "$role missing unique batch run"
    Test-PairCondition (@($lines -match ' FMOD=NOSOUND paused=True ').Count -eq 2) "$role missing silent startup or reconnect"
    Test-PairCondition (@($lines -match ' FAIL ').Count -eq 0) "$role reported failures"
    Test-PairCondition (@($lines -match ' CHECKS count=[1-9][0-9]* errors=0 exit=completed').Count -eq 1) "$role missing final successful completion"
    $build = @($lines -match ' MVID=')
    Test-PairCondition ($build.Count -eq 1 -and $build[0] -match 'channel=ratlab\.advanced\.v13 payload=185 frame=181') "$role wrong wire version or missing module IDs"
    if ($build.Count -eq 1) { $modules[$role] = ($build[0] -split ' MVID=')[1] }
    $epochs[$role] = @()
    foreach ($round in 1..3) {
        $roundLines = @($lines -match " round=$round ")
        $isChef = ($role -eq 'host') -eq ($round -eq 2)
        $expectedJob = if ($isChef) { 'job=Chef style=Cloak' } else { 'job=Scout' }
        $expectedVisual = if ($isChef) { 0 } else { 15 }
        $expectedWire = if ($role -eq 'host') { 0 } else { 15 }
        $expectedRequests = if ($isChef) { 3 } else { 0 }
        $expectedActions = if ($role -eq 'host' -and -not $isChef) { 3 } else { 0 }
        $label = "$role round $round"
        $match = @($roundLines -match ' match epoch=')
        Test-PairCondition ($match.Count -eq 1 -and $match[0] -match $expectedJob) "$label role mismatch"
        if ($match.Count -eq 1 -and $match[0] -match ' match epoch=([1-9][0-9]*) ') { $epochs[$role] += $Matches[1] }
        Test-PairCondition (@($roundLines -match ' ROUND END epoch=[0-9]+ localErrors=0 peerErrors=0').Count -eq 1) "$label missing peer agreement"
        if ($role -eq 'one') {
            Test-PairCondition (@($roundLines -match ' first accepted bytes=185 epoch=[1-9][0-9]* sender=0 ').Count -eq 1) "$label missing accepted wire frame"
        }
        if ($round -ge 2) {
            Test-PairCondition (@($roundLines -match ' OK closed connection drops NGO bindings and previous epoch').Count -eq 1) "$label missing native disconnect"
        }
        $evidence = @($roundLines -match ' evidence requests=')
        $prefix = "requests=$expectedRequests remoteActions=$expectedActions frames=[0-9]+ wirePhases=$expectedWire wireErrors=0 visual=$expectedVisual"
        $beats = 'beats=Entering1,Entering2,Leaving1,Leaving2,Leaving3,Entering1,Entering2 created=7'
        Test-PairCondition ($evidence.Count -eq 1 -and $evidence[0] -match "$prefix $beats") "$label incomplete input, transport, visuals or bell evidence"
        Write-Output $match
        Write-Output $evidence
    }
    Test-PairCondition (@($epochs[$role] | Select-Object -Unique).Count -eq 3) "$role requires three distinct epochs"
}
Test-PairCondition ($modules.host -eq $modules.one) 'Different plugin IDs or native game versions'
Test-PairCondition (($epochs.host -join ',') -eq ($epochs.one -join ',')) 'Different epochs between peers'
if ($bad.Count) { throw ($bad -join [Environment]::NewLine) }
Write-Output "Pair evidence complete for $Token"
