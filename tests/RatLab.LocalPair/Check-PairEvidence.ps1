#Requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$HostLog,
    [Parameter(Mandatory)][string]$GuestLog,
    [Parameter(Mandatory)][ValidatePattern('^pair17_[A-Za-z0-9_-]{1,49}$')][string]$Token,
    [version]$PluginVersion
)
$ErrorActionPreference = 'Stop'
$bad = [Collections.Generic.List[string]]::new()
function Test-PairCondition([bool]$Passed, [string]$Detail) {
    if (-not $Passed) { $bad.Add($Detail) }
}
$hostRounds = @{}
$modules = @{}
foreach ($role in 'host','one') {
    $isHost = $role -eq 'host'
    $log = if ($isHost) { $HostLog } else { $GuestLog }
    $all = Get-Content -LiteralPath $log
    $lines = @($all | Where-Object { $_ -match "\[Pair17\] role=$role " })
    $nativeIssues = @($all | Where-Object { $_ -match 'Exception:|\[Error\s*:|\[Fatal\s*:|Send error on connection|Assertion failed|Failed to load plugin' })
    Test-PairCondition ($nativeIssues.Count -eq 0) "$role has native errors. See $($nativeIssues | Select-Object -First 5)"
    Test-PairCondition (@($lines -cmatch "boot token=$Token batch=True timeout=240 transport=127\.0\.0\.1:27841").Count -eq 1) "$role missing unique batch run"
    Test-PairCondition (@($lines -match ' FMOD=NOSOUND paused=True ').Count -eq 2) "$role missing silent startup or reconnect"
    Test-PairCondition (@($lines -match ' FAIL ').Count -eq 0) "$role reported failures"
    $summary = @($lines -cmatch ' CHECKS ')
    Test-PairCondition ($summary.Count -eq 1 -and $summary[0] -cmatch ' CHECKS count=[1-9][0-9]* errors=0 exit=completed$') "$role missing unique successful completion"
    $build = @($lines -match ' MVID=')
    $buildPattern = ' MVID=[a-f0-9]{32}(?:,[a-f0-9]{32}){3} assemblyCSharp=[a-f0-9]{32} ' +
        'channel=ratlab\.advanced\.v17 payload=236 frame=232 report=32 plugins=\S+$'
    Test-PairCondition ($build.Count -eq 1 -and $build[0] -cmatch $buildPattern) "$role wrong wire version or missing module IDs"
    if ($PluginVersion) {
        Test-PairCondition ($build.Count -eq 1 -and $build[0].EndsWith(" plugins=$PluginVersion")) "$role expected plugins $PluginVersion"
    }
    if ($build.Count -eq 1) { $modules[$role] = ($build[0] -split ' MVID=')[1] }
    $epochs = [Collections.Generic.HashSet[uint32]]::new()
    foreach ($round in 1..3) {
        $roundLines = @($lines -match " round=$round ")
        $isChef = $isHost -eq ($round -eq 2)
        $expectedJob = if ($isChef) { 'Chef style=Cloak' } else { 'Scout style=Listen' }
        $expectedVisual = if ($isChef) { 0 } else { 15 }
        $expectedWire = if ($isHost) { 0 } else { 15 }
        $expectedFrames = if ($isHost) { '0' } else { '(?:[5-9]|[1-9][0-9]+)' }
        $expectedRequests = if ($isChef) { 3 } else { 0 }
        $expectedActions = if ($isHost -and -not $isChef) { 3 } else { 0 }
        $label = "$role round $round"
        $match = @($roundLines -match ' match epoch=')
        $pattern = ' match epoch=(?<epoch>[1-9][0-9]{0,9}) api=[0-9]+ host=(?<host>True|False) local=(?<local>[0-9]+) ' +
            'actor=(?<actor>[0-9]+) job=(?<job>[A-Za-z]+ style=[A-Za-z]+) ' +
            '(?<identity>chef=(?<chef>[0-9]+/[0-9]+) rat=(?<rat>[0-9]+/[0-9]+) layout=(?<layout>[0-9]+))$'
        if ($match.Count -ne 1 -or $match[0] -cnotmatch $pattern -or [uint64]$Matches.epoch -gt [uint32]::MaxValue) {
            $bad.Add("$label missing unique match with valid epoch")
            continue
        }
        $record = $Matches
        $epoch = $record.epoch
        Test-PairCondition ($epochs.Add($epoch)) "$label reused epoch $epoch"
        Test-PairCondition ($record.host -ceq "$isHost" -and $record.job -ceq $expectedJob) "$label role mismatch"
        $layout = [uint64]$record.layout
        Test-PairCondition (($layout -shr 3) -in 1..384 -and ($layout -band 7) -in 1..6) "$label invalid shuffled layout"
        Test-PairCondition ($record.chef.Split('/')[0] -cne $record.rat.Split('/')[0]) "$label chef and rat share an actor"
        $owned = if ($isChef) { $record.chef } else { $record.rat }
        Test-PairCondition ($owned -ceq "$($record.actor)/$($record.local)" -and ($record.local -eq '0') -eq $isHost) "$label actor or owner mismatch"
        $first = @($roundLines -match ' first accepted ')
        if ($isHost) {
            $hostRounds[$round] = $record
            Test-PairCondition ($first.Count -eq 0) "$label unexpected client frame"
        } else {
            Test-PairCondition ($hostRounds[$round].epoch -ceq $epoch) "$label epoch $epoch differs from host"
            Test-PairCondition ($hostRounds[$round].identity -ceq $record.identity) "$label bodies, owners or layout differ from host"
            $wireJob = if ($isChef) { 'job=4 style=2' } else { 'job=1 style=0' }
            $header = " first accepted bytes=236 epoch=$epoch sender=0 actor=$($record.actor) $wireJob layout=$($record.layout) cloak=0 " +
                "glide=25/45 puppet=7/13/27 strong=9/61 hunt=11/32/14 moleOwnerPlusOne=0 trapMeters=-1"
            Test-PairCondition ($first.Count -eq 1 -and $first[0].EndsWith($header)) "$label expected one first frame for epoch $epoch, local actor and host settings"
        }
        $end = @($roundLines -match ' ROUND END ')
        Test-PairCondition ($end.Count -eq 1 -and $end[0].EndsWith(" ROUND END epoch=$epoch localErrors=0 peerErrors=0")) "$label expected one clean end for epoch $epoch"
        if ($round -ge 2) {
            Test-PairCondition (@($roundLines -match ' OK closed connection drops NGO bindings and previous epoch').Count -eq 1) "$label missing native disconnect"
        }
        $evidence = @($roundLines -match ' evidence requests=')
        $prefix = "requests=$expectedRequests remoteActions=$expectedActions frames=$expectedFrames wirePhases=$expectedWire wireErrors=0 visual=$expectedVisual"
        $beats = 'beats=Entering1,Entering2,Leaving1,Leaving2,Leaving3,Entering1,Entering2 created=7'
        Test-PairCondition ($evidence.Count -eq 1 -and $evidence[0] -match " evidence $prefix $beats( |$)") "$label incomplete input, transport, visuals or bell evidence"
        Write-Output $match
        Write-Output $evidence
    }
}
Test-PairCondition ($modules.host -eq $modules.one) 'Different plugin IDs or native game versions'
if ($bad.Count) { throw ($bad -join [Environment]::NewLine) }
Write-Output "Pair evidence complete for $Token"
