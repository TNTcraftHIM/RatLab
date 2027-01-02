#Requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$HostLog,
    [Parameter(Mandatory)][string]$GuestLog,
    [Parameter(Mandatory)][ValidatePattern('^pair17_[A-Za-z0-9_-]{1,49}$')][string]$Token,
    [string]$PluginVersion
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/Release.ps1"
. "$PSScriptRoot/Wire.ps1"
if ($PSBoundParameters.ContainsKey('PluginVersion')) { Assert-RatLabVersion $PluginVersion }
else { $PluginVersion = Get-RatLabVersion }
$bad = [Collections.Generic.List[string]]::new()
function Test-PairCondition([bool]$Passed, [string]$Detail) {
    if (-not $Passed) { $bad.Add($Detail) }
}
$hostRounds = @{}
$hostPhones = @{}
$hostPhases = @{}
$hostSights = @{}
$modules = @{}
$moved = @{}
function Test-CloakRound([string[]]$Rows, [string]$Label, [int]$Round, [bool]$Chef, [bool]$Server) {
    foreach ($check in 'early sprint rejected 0','early sprint rejected 7','no deferred sprint on recovery') {
        Test-PairCondition (@($Rows -cmatch " OK $([regex]::Escape($check))$").Count -eq 1) "$Label missing $check"
    }
    $phases = @($Rows -cmatch ' transition phase=')
    $steps = @($Rows -cmatch ' chime index=')
    $walk = @($Rows -cmatch ' walk phase=')
    $music = @($Rows -cmatch ' music mask=')
    $mask = if ($Chef) { 0 } else { 1023 }
    Test-PairCondition ($music.Count -eq 1 -and $music[0] -cmatch " music mask=$mask errors=0$") "$Label wrong music window"
    Test-PairCondition ($walk.Count -eq 4) "$Label wrong walk count"
    foreach ($i in 0..3) {
        $phase = @('None','Entering','Hidden','Leaving')[$i]
        $audible = [int]($phase -ne 'Hidden')
        if ($walk.Count -le $i -or $walk[$i] -cnotmatch " walk phase=$phase created=$audible shakes=$audible delta=(?<delta>-?\d+) expected=(?<expected>\d+) matched=True$") {
            $bad.Add("$Label wrong native walk $phase")
            continue
        }
        $delta = [long]$Matches.delta
        $expected = [long]$Matches.expected
        $quiet = $Chef -or !$audible
        Test-PairCondition (($quiet -and $delta -eq 0 -and $expected -eq 0) -or
            (!$quiet -and $delta -gt 0 -and $expected -gt 0 -and [math]::Abs($delta - $expected) -le 10)) "$Label wrong camera response $phase"
    }
    $reentries = @($Rows -cmatch ' reentry start=')
    $samples = @($Rows -cmatch ' recovery sample=')
    if ($phases.Count -ne 3 -or $steps.Count -ne 7 -or $reentries.Count -ne 1 -or
        $samples.Count -ne $(if ($Chef) { 2 } else { 0 })) {
        $bad.Add("$Label incomplete cloak timeline")
        return
    }
    $starts = @()
    foreach ($i in 0..2) {
        $phase = @('Hidden cycle=1','None cycle=1','Hidden cycle=2')[$i]
        if ($phases[$i] -cnotmatch " transition phase=$phase start=(?<at>\d+) duration=(?<us>\d+)$") {
            $bad.Add("$Label bad phase $i")
            return
        }
        $starts += [long]$Matches.at
        $expected = 1500000
        $early = if ($Server) { 10 } else { 120000 }
        $duration = [long]$Matches.us
        Test-PairCondition ($duration -ge ($expected - $early) -and $duration -lt ($expected + 300000)) "$Label wrong phase duration $i"
    }
    $minimum = if ($Round -eq 1) { 13300000 } else { 2400000 }
    Test-PairCondition (($starts[1] - $starts[0]) -ge $minimum) "$Label hidden hold too short"
    if ($Server) { $hostPhases[$Round] = $starts -join ',' }
    else { Test-PairCondition ($hostPhases[$Round] -ceq ($starts -join ',')) "$Label cloak timestamps differ from host" }
    $keys = 'Entering1','Entering2','Leaving1','Leaving2','Leaving3','Entering1','Entering2'
    $stepPattern = ' chime index=(?<i>\d+) key=(?<key>\w+) start=(?<at>\d+) elapsed=(?<us>-?\d+) ' +
        'sourceUm=(?<error>\d+) params=True created=1 shakes=0 matched=True$'
    foreach ($i in 0..6) {
        if ($steps[$i] -cnotmatch $stepPattern) {
            $bad.Add("$Label missing native sound or extra shake $i")
            continue
        }
        $phaseIndex = @(0,0,1,1,1,2,2)[$i]
        $lag = [long]$Matches.us - @(0,750000,0,500000,1000000,0,750000)[$i]
        Test-PairCondition ([int]$Matches.i -eq $i + 1 -and $Matches.key -ceq $keys[$i] -and
            [long]$Matches.at -eq $starts[$phaseIndex] -and $lag -ge -10 -and $lag -lt 250000) "$Label wrong step timing or order $i"
        Test-PairCondition ([long]$Matches.error -lt 20000) "$Label misplaced chime $i"
    }
    if ($Chef) {
        foreach ($i in 0,1) {
            $second = 7 * $i
            if ($samples[$i] -cnotmatch " recovery sample=$second age=(?<age>\d+) wait=(?<left>\d+) cd=8000000$") {
                $bad.Add("$Label invalid cooldown sample $i")
                continue
            }
            $age = [long]$Matches.age
            $left = [long]$Matches.left
            Test-PairCondition ($age -ge $second * 1000000 -and $age -lt $second * 1000000 + 500000 -and
                $left -gt 0 -and $left -le 8000000 -and [math]::Abs($age + $left - 8000000) -lt 600000) "$Label cooldown not anchored to reveal"
        }
    }
    Test-PairCondition ($reentries[0] -cmatch ' reentry start=(?<at>\d+) visible=(?<shown>\d+) gap=(?<gap>\d+)$' -and
        [long]$Matches.at -eq $starts[2] -and [long]$Matches.shown -eq $starts[1] + 1500000 -and
        [long]$Matches.gap -ge 8000000 -and [long]$Matches.gap -lt 9000000 -and
        [math]::Abs([long]$Matches.at - [long]$Matches.shown - [long]$Matches.gap) -le 1) "$Label wrong re-entry deadline"
}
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
        "channel=ratlab\.advanced\.$([regex]::Escape($PluginVersion)) $([regex]::Escape($RatLabLayout)) " +
        'rats=11 chefs=8 tarot=14 gambler=8 bowl=23 trapEffects=13/24/25/26 plugins=' +
        [regex]::Escape($PluginVersion) + '$'
    Test-PairCondition ($build.Count -eq 1 -and $build[0] -cmatch $buildPattern) "$role wrong wire version or missing module IDs"
    Test-PairCondition ($build.Count -eq 1 -and $build[0].EndsWith(" plugins=$PluginVersion")) "$role expected plugins $PluginVersion"
    Test-PairCondition (@($lines -cmatch ' round=0 t=[0-9.,]+ OK MoveEmptyCage defaults on and respects the host opt-out$').Count -eq 1) "$role incorrect empty cage preset"
    Test-PairCondition (@($lines -cmatch ' round=0 t=[0-9.,]+ OK TaskKick defaults on and only the host opts out$').Count -eq 1) "$role incorrect task kick preset"
    Test-PairCondition (@($lines -cmatch ' round=0 t=[0-9.,]+ OK FillRoles defaults on and preserves the host opt-out$').Count -eq 1) "$role incorrect FillRoles preset"
    Test-PairCondition (@($lines -cmatch ' round=0 t=[0-9.,]+ OK cage timing defaults on but follows the local role switch before play$').Count -eq 1) "$role incorrect cage timing preset"
    Test-PairCondition (@($lines -cmatch ' round=0 t=[0-9.,]+ OK local presets differ from the host and moved settings are gone$').Count -eq 1) "$role incorrect local presets"
    # 全部 20/20 职业已搬到职业接口。数值单独发，厨师和鼠的按键走 Press，隐行者交互显形走 Send，仅厨师候选就绪走 Choice。
    $listed = @($lines -cmatch ' round=0 t=[0-9.,]+ ported=')
    if ($listed.Count -ne 1) { $bad.Add("$role missing the list of ported roles"); continue }
    $moved[$role] = ($listed[0] -split ' ported=')[1]
    $ported = $moved[$role].Split(',')
    $expectedPorted = 'Cloak','Exile','Fighter','Gambler','Glider','Gunslinger','Hunter','Listen','Magician','Medium','Mole','Puppeteer','Scarecrow','Scout','Shaman','Shepherd','Tarot','Trickster','Wildcard','Wisp'
    Test-PairCondition (!@($expectedPorted | Where-Object { $_ -cnotin $ported }).Count) "$role lost a ported role"
    if ($build.Count -eq 1) { $modules[$role] = ($build[0] -split ' MVID=')[1] }
    $epochs = [Collections.Generic.HashSet[uint32]]::new()
    $arrivals = 0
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
        Test-PairCondition (@($roundLines -cmatch ' OK host skill settings apply and preserve the local preset$').Count -eq 1) "$label incorrect skill preset"
        # 魔术师和牧羊人在单鼠局都抽不到，但仍要同步房主启用的职业数值。
        $sheets = [ordered]@{ cloak = '8/15/15/65/30' }
        if ($round -eq 1 -and @($roundLines -cmatch ' picture=').Count) { $sheets.listen = '5/25/15/6/4/12/5/30' }
        $sheets.magician = '43/35'
        $sheets.mole = '30'
        $sheets.scout = '4/6/6'
        # 牧羊人的第三项是报点基准，末项仍为开局通用冷却。
        $sheets.shepherd = '30/25/57/30'
        $sheetPattern = @($sheets.Keys | ForEach-Object { "${_}:$($sheets[$_])" }) -join ','
        $sheet = @($roundLines -cmatch ' sheets=')
        Test-PairCondition ($sheet.Count -eq 1 -and $sheet[0] -cmatch " sheets=$sheetPattern$") "$label wrong numbers for the registered roles"
        $scan = @($roundLines -cmatch ' scan reserveUs=')
        if (!$isHost -and $round -eq 2) {
            Test-PairCondition ($scan.Count -eq 1 -and
                $scan[0] -cmatch ' scan reserveUs=(\d+) waitUs=0 delayUs=(\d+) laterUs=(\d+)$' -and
                [long]$Matches[1] -ge 1500000 -and [long]$Matches[1] -le 2500000 -and
                [long]$Matches[2] -le 6000000 -and [long]$Matches[2] -gt [long]$Matches[3] -and
                [long]$Matches[3] -gt 0) "$label invalid scout refill countdown"
        } else {
            Test-PairCondition ($scan.Count -eq 0) "$label unexpected scout refill countdown"
        }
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
        $phones = @($roundLines -cmatch ' phone target=')
        Test-PairCondition (@($roundLines -cmatch ' OK both peers use host phone and cage timing$').Count -eq 1) "$label wrong active feature flags"
        if ($phones.Count -ne 1 -or $phones[0] -cnotmatch ' phone target=(?<digits>[0-9]{10}) note=\k<digits>$') {
            $bad.Add("$label phone number and note mismatch")
        } elseif ($isHost) {
            $hostPhones[$round] = $Matches.digits
        } else {
            Test-PairCondition ($hostPhones[$round] -ceq $Matches.digits) "$label phone differs from host"
        }
        $chefId = $record.chef.Split('/')[1]
        $readySent = [int](!$isHost -and $isChef)
        $readyReceived = [int]($isHost -and !$isChef)
        $choice = @($roundLines -cmatch ' choice readySent=')
        Test-PairCondition ($choice.Count -eq 1 -and $choice[0].EndsWith(" choice readySent=$readySent readyReceived=$readyReceived")) "$label invalid ready count"
        $tx = @($roundLines -cmatch ' request (choice|press|send)=')
        $rx = @($roundLines -cmatch ' RX message=')
        # 第二局客机侦察员按两次，开始和收回各一次。第一、三局客机隐行者按交互键显形，走 Send(code=1, 14 字节)。
        $ratId = $record.rat.Split('/')[1]
        $scans = [int]($round -eq 2) * 2
        $scansSent = [int](!$isHost) * $scans
        $scansReceived = [int]$isHost * $scans
        $cloakSends = [int]($round -ne 2)
        $cloakPresses = 3 - $cloakSends
        $txPress = if ($isChef) { $cloakPresses } else { 0 }
        $txSend = if ($isChef) { $cloakSends } else { 0 }
        $rxPress = if ($isHost -and -not $isChef) { $cloakPresses } else { 0 }
        $rxSend = if ($isHost -and -not $isChef) { $cloakSends } else { 0 }
        Test-PairCondition ($tx.Count -eq $expectedRequests + $readySent + $scansSent -and
            @($tx -cmatch " request press=cloak epoch=$epoch sender=$chefId valid=True$").Count -eq $txPress -and
            @($tx -cmatch " request send=cloak code=1 epoch=$epoch sender=$chefId valid=True$").Count -eq $txSend -and
            @($tx -cmatch " request press=scout epoch=$epoch sender=$ratId valid=True$").Count -eq $scansSent -and
            (!$readySent -or $tx[0].EndsWith(" request choice=4 epoch=$epoch sender=$chefId valid=True"))) "$label invalid local actions"
        Test-PairCondition ($rx.Count -eq $expectedActions + $readyReceived + $scansReceived -and
            @($rx -cmatch " RX message=Press role=Cloak bytes=$($RatLabWire.Press) epoch=$epoch sender=$chefId valid=True$").Count -eq $rxPress -and
            @($rx -cmatch " RX message=Send role=Cloak code=1 bytes=14 epoch=$epoch sender=$chefId valid=True$").Count -eq $rxSend -and
            @($rx -cmatch " RX message=Press role=Scout bytes=$($RatLabWire.Press) epoch=$epoch sender=$ratId valid=True$").Count -eq $scansReceived -and
            (!$readyReceived -or $rx[0].EndsWith(" RX message=Choice choice=4 bytes=$($RatLabWire.Choice) epoch=$epoch sender=$chefId valid=True"))) "$label invalid incoming actions"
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
            $wireJob = if ($isChef) { "role=$(Get-RatLabRoleKey 'Cloak') job=4 style=2" } else { "role=$(Get-RatLabRoleKey 'Scout') job=1 style=0" }
            # 每段是职业编号、个数和数值。全部 20/20 职业已走登记段。
            $sentRoles = if ($sheet.Count -eq 1) { ($sheet[0] -split ' sheets=')[1] } else { '' }
            $extra = 0
            if ($sentRoles) {
                foreach ($one in $sentRoles.Split(',')) {
                    $vals = ($one -split ':', 2)[1]
                    $count = if ($vals.Length -eq 0) { 0 } else { $vals.Split('/').Count }
                    $extra += 12 + 4 * $count
                }
            }
            $header = " first accepted message=State bytes=$($RatLabWire.State) epoch=$epoch sender=0 actor=$($record.actor) $wireJob " +
                "layout=$($record.layout) cloak=0 numbers=$($RatLabWire.Numbers + $extra) roles=$sentRoles " +
                "gunRecallUntil=0 moleOwnerPlusOne=0 trapMeters=-1 features=24 " +
                "cageMultiplier=0"
            Test-PairCondition ($first.Count -eq 1 -and $first[0].EndsWith($header)) "$label expected one first frame for epoch $epoch, local actor and host settings"
        }
        $end = @($roundLines -match ' ROUND END ')
        Test-PairCondition ($end.Count -eq 1 -and $end[0].EndsWith(" ROUND END epoch=$epoch localErrors=0 peerErrors=0")) "$label expected one clean end for epoch $epoch"
        $returns = @($roundLines -cmatch ' returned epoch=')
        if ($returns.Count -ne 1 -or $returns[0] -cnotmatch " OK returned epoch=$epoch gameSends=[1-9][0-9]* pairedSight=(?<count>[0-9]+) lobbyArrivals=(?<total>[0-9]+)$" -or
            [array]::IndexOf($roundLines, $returns[0]) -le [array]::IndexOf($roundLines, $end[0])) {
            $bad.Add("$label missing clean return")
        } else {
            $count = [int]$Matches.count
            if ($isHost) { $hostSights[$round] = $count }
            else { Test-PairCondition ($hostSights[$round] -eq $count) "$label unmatched sight" }
            $ignored = @($roundLines -cmatch ' ignored ')
            $arrivals += $ignored.Count
            $chef = $record.chef.Split('/')[0]
            $rat = $record.rat.Split('/')[0]
            Test-PairCondition ($arrivals -eq [int]$Matches.total -and $ignored.Count -le $count -and (!$isChef -or !$ignored.Count) -and
                (!$ignored.Count -or ([array]::IndexOf($roundLines, $ignored[0]) -gt [array]::IndexOf($roundLines, $end[0]) -and
                [array]::LastIndexOf($roundLines, $ignored[-1]) -lt [array]::IndexOf($roundLines, $returns[0]))) -and
                !@($ignored -cnotmatch " OK ignored Sight epoch=$epoch sender=$chefId chef=$chef rat=$rat consumed=0$").Count) "$label invalid lobby receipt"
        }
        if ($round -ge 2) {
            Test-PairCondition (@($roundLines -match ' OK closed connection drops NGO bindings and previous epoch').Count -eq 1) "$label missing native disconnect"
        }
        $evidence = @($roundLines -match ' evidence requests=')
        Test-CloakRound $roundLines $label $round $isChef $isHost
        $prefix = "requests=$expectedRequests remoteActions=$expectedActions frames=$expectedFrames wirePhases=$expectedWire wireErrors=0 visual=$expectedVisual"
        $beats = 'beats=Entering1,Entering2,Leaving1,Leaving2,Leaving3,Entering1,Entering2 created=7 shakes=0 bells=7 leaks=0 taskRings=(?<rings>\d+)->\k<rings>$'
        Test-PairCondition ($evidence.Count -eq 1 -and $evidence[0] -cmatch " evidence $prefix $beats") "$label incomplete input, transport, visuals or chime evidence"
        Write-Output $match
        Write-Output $evidence
    }
}
Test-PairCondition ($modules.host -eq $modules.one) 'Different plugin IDs or native game versions'
Test-PairCondition ($moved.host -ceq $moved.one) 'Different ported roles'
if ($bad.Count) { throw ($bad -join [Environment]::NewLine) }
Write-Output "Pair evidence complete for $Token"
